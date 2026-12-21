using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using Aakam.Hrms.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Endpoints;

public record LoginRequest(string Username, string Password);
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public record UserDto(Guid Id, string Name, string Email, IList<string> Roles, IList<string> Permissions,
    string TenantName, bool MustChangePassword);
public record MyLoginDto(DateTime OccurredAtUtc, bool Succeeded, string? FailureReason, string? IpAddress, string? UserAgent);
public record LoginResponse(string AccessToken, DateTime ExpiresAt, UserDto User);
public record ForgotPasswordRequest(string Email);
public record ResetPasswordRequest(string Email, string Token, string NewPassword);
public record MessageResponse(string Message);

public static class AuthEndpoints
{
    public const string LoginRateLimit = "login";
    private const string InvalidCredentials = "Invalid username or password.";
    public const int ResetLinkMinutes = 30;
    private const string ResetRequested =
        "If an account exists for that email, a link to reset the password has been sent. It works for 30 minutes.";

    public static RouteGroupBuilder MapAuthEndpoints(this RouteGroupBuilder group)
    {
        var auth = group.MapGroup("/auth").WithTags("Auth");

        auth.MapPost("/login", Login).RequireRateLimiting(LoginRateLimit).WithName("Login");
        auth.MapGet("/me", Me).RequireAuthorization().WithName("Me");
        auth.MapPost("/change-password", ChangePassword).RequireAuthorization().WithName("ChangePassword");
        auth.MapPost("/logout", Logout).RequireAuthorization().WithName("Logout");
        auth.MapGet("/my-logins", MyLogins).RequireAuthorization().WithName("MyLogins");
        auth.MapPost("/forgot-password", ForgotPassword).RequireRateLimiting(LoginRateLimit).WithName("ForgotPassword");
        auth.MapPost("/reset-password", ResetPassword).RequireRateLimiting(LoginRateLimit).WithName("ResetPassword");

        return group;
    }

    // FR-AUTH-001, 003, 007, 009
    private static async Task<IResult> Login(LoginRequest req, UserManager<AppUser> users, AppDbContext db,
        TokenService tokens, AuditService audit, PermissionService perms, NotificationService notify)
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
            if (locked)
                await notify.NotifyHoldersAsync(user.TenantId, Permissions.UsersManage, "security",
                    $"Account locked: {user.FullName}", $"{user.Email} was locked after too many wrong passwords.", "/admin/users");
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
        UserManager<AppUser> users, AppDbContext db, TokenService tokens, AuditService audit, PermissionService perms,
        NotificationService notify, EmailQueue email)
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
        await TellPasswordChanged(user, db, notify, email);

        // The password change rotated the security stamp, so earlier tokens stop working; issue a fresh one.
        return Results.Ok(await BuildResponse(user, users, db, tokens, perms));
    }

    // Forgot password: always the same answer, so nobody can learn which emails have accounts
    private static async Task<IResult> ForgotPassword(ForgotPasswordRequest req, UserManager<AppUser> users, AppDbContext db,
        EmailQueue email, AppOptions app, AuditService audit)
    {
        var address = (req.Email ?? "").Trim();
        if (!address.Contains('@'))
            return Results.Problem(statusCode: 400, title: "Check the details", detail: "Enter the email address you sign in with.");

        var user = await users.FindByEmailAsync(address);
        var tenantActive = user is not null && await db.Tenants.AnyAsync(t => t.Id == user.TenantId && t.IsActive);
        if (user is not null && user.IsActive && tenantActive)
        {
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
            var link = $"{app.PublicUrl.TrimEnd('/')}/reset-password?email={Uri.EscapeDataString(user.Email!)}&token={code}";
            audit.Record("password.reset_requested", user, "user", user.Id.ToString());
            await db.SaveChangesAsync();
            await email.EnqueueAsync(user.Email!, EmailTemplates.PasswordReset(user.FullName, link, ResetLinkMinutes), "password_reset", user.TenantId);
        }
        return Results.Ok(new MessageResponse(ResetRequested));
    }

    private static async Task<IResult> ResetPassword(ResetPasswordRequest req, UserManager<AppUser> users, AppDbContext db,
        AuditService audit, NotificationService notify, EmailQueue email)
    {
        const string badLink = "This reset link is invalid or has expired. Ask for a new one from the sign-in page.";
        var user = await users.FindByEmailAsync((req.Email ?? "").Trim());
        if (user is null || !user.IsActive) return Results.Problem(statusCode: 400, title: "Link not valid", detail: badLink);

        string token;
        try { token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(req.Token ?? "")); }
        catch (FormatException) { return Results.Problem(statusCode: 400, title: "Link not valid", detail: badLink); }

        var previousHash = user.PasswordHash;
        var result = await users.ResetPasswordAsync(user, token, req.NewPassword ?? "");
        if (!result.Succeeded)
        {
            var invalid = result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken));
            return Results.Problem(statusCode: 400, title: invalid ? "Link not valid" : "Password not changed",
                detail: invalid ? badLink : string.Join(" ", result.Errors.Select(e => e.Description)));
        }

        PasswordHistoryValidator.StorePrevious(db, user.Id, previousHash);
        user.MustChangePassword = false;
        user.PasswordChangedAtUtc = DateTime.UtcNow;
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        audit.Record("password.reset", user, "user", user.Id.ToString());
        await users.UpdateAsync(user);
        await TellPasswordChanged(user, db, notify, email);
        return Results.Ok(new MessageResponse("Your password has been changed. You can now sign in."));
    }

    /// <summary>Security notice after any password change: in the app and by email.</summary>
    private static async Task TellPasswordChanged(AppUser user, AppDbContext db, NotificationService notify, EmailQueue email)
    {
        notify.Notify(user.TenantId, user.Id, "security", "Your password was changed",
            "If this was not you, contact your administrator straight away.");
        await db.SaveChangesAsync();
        var when = DateTime.UtcNow.AddHours(5.5).ToString("d MMM yyyy, h:mm tt") + " IST";
        await email.EnqueueAsync(user.Email!, EmailTemplates.PasswordChanged(user.FullName, when), "password_changed", user.TenantId);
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
