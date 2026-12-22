using Aakam.Hrms.Api.Domain;

namespace Aakam.Hrms.Api.Services;

/// <summary>How a day is shown: the status plus the details behind it. Payable is the day's share of pay (0, 0.5 or 1).</summary>
public record DayResult(
    DateOnly Date, string Status, string Code, bool Late, int WorkedMinutes,
    TimeOnly? CheckIn, TimeOnly? CheckOut, bool IsCorrected, string? HolidayName,
    string? LeaveCode = null, decimal Payable = 0);

public record MonthSummary(
    int Present, int HalfDays, int Absent, int MissedPunches, int Late, int Holidays, int WeeklyOffs,
    decimal PayableDays, int WorkedMinutes, decimal PaidLeave = 0, decimal UnpaidLeave = 0);

/// <summary>Approved leave on one day: its type code, whether it is paid, and whether it covers half the day.</summary>
public record LeaveOnDay(string Code, bool Paid, bool HalfDay);

/// <summary>
/// Turns punches and leave into day statuses (MVP Steps 4 and 5). Pure functions, no database, so the rules are easy
/// to test. Present: worked at least the full-day minutes. Half day: at least the half-day minutes. Late: check-in
/// after shift start + grace on a working day. A past day with a check-in but no check-out is a missed punch.
/// Approved leave on a working day replaces the punches; a half-day leave adds half a day to whatever was worked.
/// </summary>
public static class AttendanceRules
{
    public static class Statuses
    {
        public const string Present = "Present";
        public const string HalfDay = "HalfDay";
        public const string Absent = "Absent";
        public const string MissedPunch = "MissedPunch";
        public const string InProgress = "InProgress";
        public const string NotCheckedIn = "NotCheckedIn";
        public const string Holiday = "Holiday";
        public const string WeeklyOff = "WeeklyOff";
        public const string Upcoming = "Upcoming";
        public const string NotEmployed = "NotEmployed";
        public const string Leave = "Leave";
        public const string UnpaidLeave = "UnpaidLeave";
        public const string HalfDayLeave = "HalfDayLeave";
    }

    private static readonly Dictionary<string, string> Codes = new()
    {
        [Statuses.Present] = "P", [Statuses.HalfDay] = "HD", [Statuses.Absent] = "A", [Statuses.MissedPunch] = "MP",
        [Statuses.InProgress] = "IN", [Statuses.NotCheckedIn] = "", [Statuses.Holiday] = "H", [Statuses.WeeklyOff] = "WO",
        [Statuses.Upcoming] = "", [Statuses.NotEmployed] = "-",
    };

    private static readonly Dictionary<string, decimal> PayableOf = new()
    {
        [Statuses.Present] = 1, [Statuses.HalfDay] = 0.5m, [Statuses.Holiday] = 1, [Statuses.WeeklyOff] = 1,
    };

    public static TimeZoneInfo Zone(AttendanceSettings s) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(s.TimeZoneId, out var tz)
            ? tz
            : TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromMinutes(330), "India Standard Time", "IST");

    public static DateOnly LocalDate(DateTime utc, TimeZoneInfo tz) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz));

    public static TimeOnly LocalTime(DateTime utc, TimeZoneInfo tz) =>
        TimeOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz));

    public static DateTime ToUtc(DateOnly date, TimeOnly time, TimeZoneInfo tz) =>
        TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(time, DateTimeKind.Unspecified), tz);

    public static IReadOnlySet<DayOfWeek> OffDays(AttendanceSettings s) =>
        (s.WeeklyOffDays ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(d => Enum.TryParse<DayOfWeek>(d, true, out var day) ? day : (DayOfWeek?)null)
            .Where(d => d is not null).Select(d => d!.Value).ToHashSet();

    public static IReadOnlySet<int> OffSaturdayWeeks(AttendanceSettings s) =>
        (s.OffSaturdays ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(w => int.TryParse(w, out var n) ? n : 0).Where(n => n is >= 1 and <= 5).ToHashSet();

    /// <summary>A weekly off day, or a Saturday that is off in that week of the month (e.g. 2nd and 4th).</summary>
    public static bool IsWeeklyOff(DateOnly date, AttendanceSettings s) =>
        OffDays(s).Contains(date.DayOfWeek)
        || (date.DayOfWeek == DayOfWeek.Saturday && OffSaturdayWeeks(s).Contains((date.Day - 1) / 7 + 1));

    /// <summary>Working days from <paramref name="from"/> to <paramref name="to"/>: weekly offs and public holidays are skipped.</summary>
    public static decimal LeaveDays(DateOnly from, DateOnly to, bool halfDay, AttendanceSettings s, IReadOnlySet<DateOnly> holidays)
    {
        var count = 0;
        for (var d = from; d <= to; d = d.AddDays(1))
            if (!IsWeeklyOff(d, s) && !holidays.Contains(d)) count++;
        return halfDay ? Math.Min(count, 1) * 0.5m : count;
    }

    public static DayResult Evaluate(DateOnly date, DateOnly today, AttendanceRecord? record, AttendanceSettings s,
        TimeZoneInfo tz, string? holidayName, DateOnly joined, DateOnly? left, LeaveOnDay? leave = null)
    {
        DayResult Day(string status, bool late = false, int worked = 0, TimeOnly? inT = null, TimeOnly? outT = null,
            string? code = null, decimal? payable = null) =>
            new(date, status, code ?? Codes[status], late, worked, inT, outT, record?.IsCorrected ?? false, holidayName,
                leave?.Code, payable ?? PayableOf.GetValueOrDefault(status));

        if (date < joined || (left is { } l && date > l)) return Day(Statuses.NotEmployed);
        var weeklyOff = IsWeeklyOff(date, s);
        var workingDay = holidayName is null && !weeklyOff;

        // Approved full-day leave on a working day: the day is leave, whatever was punched
        if (leave is { HalfDay: false } && workingDay)
            return leave.Paid
                ? Day(Statuses.Leave, code: leave.Code, payable: 1)
                : Day(Statuses.UnpaidLeave, code: "LOP", payable: 0);

        DayResult worked;
        if (record is not null)
        {
            var checkIn = LocalTime(record.CheckInUtc, tz);
            var late = workingDay && checkIn > s.ShiftStart.AddMinutes(s.GraceMinutes) && leave is null;
            if (record.CheckOutUtc is not { } outUtc)
                worked = Day(date >= today ? Statuses.InProgress : Statuses.MissedPunch, late, 0, checkIn);
            else
            {
                var minutes = (int)Math.Max(0, (outUtc - record.CheckInUtc).TotalMinutes);
                var checkOut = LocalTime(outUtc, tz);
                var status = minutes >= s.FullDayMinutes ? Statuses.Present
                    : minutes >= s.HalfDayMinutes ? Statuses.HalfDay
                    : workingDay ? Statuses.Absent
                    : holidayName is not null ? Statuses.Holiday : Statuses.WeeklyOff; // a short visit on a day off stays a day off
                worked = Day(status, late, minutes, checkIn, checkOut);
            }
        }
        else if (holidayName is not null) worked = Day(Statuses.Holiday);
        else if (weeklyOff) worked = Day(Statuses.WeeklyOff);
        else if (date > today) worked = Day(Statuses.Upcoming);
        else worked = Day(date == today ? Statuses.NotCheckedIn : Statuses.Absent);

        // Half-day leave on a working day: half from the leave (if paid), half if at least a half day was worked
        if (leave is { HalfDay: true } && workingDay)
        {
            var workedHalf = worked.WorkedMinutes >= s.HalfDayMinutes ? 0.5m : 0;
            return worked with
            {
                Status = Statuses.HalfDayLeave,
                Code = "½" + (leave.Paid ? leave.Code : "LOP"),
                Payable = (leave.Paid ? 0.5m : 0) + workedHalf,
            };
        }
        return worked;
    }

    /// <summary>Totals for a month. Payable days = the sum of each day's payable share (present, half days, holidays, weekly offs, paid leave).</summary>
    public static MonthSummary Summarize(IEnumerable<DayResult> days)
    {
        var list = days.ToList();
        int Count(string status) => list.Count(d => d.Status == status);
        var paid = list.Where(d => d.Status == Statuses.Leave).Sum(_ => 1m)
                   + list.Where(d => d.Status == Statuses.HalfDayLeave && !d.Code.EndsWith("LOP")).Sum(_ => 0.5m);
        var unpaid = list.Where(d => d.Status == Statuses.UnpaidLeave).Sum(_ => 1m)
                     + list.Where(d => d.Status == Statuses.HalfDayLeave && d.Code.EndsWith("LOP")).Sum(_ => 0.5m);
        return new MonthSummary(Count(Statuses.Present), Count(Statuses.HalfDay), Count(Statuses.Absent), Count(Statuses.MissedPunch),
            list.Count(d => d.Late), Count(Statuses.Holiday), Count(Statuses.WeeklyOff), list.Sum(d => d.Payable),
            list.Sum(d => d.WorkedMinutes), paid, unpaid);
    }
}
