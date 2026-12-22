using System.Security.Cryptography;
using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using Aakam.Hrms.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Endpoints;

public record UserListItem(Guid Id, string FullName, string Email, IReadOnlyList<string> Roles, bool IsActive,
    bool IsLockedOut, bool MustChangePassword, DateTime? LastLoginAtUtc, DateTime CreatedAtUtc);
public record CreateUserRequest(string FullName, string Email, List<string> Roles, bool SendEmail = false);
public record UpdateUserRequest(string FullName, List<string> Roles, bool IsActive);
public record TempPasswordResponse(UserListItem User, string TemporaryPassword, bool Emailed = false);

/// <summary>User management (FR-RBAC, FR-AUTH-007 unlock, admin password reset). Scoped to the caller's tenant.</summary>
public static class UserEndpoints
{
    public static RouteGroupBuilder MapUserEndpoints(this RouteGroupBuilder group)
    {
        var g = group.MapGroup("/users").WithTags("Users");
        g.MapGet("/", List).RequireAuthorization(Permissions.UsersRead);
        g.MapGet("/{id:guid}", Get).RequireAuthorization(Permissions.UsersRead);
        g.MapPost("/", Create).RequireAuthorization(Permissions.UsersManage);
        g.MapPut("/{id:guid}", Update).RequireAuthorization(Permissions.UsersManage);
        g.MapPost("/{id:guid}/unlock", Unlock).RequireAuthorization(Permissions.UsersManage);
        g.MapPost("/{id:guid}/reset-password", ResetPassword).RequireAuthorization(Permissions.UsersManage);
        return group;
    }

    private static async Task<IResult> List(AppDbContext db, CurrentUser me,
        string? search, string? role, string? status, int? page, int? pageSize)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var now = DateTimeOffset.UtcNow;
        var q = db.Users.Where(u => u.TenantId == me.TenantId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = $"%{search.Trim()}%";
            q = q.Where(u => EF.Functions.ILike(u.FullName, s) || EF.Functions.ILike(u.Email!, s));
        }
        if (!string.IsNullOrWhiteSpace(role))
            q = q.Where(u => db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == role)));
        q = status switch
        {
            "active" => q.Where(u => u.IsActive),
            "inactive" => q.Where(u => !u.IsActive),
            "locked" => q.Where(u => u.LockoutEnd != null && u.LockoutEnd > now),
            _ => q,
        };

        var total = await q.CountAsync();
        var users = await q.OrderBy(u => u.FullName).Skip((p - 1) * size).Take(size).ToListAsync();
        var roles = await RolesOf(db, users.Select(u => u.Id).ToList());
        return Results.Ok(new PagedResult<UserListItem>(users.Select(u => ToItem(u, roles)).ToList(), total, p, size));
    }

    private static async Task<IResult> Get(Guid id, AppDbContext db, CurrentUser me)
    {
        var user = await Find(db, me, id);
        return user is null ? NotFound() : Results.Ok(ToItem(user, await RolesOf(db, [user.Id])));
    }

    private static async Task<IResult> Create(CreateUserRequest req, AppDbContext db, CurrentUser me,
        UserManager<AppUser> users, AuditService audit, NotificationService notify, EmailQueue emails, AppOptions app)
    {
        var name = (req.FullName ?? "").Trim();
        var email = (req.Email ?? "").Trim();
        if (name.Length < 2) return Bad("Enter the person's full name.");
        if (!email.Contains('@') || email.Length > 256) return Bad("Enter a valid email address.");
        if (await users.FindByEmailAsync(email) is not null) return Bad("A user with this email already exists.");

        var roleError = await CheckRoles(db, me, req.Roles);
        if (roleError is not null) return Bad(roleError);

        var temp = TemporaryPassword();
        var user = new AppUser
        {
            UserName = email, Email = email, FullName = name, TenantId = me.TenantId,
            MustChangePassword = true, // FR-AUTH-012
        };
        var created = await users.CreateAsync(user, temp);
        if (!created.Succeeded) return Bad(string.Join(" ", created.Errors.Select(e => e.Description)));
        if (req.Roles.Count > 0) await users.AddToRolesAsync(user, req.Roles.Distinct());

        audit.Record("user.create", null, "user", user.Id.ToString(),
            new { name, email, roles = req.Roles, emailed = req.SendEmail }, me.TenantId);
        notify.Notify(me.TenantId, user.Id, "account", "Welcome to Aakam HRMS",
            "Your account is ready. Use the menu to find your way around.", "/");
        await db.SaveChangesAsync();
        if (req.SendEmail)
            await emails.EnqueueAsync(user.Email!, EmailTemplates.Welcome(name, user.Email!, temp, SignInUrl(app)), "welcome", me.TenantId);
        return Results.Ok(new TempPasswordResponse(ToItem(user, await RolesOf(db, [user.Id])), temp, req.SendEmail));
    }

    private static async Task<IResult> Update(Guid id, UpdateUserRequest req, AppDbContext db, CurrentUser me,
        UserManager<AppUser> users, AuditService audit)
    {
        var user = await Find(db, me, id);
        if (user is null) return NotFound();
        var name = (req.FullName ?? "").Trim();
        if (name.Length < 2) return Bad("Enter the person's full name.");

        var roleError = await CheckRoles(db, me, req.Roles);
        if (roleError is not null) return Bad(roleError);

        var oldRoles = (await users.GetRolesAsync(user)).ToList();
        var newRoles = req.Roles.Distinct().ToList();

        if (user.Id == me.Id)
        {
            if (!req.IsActive) return Bad("You cannot deactivate your own account.");
            var adminRoles = new[] { Roles.SuperAdmin, Roles.CompanyAdmin };
            if (oldRoles.Intersect(adminRoles).Except(newRoles).Any())
                return Bad("You cannot remove your own administrator role.");
        }
        if (!me.IsSuperAdmin && oldRoles.Contains(Roles.SuperAdmin))
            return Results.Problem(statusCode: 403, title: "Not allowed", detail: "Only a Super Administrator can change a Super Administrator.");

        var before = new { name = user.FullName, roles = oldRoles, active = user.IsActive };
        var rolesChanged = !oldRoles.OrderBy(r => r).SequenceEqual(newRoles.OrderBy(r => r));
        var deactivated = user.IsActive && !req.IsActive;

        user.FullName = name;
        user.IsActive = req.IsActive;
        if (rolesChanged)
        {
            await users.RemoveFromRolesAsync(user, oldRoles.Except(newRoles));
            await users.AddToRolesAsync(user, newRoles.Except(oldRoles));
        }
        // Roles live in the sign-in token; force a fresh sign-in so changes take effect now
        if (rolesChanged || deactivated) await users.UpdateSecurityStampAsync(user);

        audit.Record("user.update", null, "user", user.Id.ToString(),
            new { before, after = new { name, roles = newRoles, active = req.IsActive } }, me.TenantId);
        await users.UpdateAsync(user);
        await db.SaveChangesAsync();
        return Results.Ok(ToItem(user, await RolesOf(db, [user.Id])));
    }

    private static async Task<IResult> Unlock(Guid id, AppDbContext db, CurrentUser me,
        UserManager<AppUser> users, AuditService audit)
    {
        var user = await Find(db, me, id);
        if (user is null) return NotFound();
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        audit.Record("user.unlock", null, "user", user.Id.ToString(), tenantId: me.TenantId);
        await db.SaveChangesAsync();
        return Results.Ok(ToItem(user, await RolesOf(db, [user.Id])));
    }

    private static async Task<IResult> ResetPassword(Guid id, bool? sendEmail, AppDbContext db, CurrentUser me,
        UserManager<AppUser> users, AuditService audit, EmailQueue emails, AppOptions app)
    {
        var user = await Find(db, me, id);
        if (user is null) return NotFound();
        if (!me.IsSuperAdmin && (await users.GetRolesAsync(user)).Contains(Roles.SuperAdmin))
            return Results.Problem(statusCode: 403, title: "Not allowed", detail: "Only a Super Administrator can reset a Super Administrator.");

        var previousHash = user.PasswordHash;
        var temp = TemporaryPassword();
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var result = await users.ResetPasswordAsync(user, token, temp); // also rotates the security stamp: signs the user out
        if (!result.Succeeded) return Bad(string.Join(" ", result.Errors.Select(e => e.Description)));

        PasswordHistoryValidator.StorePrevious(db, user.Id, previousHash);
        user.MustChangePassword = true;
        user.PasswordChangedAtUtc = DateTime.UtcNow;
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        audit.Record("user.reset_password", null, "user", user.Id.ToString(), new { emailed = sendEmail == true }, me.TenantId);
        await users.UpdateAsync(user);
        await db.SaveChangesAsync();
        if (sendEmail == true)
            await emails.EnqueueAsync(user.Email!, EmailTemplates.PasswordResetByAdmin(user.FullName, temp, SignInUrl(app)), "password_reset_by_admin", me.TenantId);
        return Results.Ok(new TempPasswordResponse(ToItem(user, await RolesOf(db, [user.Id])), temp, sendEmail == true));
    }

    // --- helpers ---

    private static Task<AppUser?> Find(AppDbContext db, CurrentUser me, Guid id) =>
        db.Users.FirstOrDefaultAsync(u => u.Id == id && u.TenantId == me.TenantId);

    internal static async Task<Dictionary<Guid, List<string>>> RolesOf(AppDbContext db, List<Guid> userIds) =>
        (await (from ur in db.UserRoles
                join r in db.Roles on ur.RoleId equals r.Id
                where userIds.Contains(ur.UserId)
                select new { ur.UserId, r.Name }).ToListAsync())
        .GroupBy(x => x.UserId)
        .ToDictionary(g => g.Key, g => g.Select(x => x.Name!).OrderBy(n => n).ToList());

    internal static UserListItem ToItem(AppUser u, Dictionary<Guid, List<string>> roles) => new(
        u.Id, u.FullName, u.Email ?? "", roles.GetValueOrDefault(u.Id) ?? [], u.IsActive,
        u.LockoutEnd is { } end && end > DateTimeOffset.UtcNow, u.MustChangePassword, u.LastLoginAtUtc, u.CreatedAtUtc);

    private static async Task<string?> CheckRoles(AppDbContext db, CurrentUser me, List<string>? roles)
    {
        roles ??= [];
        var known = await db.Roles.Where(r => r.TenantId == null || r.TenantId == me.TenantId).Select(r => r.Name!).ToListAsync();
        var unknown = roles.Except(known).ToList();
        if (unknown.Count > 0) return $"Unknown role: {string.Join(", ", unknown)}.";
        if (!me.IsSuperAdmin && roles.Contains(Roles.SuperAdmin)) return "Only a Super Administrator can grant the Super Administrator role.";
        return null;
    }


    /// <summary>A random 14-character password that meets the policy; shown to the admin once.</summary>
    internal static string TemporaryPassword()
    {
        const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ", lower = "abcdefghijkmnpqrstuvwxyz", digits = "23456789", symbols = "!@#$%*?";
        const string all = upper + lower + digits + symbols;
        var chars = new List<char>
        {
            upper[RandomNumberGenerator.GetInt32(upper.Length)],
            lower[RandomNumberGenerator.GetInt32(lower.Length)],
            digits[RandomNumberGenerator.GetInt32(digits.Length)],
            symbols[RandomNumberGenerator.GetInt32(symbols.Length)],
        };
        while (chars.Count < 14) chars.Add(all[RandomNumberGenerator.GetInt32(all.Length)]);
        return new string(chars.OrderBy(_ => RandomNumberGenerator.GetInt32(1000)).ToArray());
    }

    internal static string SignInUrl(AppOptions app) => app.PublicUrl.TrimEnd('/') + "/login";

    private static IResult Bad(string detail) => Results.Problem(statusCode: 400, title: "Check the details", detail: detail);
    private static IResult NotFound() => Results.Problem(statusCode: 404, title: "Not found", detail: "That user does not exist.");
}
