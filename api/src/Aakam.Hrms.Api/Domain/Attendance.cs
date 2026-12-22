namespace Aakam.Hrms.Api.Domain;

/// <summary>
/// The office shift and attendance rules (MVP Step 4): one shift per company. Times are office local time.
/// </summary>
public class AttendanceSettings
{
    public Guid TenantId { get; set; }
    public TimeOnly ShiftStart { get; set; } = new(9, 30);
    public TimeOnly ShiftEnd { get; set; } = new(18, 30);

    /// <summary>Minutes after the shift start before a check-in counts as late.</summary>
    public int GraceMinutes { get; set; } = 15;

    /// <summary>Worked minutes needed for a full day; less but at least <see cref="HalfDayMinutes"/> is a half day.</summary>
    public int FullDayMinutes { get; set; } = 480;
    public int HalfDayMinutes { get; set; } = 240;

    /// <summary>Days off every week, e.g. "Sunday" or "Saturday,Sunday".</summary>
    public string WeeklyOffDays { get; set; } = "Sunday";

    /// <summary>Saturdays off by week of the month when Saturday is not a weekly off, e.g. "2,4" for 2nd and 4th.</summary>
    public string? OffSaturdays { get; set; }

    /// <summary>IANA time zone of the office.</summary>
    public string TimeZoneId { get; set; } = "Asia/Kolkata";

    public DateTime? UpdatedAtUtc { get; set; }
    public Guid? UpdatedBy { get; set; }
}

/// <summary>One employee's check-in and check-out for one office day.</summary>
public class AttendanceRecord
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid EmployeeId { get; set; }
    public DateOnly Date { get; set; }
    public DateTime CheckInUtc { get; set; }
    public DateTime? CheckOutUtc { get; set; }

    // Optional device location, only when the person allows it
    public double? CheckInLatitude { get; set; }
    public double? CheckInLongitude { get; set; }
    public double? CheckInAccuracyMeters { get; set; }
    public double? CheckOutLatitude { get; set; }
    public double? CheckOutLongitude { get; set; }
    public double? CheckOutAccuracyMeters { get; set; }

    /// <summary>Set when the times come from an approved correction or an HR edit rather than the person's own punch.</summary>
    public bool IsCorrected { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAtUtc { get; set; }
    public Guid? UpdatedBy { get; set; }
}

/// <summary>A request to fix a missed or wrong punch, decided by the employee's manager or HR.</summary>
public class AttendanceCorrection
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid EmployeeId { get; set; }
    public DateOnly Date { get; set; }
    public TimeOnly? CheckIn { get; set; }
    public TimeOnly? CheckOut { get; set; }
    public required string Reason { get; set; }
    public string Status { get; set; } = CorrectionStatuses.Pending;
    public Guid RequestedBy { get; set; }
    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? DecidedBy { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
    public string? DecisionNote { get; set; }
}

public static class CorrectionStatuses
{
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string Cancelled = "Cancelled";
}

/// <summary>A closed month: its attendance can no longer change (before payroll).</summary>
public class AttendanceMonthLock
{
    public Guid TenantId { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public DateTime LockedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid LockedBy { get; set; }
}
