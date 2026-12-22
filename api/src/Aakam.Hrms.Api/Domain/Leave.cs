namespace Aakam.Hrms.Api.Domain;

/// <summary>
/// A kind of leave such as Casual Leave (MVP Step 5). Paid types have a yearly quota; an unpaid type (Loss of Pay)
/// has no limit and its days are not payable. The leave year is the calendar year.
/// </summary>
public class LeaveType : TenantEntity
{
    public required string Code { get; set; }
    public required string Name { get; set; }

    /// <summary>Days per year for paid types. New joiners get a share for the months left in their first year.</summary>
    public decimal AnnualQuota { get; set; }
    public bool IsPaid { get; set; } = true;
    public bool AllowHalfDay { get; set; } = true;

    public static readonly (string Code, string Name, decimal Quota, bool Paid, bool HalfDay)[] Defaults =
    [
        ("CL", "Casual leave", 12, true, true),
        ("SL", "Sick leave", 12, true, true),
        ("EL", "Earned leave", 15, true, false),
        ("LOP", "Loss of pay", 0, false, true),
    ];
}

/// <summary>HR's override of one employee's days of one leave type for one year (instead of the type's quota).</summary>
public class LeaveAllocation
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid EmployeeId { get; set; }
    public Guid LeaveTypeId { get; set; }
    public int Year { get; set; }
    public decimal Days { get; set; }
    public string? Note { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid UpdatedBy { get; set; }
}

/// <summary>A request for leave from one date to another (inside one calendar year), or half of one day.</summary>
public class LeaveRequest
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid EmployeeId { get; set; }
    public Guid LeaveTypeId { get; set; }
    public LeaveType? LeaveType { get; set; }
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public bool HalfDay { get; set; }

    /// <summary>Working days taken: weekly offs and public holidays in the range are not counted.</summary>
    public decimal Days { get; set; }
    public required string Reason { get; set; }
    public string Status { get; set; } = LeaveStatuses.Pending;
    public Guid RequestedBy { get; set; }
    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? DecidedBy { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
    public string? DecisionNote { get; set; }
}

public static class LeaveStatuses
{
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string Cancelled = "Cancelled";
}
