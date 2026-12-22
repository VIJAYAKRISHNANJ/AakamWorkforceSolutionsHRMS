using Aakam.Hrms.Api.Domain;
using Aakam.Hrms.Api.Services;
using St = Aakam.Hrms.Api.Services.AttendanceRules.Statuses;

namespace Aakam.Hrms.Api.Tests;

/// <summary>The shift rules on their own (no database): late, half day, missed punch, holidays and weekly offs.</summary>
public class AttendanceRulesTests
{
    private static readonly AttendanceSettings Rules = new() { OffSaturdays = "2,4" }; // 9:30–18:30, 15 min grace, Sunday off
    private static readonly TimeZoneInfo Tz = AttendanceRules.Zone(Rules);
    private static readonly DateOnly Joined = new(2025, 1, 1);

    // Monday 2 March 2026 is a working day
    private static readonly DateOnly Monday = new(2026, 3, 2);
    private static readonly DateOnly Today = new(2026, 3, 20);

    private static AttendanceRecord Punch(DateOnly date, string checkIn, string? checkOut) => new()
    {
        Date = date,
        CheckInUtc = AttendanceRules.ToUtc(date, TimeOnly.Parse(checkIn), Tz),
        CheckOutUtc = checkOut is null ? null : AttendanceRules.ToUtc(date, TimeOnly.Parse(checkOut), Tz),
    };

    private static DayResult Day(DateOnly date, AttendanceRecord? rec, string? holiday = null, DateOnly? today = null) =>
        AttendanceRules.Evaluate(date, today ?? Today, rec, Rules, Tz, holiday, Joined, null);

    [Theory]
    [InlineData("09:30", "18:30", St.Present, false)]
    [InlineData("09:45", "18:30", St.Present, false)]   // inside the 15 minute grace
    [InlineData("09:46", "18:30", St.Present, true)]    // late, but still a full day
    [InlineData("09:30", "14:00", St.HalfDay, false)]   // 4.5 hours
    [InlineData("09:30", "12:00", St.Absent, false)]    // under 4 hours
    public void Worked_time_and_check_in_time_set_the_day(string checkIn, string checkOut, string status, bool late)
    {
        var d = Day(Monday, Punch(Monday, checkIn, checkOut));
        Assert.Equal(status, d.Status);
        Assert.Equal(late, d.Late);
    }

    [Fact]
    public void A_past_day_without_check_out_is_a_missed_punch_and_today_is_in_progress()
    {
        Assert.Equal(St.MissedPunch, Day(Monday, Punch(Monday, "09:30", null)).Status);
        Assert.Equal(St.InProgress, Day(Monday, Punch(Monday, "09:30", null), today: Monday).Status);
    }

    [Fact]
    public void Days_without_punches_follow_the_calendar()
    {
        Assert.Equal(St.Absent, Day(Monday, null).Status);
        Assert.Equal(St.NotCheckedIn, Day(Monday, null, today: Monday).Status);
        Assert.Equal(St.Upcoming, Day(Today.AddDays(3), null).Status);
        Assert.Equal(St.Holiday, Day(Monday, null, "Holi").Status);
        Assert.Equal(St.WeeklyOff, Day(new DateOnly(2026, 3, 1), null).Status);  // Sunday
        Assert.Equal(St.WeeklyOff, Day(new DateOnly(2026, 3, 14), null).Status); // 2nd Saturday
        Assert.Equal(St.Absent, Day(new DateOnly(2026, 3, 7), null).Status);     // 1st Saturday is a working day
        Assert.Equal(St.NotEmployed, Day(new DateOnly(2024, 12, 31), null).Status);
    }

    [Fact]
    public void Coming_in_on_a_holiday_is_not_late_and_a_short_visit_stays_a_holiday()
    {
        var full = Day(Monday, Punch(Monday, "11:00", "19:30"), "Holi");
        Assert.Equal(St.Present, full.Status);
        Assert.False(full.Late);
        Assert.Equal(St.Holiday, Day(Monday, Punch(Monday, "11:00", "12:00"), "Holi").Status);
    }

    [Fact]
    public void The_month_summary_counts_payable_days()
    {
        var days = new[]
        {
            Day(Monday, Punch(Monday, "09:50", "18:30")),            // present, late
            Day(Monday.AddDays(1), Punch(Monday.AddDays(1), "09:30", "14:00")), // half day
            Day(Monday.AddDays(2), null),                            // absent
            Day(Monday.AddDays(3), null, "Holi"),                    // holiday
            Day(new DateOnly(2026, 3, 8), null),                     // Sunday
        };
        var s = AttendanceRules.Summarize(days);
        Assert.Equal((1, 1, 1, 1, 1, 1), (s.Present, s.HalfDays, s.Absent, s.Late, s.Holidays, s.WeeklyOffs));
        Assert.Equal(3.5m, s.PayableDays);
    }
}
