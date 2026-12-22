using System.Net;
using Aakam.Hrms.Api.Endpoints;
using Aakam.Hrms.Api.Tests.Infrastructure;
using ClosedXML.Excel;

namespace Aakam.Hrms.Api.Tests;

/// <summary>Attendance (MVP Step 4): punches, corrections and approvals, register, export and month locks.</summary>
[Collection(ApiCollection.Name)]
public class AttendanceTests(ApiFactory app)
{
    /// <summary>An employee (joined in 2020) with a sign-in, optionally reporting to <paramref name="managerId"/>.</summary>
    private async Task<(EmployeeDto Employee, HttpClient Client)> StaffAsync(HttpClient admin, Guid? managerId = null)
    {
        var res = await admin.PostJsonAsync("/api/v1/employees", new
        {
            firstName = "Att", lastName = Guid.NewGuid().ToString("N")[..6], workEmail = Scenario.NewEmail("att"),
            dateOfJoining = "2020-01-01", managerId,
        });
        if (res.StatusCode != HttpStatusCode.OK) Assert.Fail((await res.ReadProblemAsync()).Detail);
        var emp = await res.ReadAsync<EmployeeDto>();
        var acct = await (await admin.PostJsonAsync($"/api/v1/employees/{emp.Id}/account", new { })).ReadAsync<TempPasswordResponse>();
        var client = app.CreateClient();
        var first = await client.LoginAsync(acct.User.Email, acct.TemporaryPassword);
        var changed = await client.WithToken(first.AccessToken).PostJsonAsync("/api/v1/auth/change-password",
            new { currentPassword = acct.TemporaryPassword, newPassword = "Ready@Pass789" });
        client.WithToken((await changed.ReadAsync<LoginResponse>()).AccessToken);
        return (emp, client);
    }

    private static async Task<DateOnly> TodayAsync(HttpClient client) =>
        (await (await client.GetAsync("/api/v1/attendance/today")).ReadAsync<TodayDto>()).Date;

    [Fact]
    public async Task Staff_check_in_once_and_can_check_out_again()
    {
        var admin = await app.AdminAsync();
        var (_, staff) = await StaffAsync(admin);

        var checkedIn = await staff.PostJsonAsync("/api/v1/attendance/check-in", new { latitude = 12.97, longitude = 77.59, accuracyMeters = 30 });
        Assert.Equal(HttpStatusCode.OK, checkedIn.StatusCode);
        var today = await checkedIn.ReadAsync<TodayDto>();
        Assert.Equal("InProgress", today.Day.Status);
        Assert.True(today.LocationAtCheckIn);

        var again = await staff.PostJsonAsync("/api/v1/attendance/check-in", new { });
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        Assert.Contains("already checked in", (await again.ReadProblemAsync()).Detail);

        var outOnce = await (await staff.PostJsonAsync("/api/v1/attendance/check-out", new { })).ReadAsync<TodayDto>();
        Assert.NotNull(outOnce.Day.CheckOut);
        Assert.False(outOnce.LocationAtCheckOut);
        Assert.Equal(HttpStatusCode.OK, (await staff.PostJsonAsync("/api/v1/attendance/check-out", new { })).StatusCode);
    }

    [Fact]
    public async Task Punching_needs_a_linked_record_and_a_sensible_location()
    {
        var admin = await app.AdminAsync(); // the admin has no employee record
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostJsonAsync("/api/v1/attendance/check-in", new { })).StatusCode);

        var (_, staff) = await StaffAsync(admin);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await staff.PostJsonAsync("/api/v1/attendance/check-in", new { latitude = 120.0, longitude = 77.0 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await staff.PostJsonAsync("/api/v1/attendance/check-out", new { })).StatusCode); // not checked in yet
    }

    [Fact]
    public async Task The_manager_approves_a_correction_and_the_day_becomes_present()
    {
        var admin = await app.AdminAsync();
        var (boss, bossClient) = await StaffAsync(admin);
        var (worker, workerClient) = await StaffAsync(admin, boss.Id);
        var (_, stranger) = await StaffAsync(admin);
        var day = (await TodayAsync(workerClient)).AddDays(-1);

        Assert.Equal(HttpStatusCode.BadRequest, (await workerClient.PostJsonAsync("/api/v1/attendance/corrections",
            new { date = day, checkIn = "18:00", checkOut = "09:00", reason = "Forgot to punch" })).StatusCode);
        var req = await workerClient.PostJsonAsync("/api/v1/attendance/corrections",
            new { date = day, checkIn = "09:20", checkOut = "18:40", reason = "Forgot to punch" });
        Assert.Equal(HttpStatusCode.OK, req.StatusCode);
        var correction = await req.ReadAsync<CorrectionDto>();
        Assert.Equal(HttpStatusCode.BadRequest, (await workerClient.PostJsonAsync("/api/v1/attendance/corrections",
            new { date = day, checkIn = "09:00", reason = "Second try" })).StatusCode); // one pending per day

        // The manager is told, and sees it waiting
        var bell = await (await bossClient.GetAsync("/api/v1/notifications")).ReadAsync<Services.PagedResult<NotificationDto>>();
        Assert.Contains(bell.Items, n => n.Title.Contains(worker.FullName));
        var pending = await (await bossClient.GetAsync("/api/v1/attendance/corrections/pending")).ReadAsync<List<CorrectionDto>>();
        Assert.Contains(pending, c => c.Id == correction.Id);

        // Not the worker, not an unrelated colleague
        Assert.Equal(HttpStatusCode.Forbidden, (await workerClient.PostJsonAsync($"/api/v1/attendance/corrections/{correction.Id}/decide", new { approve = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.PostJsonAsync($"/api/v1/attendance/corrections/{correction.Id}/decide", new { approve = true })).StatusCode);

        var approved = await bossClient.PostJsonAsync($"/api/v1/attendance/corrections/{correction.Id}/decide", new { approve = true });
        Assert.Equal("Approved", (await approved.ReadAsync<CorrectionDto>()).Status);

        var month = await (await workerClient.GetAsync($"/api/v1/attendance/my?year={day.Year}&month={day.Month}")).ReadAsync<MonthDto>();
        var result = month.Days.Single(d => d.Date == day);
        Assert.Equal("Present", result.Status);
        Assert.True(result.IsCorrected);
        Assert.Equal(new TimeOnly(9, 20), result.CheckIn);
    }

    [Fact]
    public async Task Rejecting_needs_a_reason_and_hr_decides_when_there_is_no_manager()
    {
        var admin = await app.AdminAsync();
        var (_, staff) = await StaffAsync(admin);
        var day = (await TodayAsync(staff)).AddDays(-2);
        var correction = await (await staff.PostJsonAsync("/api/v1/attendance/corrections",
            new { date = day, checkIn = "09:30", checkOut = "18:30", reason = "Phone battery died" })).ReadAsync<CorrectionDto>();

        var pending = await (await admin.GetAsync("/api/v1/attendance/corrections/pending")).ReadAsync<List<CorrectionDto>>();
        Assert.Contains(pending, c => c.Id == correction.Id);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJsonAsync($"/api/v1/attendance/corrections/{correction.Id}/decide", new { approve = false })).StatusCode);
        var rejected = await admin.PostJsonAsync($"/api/v1/attendance/corrections/{correction.Id}/decide", new { approve = false, note = "Not in office that day" });
        Assert.Equal("Rejected", (await rejected.ReadAsync<CorrectionDto>()).Status);

        var mine = await (await staff.GetAsync("/api/v1/attendance/corrections/mine")).ReadAsync<List<CorrectionDto>>();
        Assert.Equal("Not in office that day", mine.Single(c => c.Id == correction.Id).DecisionNote);
    }

    [Fact]
    public async Task The_register_and_export_show_everyone_and_locked_months_stay_fixed()
    {
        var admin = await app.AdminAsync();
        var (emp, staff) = await StaffAsync(admin);

        // HR fills in a past day directly
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutJsonAsync("/api/v1/attendance/records",
            new { employeeId = emp.Id, date = "2024-01-15", checkIn = "09:50", checkOut = "14:30" })).StatusCode);
        var register = await (await admin.GetAsync("/api/v1/attendance/register?year=2024&month=1")).ReadAsync<RegisterDto>();
        var row = register.Rows.Single(r => r.EmployeeId == emp.Id);
        Assert.Equal(31, row.Days.Count);
        Assert.Equal("HD", row.Days[14].Code); // 15 Jan, 4h40
        Assert.True(row.Days[14].Late);
        Assert.Equal("WO", row.Days[13].Code); // Sunday 14 Jan

        var export = await admin.GetAsync("/api/v1/attendance/register/export?year=2024&month=1");
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        using (var wb = new XLWorkbook(await export.Content.ReadAsStreamAsync()))
            Assert.Contains("Attendance register", wb.Worksheets.First().Cell(1, 1).GetString());

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/v1/attendance/register")).StatusCode);

        // Lock: not the current month; once locked, edits are refused until unlocked
        var now = await TodayAsync(staff);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJsonAsync("/api/v1/attendance/locks", new { year = now.Year, month = now.Month })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostJsonAsync("/api/v1/attendance/locks", new { year = 2024, month = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutJsonAsync("/api/v1/attendance/records",
            new { employeeId = emp.Id, date = "2024-01-16", checkIn = "09:30", checkOut = "18:30" })).StatusCode);
        Assert.True((await (await admin.GetAsync("/api/v1/attendance/register?year=2024&month=1")).ReadAsync<RegisterDto>()).Locked);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync("/api/v1/attendance/locks/2024/1")).StatusCode);
    }

    [Fact]
    public async Task Shift_rules_are_checked_before_saving()
    {
        var admin = await app.AdminAsync();
        var current = await (await admin.GetAsync("/api/v1/attendance/settings")).ReadAsync<AttendanceSettingsDto>();
        try
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutJsonAsync("/api/v1/attendance/settings",
                current with { ShiftEnd = "08:00" })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutJsonAsync("/api/v1/attendance/settings",
                current with { HalfDayMinutes = 600 })).StatusCode);

            var saved = await (await admin.PutJsonAsync("/api/v1/attendance/settings",
                current with { ShiftStart = "10:00", ShiftEnd = "19:00", WeeklyOffDays = ["sunday"], OffSaturdays = [4, 2] })).ReadAsync<AttendanceSettingsDto>();
            Assert.Equal("10:00", saved.ShiftStart);
            Assert.Equal([2, 4], saved.OffSaturdays);
        }
        finally
        {
            await admin.PutJsonAsync("/api/v1/attendance/settings", current);
        }
    }
}
