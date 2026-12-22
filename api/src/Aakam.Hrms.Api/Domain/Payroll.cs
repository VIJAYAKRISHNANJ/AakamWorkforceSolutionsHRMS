namespace Aakam.Hrms.Api.Domain;

/// <summary>
/// Statutory rates for payroll (MVP Step 6). Defaults follow common Indian rules (PF 12% on basic up to ₹15,000,
/// ESI 0.75% / 3.25% for gross up to ₹21,000, Karnataka professional tax). HR changes them to match the company.
/// </summary>
public class PayrollSettings
{
    public Guid TenantId { get; set; }

    public decimal PfEmployeeRate { get; set; } = 12m;
    public decimal PfEmployerRate { get; set; } = 12m;

    /// <summary>PF is worked out on basic up to this amount (the statutory wage ceiling)…</summary>
    public decimal PfWageCeiling { get; set; } = 15000m;

    /// <summary>…unless the company pays PF on the full basic.</summary>
    public bool PfOnFullBasic { get; set; }

    public decimal EsiEmployeeRate { get; set; } = 0.75m;
    public decimal EsiEmployerRate { get; set; } = 3.25m;

    /// <summary>ESI applies when the employee's monthly gross salary is at most this.</summary>
    public decimal EsiWageLimit { get; set; } = 21000m;

    /// <summary>Professional tax slabs as "from:amount" pairs on monthly gross, e.g. "0:0,25000:200" (Karnataka).</summary>
    public string ProfessionalTaxSlabs { get; set; } = "0:0,25000:200";

    public DateTime? UpdatedAtUtc { get; set; }
    public Guid? UpdatedBy { get; set; }
}

/// <summary>An employee's monthly salary from a date. A new row is added for each revision; older rows stay as history.</summary>
public class SalaryStructure
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid EmployeeId { get; set; }

    /// <summary>First day of the month this salary applies from.</summary>
    public DateOnly EffectiveFrom { get; set; }

    public decimal Basic { get; set; }
    public decimal Hra { get; set; }
    public decimal SpecialAllowance { get; set; }
    public decimal OtherAllowance { get; set; }

    public bool PfApplicable { get; set; } = true;
    public bool EsiApplicable { get; set; } = true;
    public bool PtApplicable { get; set; } = true;

    /// <summary>Income tax to deduct each month, entered by HR (worked out outside the system for now).</summary>
    public decimal MonthlyTds { get; set; }

    public string? Note { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid CreatedBy { get; set; }

    public decimal MonthlyGross => Basic + Hra + SpecialAllowance + OtherAllowance;
}

/// <summary>One month's payroll. A draft can be recalculated and adjusted; a finalized run is fixed and its payslips are published.</summary>
public class PayrollRun
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public string Status { get; set; } = PayrollStatuses.Draft;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid CreatedBy { get; set; }
    public DateTime? CalculatedAtUtc { get; set; }
    public DateTime? FinalizedAtUtc { get; set; }
    public Guid? FinalizedBy { get; set; }
}

public static class PayrollStatuses
{
    public const string Draft = "Draft";
    public const string Finalized = "Finalized";
}

/// <summary>
/// One employee's payslip in a run. Names, numbers and amounts are copied in when calculated, so a finalized payslip
/// never changes even if the employee record or salary changes later.
/// </summary>
public class Payslip
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid RunId { get; set; }
    public Guid EmployeeId { get; set; }

    // Snapshot of the employee
    public required string EmployeeCode { get; set; }
    public required string EmployeeName { get; set; }
    public string? Designation { get; set; }
    public string? Department { get; set; }
    public DateOnly DateOfJoining { get; set; }
    public string? Pan { get; set; }
    public string? Uan { get; set; }
    public string? EsiNumber { get; set; }
    public string? BankName { get; set; }
    public string? BankAccountNumber { get; set; }

    // Days
    public int DaysInMonth { get; set; }
    public decimal PayableDays { get; set; }
    public decimal LopDays { get; set; }

    // Full monthly salary (before days)
    public decimal FullBasic { get; set; }
    public decimal FullHra { get; set; }
    public decimal FullSpecial { get; set; }
    public decimal FullOther { get; set; }

    // Earned this month
    public decimal Basic { get; set; }
    public decimal Hra { get; set; }
    public decimal SpecialAllowance { get; set; }
    public decimal OtherAllowance { get; set; }

    /// <summary>One-off additions entered by HR (bonus, arrears, reimbursement).</summary>
    public decimal ExtraEarnings { get; set; }
    public decimal Gross { get; set; }

    public decimal PfEmployee { get; set; }
    public decimal EsiEmployee { get; set; }
    public decimal ProfessionalTax { get; set; }
    public decimal Tds { get; set; }

    /// <summary>One-off deductions entered by HR (advance recovery, fines).</summary>
    public decimal OtherDeductions { get; set; }
    public decimal TotalDeductions { get; set; }
    public decimal NetPay { get; set; }

    public decimal PfEmployer { get; set; }
    public decimal EsiEmployer { get; set; }

    /// <summary>HR's note on the payslip, e.g. what an extra earning was for.</summary>
    public string? Note { get; set; }

    /// <summary>Set when HR typed the TDS for this month instead of using the salary's monthly TDS.</summary>
    public bool TdsOverridden { get; set; }
}
