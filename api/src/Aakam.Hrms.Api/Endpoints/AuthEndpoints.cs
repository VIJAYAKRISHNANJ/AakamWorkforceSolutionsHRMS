using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using Aakam.Hrms.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Endpoints;

public record LoginRequest(string Username, string Password);
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public record UserDto(Guid Id, string Name, string Email, IList<string> Roles, IList<string> Permissions,
    string TenantName, bool MustChangePassword);
public record MyLoginDto(DateTime OccurredAtUtc, bool Succeeded, string? FailureReason, string? IpAddress, string? UserAgent);
public record LoginResponse(string AccessToken, DateTime ExpiresAt, UserDto User);

public static class AuthEndpoints
{
    public const string LoginRateLimit = "login";
    private const string InvalidCredentials = "Invalid username or password.";

    public static RouteGroupBuilder MapAuthEndpoints(this RouteGroupBuilder group)
    {
        var auth = group.MapGroup("/auth").WithTags("Auth");

        auth.MapPost("/login", Login).RequireRateLimiting(LoginRateLimit).WithName("Login");
        auth.MapGet("/me", Me).RequireAuthorization().WithName("Me");
        auth.MapPost("/change-password", ChangePassword).RequireAuthorization().WithName("ChangePassword");
        auth.MapPost("/logout", Logout).RequireAuthorization().WithName("Logout");
        auth.MapGet("/my-logins", MyLogins).RequireAuthorization().WithName("MyLogins");

        return group;
    }

    // FR-AUTH-001, 003, 007, 009
    private static async Task<IResult> Login(LoginRequest req, UserManager<AppUser> users, AppDbContext db,
        TokenService tokens, AuditService audit, PermissionService perms)
    {
        var username = (req.Username ?? "").Trim();
        if (username.Length == 0 || string.IsNullOrEmpty(req.Password))
            return Results.Problem(statusCode: 400, title: "Missing details", detail: "Enter your username or email and password.");

        var user = username.Contains('@') ? await users.FindByEmailAsync(username) : await users.FindByNameAsync(username);
        if (user is null)
        {
            audit.RecordLogin(username, null, false, "unknown_user");
            await db.SaveChangesAsync();
            return Unauthorized(InvalidCredentials);
        }

        var tenantActive = await db.Tenants.Where(t => t.Id == user.TenantId).Select(t => t.IsActive).FirstOrDefaultAsync();
        if (!user.IsActive || !tenantActive)
        {
            audit.RecordLogin(username, user, false, "inactive");
            await db.SaveChangesAsync();
            return Unauthorized(InvalidCredentials);
        }

        if (await users.IsLockedOutAsync(user))
        {
            audit.RecordLogin(username, user, false, "locked_out");
            await db.SaveChangesAsync();
            return Unauthorized(LockedMessage(user));
        }

        if (!await users.CheckPasswordAsync(user, req.Password))
        {
            await users.AccessFailedAsync(user); // locks after the configured number of failures
            var locked = await users.IsLockedOutAsync(user);
            audit.RecordLogin(username, user, false, locked ? "locked_out" : "bad_password");
            await db.SaveChangesAsync();
            return Unauthorized(locked ? LockedMessage(user) : InvalidCredentials);
        }

        await users.ResetAccessFailedCountAsync(user);
        user.LastLoginAtUtc = DateTime.UtcNow;
        audit.RecordLogin(username, user, true);
        await users.UpdateAsync(user); // also saves the audit entries

        return Results.Ok(await BuildResponse(user, users, db, tokens, perms));
    }

    private static async Task<IResult> Me(ClaimsPrincipal principal, UserManager<AppUser> users, AppDbContext db, PermissionService perms)
    {
        var user = await users.FindByIdAsync(principal.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? "");
        return user is null ? Results.Unauthorized() : Results.Ok(await ToDto(user, users, db, perms));
    }

    // FR-AUTH-005, 012
    private static async Task<IResult> ChangePassword(ChangePasswordRequest req, ClaimsPrincipal principal,
        UserManager<AppUser> users, AppDbContext db, TokenService tokens, AuditService audit, PermissionService perms)
    {
        var user = await users.FindByIdAsync(principal.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? "");
        if (user is null) return Results.Unauthorized();

        if (req.NewPassword == req.CurrentPassword)
            return Results.Problem(statusCode: 400, title: "Choose a new password", detail: "The new password must be different from the current one.");

        var previousHash = user.PasswordHash;
        var result = await users.ChangePasswordAsync(user, req.CurrentPassword, req.NewPassword);
        if (!result.Succeeded)
        {
            var mismatch = result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch));
            return Results.Problem(statusCode: 400, title: "Password not changed",
                detail: mismatch ? "Your current password is incorrect." : string.Join(" ", result.Errors.Select(e => e.Description)));
        }

        PasswordHistoryValidator.StorePrevious(db, user.Id, previousHash);
        user.MustChangePassword = false;
        user.PasswordChangedAtUtc = DateTime.UtcNow;
        audit.Record("password.change", user, "user", user.Id.ToString());
        await users.UpdateAsync(user);

        // The password change rotated the security stamp, so earlier tokens stop working; issue a fresh one.
        return Results.Ok(await BuildResponse(user, users, db, tokens, perms));
    }

    private static async Task<IResult> Logout(ClaimsPrincipal principal, UserManager<AppUser> users, AppDbContext db, AuditService audit)
    {
        var user = await users.FindByIdAsync(principal.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? "");
        if (user is not null)
        {
            audit.Record("logout", user);
            await db.SaveChangesAsync();
        }
        return Results.NoContent();
    }

    private static async Task<IResult> MyLogins(ClaimsPrincipal principal, AppDbContext db)
    {
        var id = Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var g) ? g : Guid.Empty;
        var items = await db.LoginHistory.Where(l => l.UserId == id)
            .OrderByDescending(l => l.OccurredAtUtc).Take(20)
            .Select(l => new MyLoginDto(l.OccurredAtUtc, l.Succeeded, l.FailureReason, l.IpAddress, l.UserAgent))
            .ToListAsync();
        return Results.Ok(items);
    }

    private static async Task<LoginResponse> BuildResponse(AppUser user, UserManager<AppUser> users, AppDbContext db,
        TokenService tokens, PermissionService perms)
    {
        var dto = await ToDto(user, users, db, perms);
        var token = tokens.Issue(user, dto.Roles, dto.Permissions);
        return new LoginResponse(token.AccessToken, token.ExpiresAtUtc, dto);
    }

    private static async Task<UserDto> ToDto(AppUser user, UserManager<AppUser> users, AppDbContext db, PermissionService perms)
    {
        var roles = await users.GetRolesAsync(user);
        var permissions = await perms.GetForUserAsync(user.Id);
        var tenantName = await db.Tenants.Where(t => t.Id == user.TenantId).Select(t => t.Name).FirstAsync();
        return new UserDto(user.Id, user.FullName, user.Email ?? "", roles, permissions, tenantName, user.MustChangePassword);
    }

    private static string LockedMessage(AppUser user)
    {
        var minutes = user.LockoutEnd is { } end ? Math.Max(1, (int)Math.Ceiling((end - DateTimeOffset.UtcNow).TotalMinutes)) : 15;
        return $"Your account is locked after too many failed attempts. Try again in {minutes} minute{(minutes == 1 ? "" : "s")}, or ask your administrator to unlock it.";
    }

    private static IResult Unauthorized(string detail) =>
        Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Sign-in failed", detail: detail);
}
