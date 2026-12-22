namespace Aakam.Hrms.Api.Domain;

/// <summary>
/// An employee's record (MVP Step 3, FR-EMP-001). Linked to at most one sign-in account through <see cref="UserId"/>.
/// Bank and statutory numbers are visible only to employees.read holders and the employee themself.
/// </summary>
public class Employee : TenantEntity
{
    public required string EmployeeCode { get; set; }

    // Personal
    public required string FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Gender { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public string? MaritalStatus { get; set; }
    public string? BloodGroup { get; set; }

    // Contact
    public string? WorkEmail { get; set; }
    public string? PersonalEmail { get; set; }
    public string? Phone { get; set; }
    public string? AlternatePhone { get; set; }
    public string? CurrentAddress { get; set; }
    public string? PermanentAddress { get; set; }

    // Job
    public Guid? DepartmentId { get; set; }
    public Department? Department { get; set; }
    public Guid? DesignationId { get; set; }
    public Designation? Designation { get; set; }
    public Guid? ManagerId { get; set; }
    public Employee? Manager { get; set; }
    public DateOnly DateOfJoining { get; set; }
    public string EmploymentType { get; set; } = EmploymentTypes.Permanent;
    public string Status { get; set; } = EmployeeStatuses.Active;
    public DateOnly? ExitDate { get; set; }
    public string? WorkLocation { get; set; }

    // Bank and statutory (sensitive)
    public string? BankName { get; set; }
    public string? BankAccountNumber { get; set; }
    public string? BankIfsc { get; set; }
    public string? Pan { get; set; }
    public string? Uan { get; set; }
    public string? EsiNumber { get; set; }

    // Emergency contact
    public string? EmergencyContactName { get; set; }
    public string? EmergencyContactRelation { get; set; }
    public string? EmergencyContactPhone { get; set; }

    /// <summary>The sign-in account of this employee, if any.</summary>
    public Guid? UserId { get; set; }

    public string FullName => string.IsNullOrWhiteSpace(LastName) ? FirstName : $"{FirstName} {LastName}";
}

public static class EmploymentTypes
{
    public const string Permanent = "Permanent";
    public const string Probation = "Probation";
    public const string Contract = "Contract";
    public const string Intern = "Intern";
    public static readonly string[] All = [Permanent, Probation, Contract, Intern];
}

public static class EmployeeStatuses
{
    public const string Active = "Active";
    public const string OnNotice = "OnNotice";
    public const string Exited = "Exited";
    public static readonly string[] All = [Active, OnNotice, Exited];
}

/// <summary>A file kept on an employee's record (ID proof, certificate, letter). The bytes are in <see cref="EmployeeDocumentContent"/>.</summary>
public class EmployeeDocument
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid EmployeeId { get; set; }
    public required string Category { get; set; }
    public required string FileName { get; set; }
    public required string ContentType { get; set; }
    public long SizeBytes { get; set; }
    public string? Note { get; set; }
    public DateTime UploadedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? UploadedBy { get; set; }
}

/// <summary>File bytes, kept apart so listing documents never loads them. In the database so backups include them.</summary>
public class EmployeeDocumentContent
{
    public Guid DocumentId { get; set; }
    public required byte[] Data { get; set; }
}

public static class DocumentCategories
{
    public static readonly string[] All =
        ["ID proof", "Address proof", "Education", "Experience", "Offer / appointment letter", "Bank proof", "Photo", "Other"];
}
