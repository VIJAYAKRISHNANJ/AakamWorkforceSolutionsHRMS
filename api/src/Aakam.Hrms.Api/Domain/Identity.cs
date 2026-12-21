using Microsoft.AspNetCore.Identity;

namespace Aakam.Hrms.Api.Domain;

/// <summary>A customer organisation in the SaaS platform (FR-GEN-001).</summary>
public class Tenant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public required string Code { get; set; }
    public required string Name { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>A person who can sign in. Passwords are stored only as salted hashes (FR-AUTH-003).</summary>
public class AppUser : IdentityUser<Guid>
{
    public AppUser() => Id = Guid.CreateVersion7();

    public Guid TenantId { get; set; }
    public Tenant? Tenant { get; set; }

    public required string FullName { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Forces a password change at next sign-in, e.g. for admin-created accounts (FR-AUTH-012).</summary>
    public bool MustChangePassword { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAtUtc { get; set; }
    public DateTime? PasswordChangedAtUtc { get; set; }
}

/// <summary>A role such as HR Administrator. The 8 standard roles are seeded with IsSystem = true.</summary>
public class AppRole : IdentityRole<Guid>
{
    public AppRole() => Id = Guid.CreateVersion7();

    public string? Description { get; set; }
    public bool IsSystem { get; set; }

    /// <summary>Null for platform-wide standard roles; set for a tenant's custom roles (FR-RBAC-001).</summary>
    public Guid? TenantId { get; set; }
}

public static class Roles
{
    public const string SuperAdmin = "SuperAdmin";
    public const string CompanyAdmin = "CompanyAdmin";
    public const string HRAdmin = "HRAdmin";
    public const string Recruiter = "Recruiter";
    public const string PayrollAdmin = "PayrollAdmin";
    public const string Manager = "Manager";
    public const string Employee = "Employee";
    public const string ClientUser = "ClientUser";

    public static readonly (string Name, string Description)[] Standard =
    [
        (SuperAdmin, "Full platform access"),
        (CompanyAdmin, "Company, branches, users, employees and reports"),
        (HRAdmin, "Employees, recruitment, attendance, leave, performance, training and exit"),
        (Recruiter, "Clients, requirements, candidates, interviews and offers"),
        (PayrollAdmin, "Salary, payroll, statutory calculations and payslips"),
        (Manager, "Team information, approvals, attendance and performance"),
        (Employee, "Self-service access to own records"),
        (ClientUser, "Restricted access to own client's requirements, candidates and deployments"),
    ];

    /// <summary>Roles that must use multi-factor sign-in (FR-AUTH-006).</summary>
    public static readonly string[] RequireMfa = [SuperAdmin, CompanyAdmin, HRAdmin, PayrollAdmin];
}
