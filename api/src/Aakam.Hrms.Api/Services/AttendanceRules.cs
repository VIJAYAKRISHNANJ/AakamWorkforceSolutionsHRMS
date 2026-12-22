using Aakam.Hrms.Api.Domain;

namespace Aakam.Hrms.Api.Services;

/// <summary>How a day is shown: the status plus the details behind it.</summary>
public record DayResult(
    DateOnly Date, string Status, string Code, bool Late, int WorkedMinutes,
    TimeOnly? CheckIn, TimeOnly? CheckOut, bool IsCorrected, string? HolidayName);

public record MonthSummary(
    int Present, int HalfDays, int Absent, int MissedPunches, int Late, int Holidays, int WeeklyOffs,
    decimal PayableDays, int WorkedMinutes);

/// <summary>
/// Turns punches into day statuses (MVP Step 4). Pure functions, no database, so the rules are easy to test.
/// Present: worked at least the full-day minutes. Half day: at least the half-day minutes. Late: check-in after
/// shift start + grace on a working day. A past day with a check-in but no check-out is a missed punch.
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
    }

    private static readonly Dictionary<string, string> Codes = new()
    {
        [Statuses.Present] = "P", [Statuses.HalfDay] = "HD", [Statuses.Absent] = "A", [Statuses.MissedPunch] = "MP",
        [Statuses.InProgress] = "IN", [Statuses.NotCheckedIn] = "", [Statuses.Holiday] = "H", [Statuses.WeeklyOff] = "WO",
        [Statuses.Upcoming] = "", [Statuses.NotEmployed] = "-",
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

    public static DayResult Evaluate(DateOnly date, DateOnly today, AttendanceRecord? record, AttendanceSettings s,
        TimeZoneInfo tz, string? holidayName, DateOnly joined, DateOnly? left)
    {
        DayResult Day(string status, bool late = false, int worked = 0, TimeOnly? inT = null, TimeOnly? outT = null) =>
            new(date, status, Codes[status], late, worked, inT, outT, record?.IsCorrected ?? false, holidayName);

        if (date < joined || (left is { } l && date > l)) return Day(Statuses.NotEmployed);
        var weeklyOff = IsWeeklyOff(date, s);

        if (record is not null)
        {
            var checkIn = LocalTime(record.CheckInUtc, tz);
            var workingDay = holidayName is null && !weeklyOff;
            var late = workingDay && checkIn > s.ShiftStart.AddMinutes(s.GraceMinutes);
            if (record.CheckOutUtc is not { } outUtc)
                return Day(date >= today ? Statuses.InProgress : Statuses.MissedPunch, late, 0, checkIn);

            var worked = (int)Math.Max(0, (outUtc - record.CheckInUtc).TotalMinutes);
            var checkOut = LocalTime(outUtc, tz);
            var status = worked >= s.FullDayMinutes ? Statuses.Present
                : worked >= s.HalfDayMinutes ? Statuses.HalfDay
                : workingDay ? Statuses.Absent
                : holidayName is not null ? Statuses.Holiday : Statuses.WeeklyOff; // a short visit on a day off stays a day off
            return Day(status, late, worked, checkIn, checkOut);
        }

        if (holidayName is not null) return Day(Statuses.Holiday);
        if (weeklyOff) return Day(Statuses.WeeklyOff);
        if (date > today) return Day(Statuses.Upcoming);
        return Day(date == today ? Statuses.NotCheckedIn : Statuses.Absent);
    }

    /// <summary>Totals for a month. Payable days = present + half of half days + holidays + weekly offs (leave comes in Step 5).</summary>
    public static MonthSummary Summarize(IEnumerable<DayResult> days)
    {
        var list = days.ToList();
        int Count(string status) => list.Count(d => d.Status == status);
        var present = Count(Statuses.Present);
        var half = Count(Statuses.HalfDay);
        var holidays = Count(Statuses.Holiday);
        var offs = Count(Statuses.WeeklyOff);
        return new MonthSummary(present, half, Count(Statuses.Absent), Count(Statuses.MissedPunch), list.Count(d => d.Late),
            holidays, offs, present + half * 0.5m + holidays + offs, list.Sum(d => d.WorkedMinutes));
    }
}
