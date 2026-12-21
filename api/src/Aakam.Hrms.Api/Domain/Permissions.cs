namespace Aakam.Hrms.Api.Domain;

/// <summary>
/// Fine-grained permissions (FR-RBAC-001). Stored as role claims of type <see cref="ClaimType"/>
/// and copied into the sign-in token. Each later module adds its own permissions here.
/// </summary>
public static class Permissions
{
    public const string ClaimType = "perm";

    public const string UsersRead = "users.read";
    public const string UsersManage = "users.manage";
    public const string RolesRead = "roles.read";
    public const string RolesManage = "roles.manage";
    public const string AuditRead = "audit.read";

    public static readonly (string Key, string Module, string Label)[] All =
    [
        (UsersRead, "Users & Roles", "View users"),
        (UsersManage, "Users & Roles", "Create, edit, unlock and reset users"),
        (RolesRead, "Users & Roles", "View roles and permissions"),
        (RolesManage, "Users & Roles", "Change role permissions"),
        (AuditRead, "Audit", "View audit log and sign-in history"),
    ];

    public static bool IsKnown(string key) => All.Any(p => p.Key == key);

    /// <summary>Default permissions of the standard roles (FRD section 2.2).</summary>
    public static readonly Dictionary<string, string[]> Defaults = new()
    {
        [Roles.SuperAdmin] = All.Select(p => p.Key).ToArray(),
        [Roles.CompanyAdmin] = [UsersRead, UsersManage, RolesRead, AuditRead],
        [Roles.HRAdmin] = [UsersRead],
        [Roles.Recruiter] = [],
        [Roles.PayrollAdmin] = [],
        [Roles.Manager] = [],
        [Roles.Employee] = [],
        [Roles.ClientUser] = [],
    };
}

/// <summary>Previous password hashes, so a user cannot reuse their last 5 passwords (FR-AUTH-002).</summary>
public class PasswordHistory
{
    public long Id { get; set; }
    public Guid UserId { get; set; }
    public required string PasswordHash { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
