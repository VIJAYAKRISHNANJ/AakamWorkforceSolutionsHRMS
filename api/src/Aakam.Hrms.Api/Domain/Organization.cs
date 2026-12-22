namespace Aakam.Hrms.Api.Domain;

/// <summary>
/// The company's own details (FR-ORG-001): one row per tenant. Used on payslips, letters and reports.
/// Statutory numbers are optional and only checked for shape, not verified with the government.
/// </summary>
public class CompanyProfile
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }

    public required string LegalName { get; set; }
    public string? DisplayName { get; set; }

    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? Pincode { get; set; }
    public string Country { get; set; } = "India";

    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }

    public string? Pan { get; set; }
    public string? Tan { get; set; }
    public string? Gstin { get; set; }
    public string? PfRegistrationNo { get; set; }
    public string? EsiRegistrationNo { get; set; }

    /// <summary>Month the financial year starts in (1–12). April in India.</summary>
    public int FinancialYearStartMonth { get; set; } = 4;

    /// <summary>Logo as a data URL (PNG, JPEG or WebP, at most 300 KB).</summary>
    public string? LogoDataUrl { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAtUtc { get; set; }
    public Guid? UpdatedBy { get; set; }
}

/// <summary>A department such as Human Resources (FR-ORG-004). Deactivated, never deleted.</summary>
public class Department : TenantEntity
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
}

/// <summary>A job title such as Recruiter (FR-ORG-005). Deactivated, never deleted.</summary>
public class Designation : TenantEntity
{
    public required string Name { get; set; }
    public string? Description { get; set; }
}

/// <summary>A day off in the holiday calendar (FR-LEAVE-008). One holiday per date.</summary>
public class Holiday : TenantEntity
{
    public DateOnly Date { get; set; }
    public required string Name { get; set; }

    /// <summary><see cref="HolidayTypes"/>: Public, or Optional (staff may pick a limited number).</summary>
    public string Type { get; set; } = HolidayTypes.Public;
}

public static class HolidayTypes
{
    public const string Public = "Public";
    public const string Optional = "Optional";
    public static readonly string[] All = [Public, Optional];
}

/// <summary>
/// Permission keys whose role defaults have been applied. When a later step adds a permission,
/// the seeder grants it to the standard roles once, and never again (so an admin's removal sticks).
/// </summary>
public class SeededPermission
{
    public required string Key { get; set; }
    public DateTime SeededAtUtc { get; set; } = DateTime.UtcNow;
}
