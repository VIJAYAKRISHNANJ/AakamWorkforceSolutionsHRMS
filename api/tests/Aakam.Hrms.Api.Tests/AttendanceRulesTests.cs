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
    public void Approved_leave_replaces_the_day_and_sets_its_pay()
    {
        var cl = new LeaveOnDay("CL", Paid: true, HalfDay: false);
        var lop = new LeaveOnDay("LOP", Paid: false, HalfDay: false);
        var halfCl = new LeaveOnDay("CL", Paid: true, HalfDay: true);

        var paid = AttendanceRules.Evaluate(Monday, Today, null, Rules, Tz, null, Joined, null, cl);
        Assert.Equal((St.Leave, "CL", 1m), (paid.Status, paid.Code, paid.Payable));
        var unpaid = AttendanceRules.Evaluate(Monday, Today, null, Rules, Tz, null, Joined, null, lop);
        Assert.Equal((St.UnpaidLeave, "LOP", 0m), (unpaid.Status, unpaid.Code, unpaid.Payable));

        // Half-day leave plus a morning's work (4.5 h) is a full paid day; with no work it is half a day
        var halfWorked = AttendanceRules.Evaluate(Monday, Today, Punch(Monday, "09:30", "14:00"), Rules, Tz, null, Joined, null, halfCl);
        Assert.Equal((St.HalfDayLeave, "½CL", 1m), (halfWorked.Status, halfWorked.Code, halfWorked.Payable));
        Assert.Equal(0.5m, AttendanceRules.Evaluate(Monday, Today, null, Rules, Tz, null, Joined, null, halfCl).Payable);

        // Leave never turns a holiday or weekly off into a leave day
        Assert.Equal(St.Holiday, AttendanceRules.Evaluate(Monday, Today, null, Rules, Tz, "Holi", Joined, null, cl).Status);

        var s = AttendanceRules.Summarize([paid, unpaid, halfWorked]);
        Assert.Equal((1.5m, 1m, 2m), (s.PaidLeave, s.UnpaidLeave, s.PayableDays));
    }

    [Fact]
    public void Leave_days_skip_weekly_offs_and_holidays()
    {
        var holi = new HashSet<DateOnly> { new(2026, 3, 4) };
        // Mon 2 to Sun 8 March: Sunday off, 4 March a holiday, Saturday 7 (1st Saturday) a working day
        Assert.Equal(5m, AttendanceRules.LeaveDays(new DateOnly(2026, 3, 2), new DateOnly(2026, 3, 8), false, Rules, holi));
        Assert.Equal(0.5m, AttendanceRules.LeaveDays(Monday, Monday, true, Rules, holi));
        Assert.Equal(0m, AttendanceRules.LeaveDays(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 1), false, Rules, holi));
    }

    [Theory]
    [InlineData("2024-06-15", 2026, 12)]   // joined before the year: full quota
    [InlineData("2026-07-10", 2026, 6)]    // July to December: 6 of 12 months
    [InlineData("2026-10-01", 2026, 3)]
    [InlineData("2026-12-20", 2026, 1)]    // 1 month of 12 days = 1
    [InlineData("2027-01-05", 2026, 0)]    // not yet joined
    public void New_joiners_get_a_share_of_the_yearly_quota(string joined, int year, decimal expected) =>
        Assert.Equal(expected, Endpoints.LeaveEndpoints.Prorated(12, DateOnly.Parse(joined), year));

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
