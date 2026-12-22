using System.Net;
using Aakam.Hrms.Api.Endpoints;
using Aakam.Hrms.Api.Tests.Infrastructure;

namespace Aakam.Hrms.Api.Tests;

/// <summary>Leave (MVP Step 5): types, balances, apply / approve / cancel, and approved leave in attendance.</summary>
[Collection(ApiCollection.Name)]
public class LeaveTests(ApiFactory app)
{
    // A far-future year no other test puts holidays in, so day counts are predictable
    private const int Year = 2095;

    private static DateOnly MondayIn(int month)
    {
        var d = new DateOnly(Year, month, 1);
        while (d.DayOfWeek != DayOfWeek.Monday) d = d.AddDays(1);
        return d;
    }

    private async Task<(EmployeeDto Employee, HttpClient Client)> StaffAsync(HttpClient admin, Guid? managerId = null)
    {
        var res = await admin.PostJsonAsync("/api/v1/employees", new
        {
            firstName = "Lv", lastName = Guid.NewGuid().ToString("N")[..6], workEmail = Scenario.NewEmail("lv"),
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

    private static async Task<LeaveTypeDto> TypeAsync(HttpClient client, string code) =>
        (await (await client.GetAsync("/api/v1/leave/types")).ReadAsync<List<LeaveTypeDto>>()).Single(t => t.Code == code);

    private static async Task<HttpResponseMessage> ApplyAsync(HttpClient client, LeaveTypeDto type, DateOnly from, DateOnly to, bool halfDay = false) =>
        await client.PostJsonAsync("/api/v1/leave/requests", new { leaveTypeId = type.Id, fromDate = from, toDate = to, halfDay, reason = "Family function" });

    private static async Task<LeaveBalanceDto> BalanceAsync(HttpClient client, string code) =>
        (await (await client.GetAsync($"/api/v1/leave/balances/mine?year={Year}")).ReadAsync<List<LeaveBalanceDto>>()).Single(b => b.Code == code);

    [Fact]
    public async Task The_standard_leave_types_exist()
    {
        var admin = await app.AdminAsync();
        var types = await (await admin.GetAsync("/api/v1/leave/types")).ReadAsync<List<LeaveTypeDto>>();
        Assert.Superset(new HashSet<string> { "CL", "SL", "EL", "LOP" }, types.Select(t => t.Code).ToHashSet());
        Assert.False(types.Single(t => t.Code == "LOP").IsPaid);
    }

    [Fact]
    public async Task Applying_counts_working_days_and_holds_the_balance_until_decided()
    {
        var admin = await app.AdminAsync();
        var (boss, bossClient) = await StaffAsync(admin);
        var (_, staff) = await StaffAsync(admin, boss.Id);
        var cl = await TypeAsync(staff, "CL");
        var mon = MondayIn(3);

        // Monday to Sunday: Sunday is off, so 6 days (Saturday is a working day by default)
        var preview = await (await staff.GetAsync($"/api/v1/leave/preview?from={mon:yyyy-MM-dd}&to={mon.AddDays(6):yyyy-MM-dd}")).ReadAsync<LeavePreviewDto>();
        Assert.Equal(6m, preview.Days);

        var res = await ApplyAsync(staff, cl, mon, mon.AddDays(1));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var req = await res.ReadAsync<LeaveRequestDto>();
        Assert.Equal((2m, "Pending"), (req.Days, req.Status));

        var bal = await BalanceAsync(staff, "CL");
        Assert.Equal((12m, 0m, 2m, 10m), (bal.Allocated!.Value, bal.Used, bal.Pending, bal.Available!.Value));
        Assert.Equal(HttpStatusCode.BadRequest, (await ApplyAsync(staff, cl, mon.AddDays(1), mon.AddDays(2))).StatusCode); // overlaps

        // The manager is told and approves; the balance moves from pending to used
        var pending = await (await bossClient.GetAsync("/api/v1/leave/requests/pending")).ReadAsync<List<LeaveRequestDto>>();
        Assert.Contains(pending, p => p.Id == req.Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostJsonAsync($"/api/v1/leave/requests/{req.Id}/decide", new { approve = true })).StatusCode);
        Assert.Equal("Approved", (await (await bossClient.PostJsonAsync($"/api/v1/leave/requests/{req.Id}/decide", new { approve = true })).ReadAsync<LeaveRequestDto>()).Status);
        bal = await BalanceAsync(staff, "CL");
        Assert.Equal((2m, 0m, 10m), (bal.Used, bal.Pending, bal.Available!.Value));

        // Attendance shows the leave
        var month = await (await staff.GetAsync($"/api/v1/attendance/my?year={Year}&month=3")).ReadAsync<MonthDto>();
        var day = month.Days.Single(d => d.Date == mon);
        Assert.Equal(("Leave", "CL", 1m), (day.Status, day.Code, day.Payable));
        Assert.Equal(2m, month.Summary.PaidLeave);
    }

    [Fact]
    public async Task Paid_leave_cannot_go_beyond_the_balance_but_loss_of_pay_can()
    {
        var admin = await app.AdminAsync();
        var (emp, staff) = await StaffAsync(admin);
        var cl = await TypeAsync(staff, "CL");
        var lop = await TypeAsync(staff, "LOP");

        // HR sets this person's CL for the year to 1 day
        var set = await admin.PutJsonAsync("/api/v1/leave/allocations", new { employeeId = emp.Id, leaveTypeId = cl.Id, year = Year, days = 1, note = "Joined late" });
        Assert.True((await set.ReadAsync<List<LeaveBalanceDto>>()).Single(b => b.Code == "CL").IsOverride);

        var mon = MondayIn(5);
        var tooMuch = await ApplyAsync(staff, cl, mon, mon.AddDays(1));
        Assert.Equal(HttpStatusCode.BadRequest, tooMuch.StatusCode);
        Assert.Contains("Loss of pay", (await tooMuch.ReadProblemAsync()).Detail);

        var unpaid = await (await ApplyAsync(staff, lop, mon, mon.AddDays(1))).ReadAsync<LeaveRequestDto>();
        await admin.PostJsonAsync($"/api/v1/leave/requests/{unpaid.Id}/decide", new { approve = true }); // no manager: HR decides
        var month = await (await staff.GetAsync($"/api/v1/attendance/my?year={Year}&month=5")).ReadAsync<MonthDto>();
        var day = month.Days.Single(d => d.Date == mon);
        Assert.Equal(("UnpaidLeave", "LOP", 0m), (day.Status, day.Code, day.Payable));
        Assert.Equal(2m, month.Summary.UnpaidLeave);
    }

    [Fact]
    public async Task Half_days_are_for_one_date_and_show_as_half_leave()
    {
        var admin = await app.AdminAsync();
        var (_, staff) = await StaffAsync(admin);
        var cl = await TypeAsync(staff, "CL");
        var el = await TypeAsync(staff, "EL");
        var wed = MondayIn(6).AddDays(2);

        Assert.Equal(HttpStatusCode.BadRequest, (await ApplyAsync(staff, cl, wed, wed.AddDays(1), halfDay: true)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ApplyAsync(staff, el, wed, wed, halfDay: true)).StatusCode); // EL: no half days
        var half = await (await ApplyAsync(staff, cl, wed, wed, halfDay: true)).ReadAsync<LeaveRequestDto>();
        Assert.Equal(0.5m, half.Days);
        await admin.PostJsonAsync($"/api/v1/leave/requests/{half.Id}/decide", new { approve = true });

        var month = await (await staff.GetAsync($"/api/v1/attendance/my?year={Year}&month=6")).ReadAsync<MonthDto>();
        Assert.Equal("½CL", month.Days.Single(d => d.Date == wed).Code);
    }

    [Fact]
    public async Task Cancelling_returns_the_days_and_rejecting_needs_a_reason()
    {
        var admin = await app.AdminAsync();
        var (_, staff) = await StaffAsync(admin);
        var (_, stranger) = await StaffAsync(admin);
        var sl = await TypeAsync(staff, "SL");
        var mon = MondayIn(8);

        var first = await (await ApplyAsync(staff, sl, mon, mon)).ReadAsync<LeaveRequestDto>();
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostJsonAsync($"/api/v1/leave/requests/{first.Id}/cancel", new { })).StatusCode);
        Assert.Equal("Cancelled", (await (await staff.PostJsonAsync($"/api/v1/leave/requests/{first.Id}/cancel", new { })).ReadAsync<LeaveRequestDto>()).Status);

        var second = await (await ApplyAsync(staff, sl, mon, mon.AddDays(2))).ReadAsync<LeaveRequestDto>();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJsonAsync($"/api/v1/leave/requests/{second.Id}/decide", new { approve = false })).StatusCode);
        await admin.PostJsonAsync($"/api/v1/leave/requests/{second.Id}/decide", new { approve = true });
        Assert.Equal(3m, (await BalanceAsync(staff, "SL")).Used);

        // Approved leave that has not started can still be withdrawn by the employee
        await staff.PostJsonAsync($"/api/v1/leave/requests/{second.Id}/cancel", new { });
        var bal = await BalanceAsync(staff, "SL");
        Assert.Equal((0m, 12m), (bal.Used, bal.Available!.Value));
    }

    [Fact]
    public async Task The_team_calendar_hides_the_leave_type_from_colleagues()
    {
        var admin = await app.AdminAsync();
        var (boss, bossClient) = await StaffAsync(admin);
        var (worker, workerClient) = await StaffAsync(admin, boss.Id);
        var (_, colleague) = await StaffAsync(admin);
        var mon = MondayIn(10);
        await ApplyAsync(workerClient, await TypeAsync(workerClient, "SL"), mon, mon);

        LeaveCalendarEntry Entry(List<LeaveCalendarEntry> list) => list.Single(e => e.EmployeeId == worker.Id);
        var seen = Entry(await (await colleague.GetAsync($"/api/v1/leave/calendar?year={Year}&month=10")).ReadAsync<List<LeaveCalendarEntry>>());
        Assert.Null(seen.TypeCode);
        Assert.Equal("Pending", seen.Status);
        Assert.Equal("SL", Entry(await (await bossClient.GetAsync($"/api/v1/leave/calendar?year={Year}&month=10")).ReadAsync<List<LeaveCalendarEntry>>()).TypeCode);
        Assert.Equal("SL", Entry(await (await admin.GetAsync($"/api/v1/leave/calendar?year={Year}&month=10")).ReadAsync<List<LeaveCalendarEntry>>()).TypeCode);
    }

    [Fact]
    public async Task Hr_manages_leave_types()
    {
        var admin = await app.AdminAsync();
        var code = "T" + Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();
        var created = await admin.PostJsonAsync("/api/v1/leave/types", new { code = code.ToLowerInvariant(), name = "Test leave", annualQuota = 2.5, isPaid = true, allowHalfDay = true });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var type = await created.ReadAsync<LeaveTypeDto>();
        Assert.Equal((code, 2.5m), (type.Code, type.AnnualQuota));

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJsonAsync("/api/v1/leave/types", new { code, name = "Again", annualQuota = 1, isPaid = true, allowHalfDay = false })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJsonAsync("/api/v1/leave/types", new { code = "X1", name = "Odd", annualQuota = 1.3, isPaid = true, allowHalfDay = false })).StatusCode);

        var off = await admin.PutJsonAsync($"/api/v1/leave/types/{type.Id}", new { code, name = "Test leave", annualQuota = 2.5, isPaid = true, allowHalfDay = true, isActive = false });
        Assert.False((await off.ReadAsync<LeaveTypeDto>()).IsActive);

        var (_, staff) = await StaffAsync(admin);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostJsonAsync("/api/v1/leave/types", new { code = "ZZ", name = "Mine", annualQuota = 5, isPaid = true, allowHalfDay = true })).StatusCode);
        Assert.DoesNotContain(await (await staff.GetAsync("/api/v1/leave/types")).ReadAsync<List<LeaveTypeDto>>(), t => t.Code == code);
    }
}
