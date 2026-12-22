using System.Net;
using System.Text;
using Aakam.Hrms.Api.Endpoints;
using Aakam.Hrms.Api.Tests.Infrastructure;
using ClosedXML.Excel;
using Microsoft.Extensions.Configuration;

namespace Aakam.Hrms.Api.Tests;

/// <summary>Dashboard, Excel reports and the backup status (MVP Step 7).</summary>
[Collection(ApiCollection.Name)]
public class DashboardAndReportTests(ApiFactory app)
{
    private async Task<(EmployeeDto Employee, HttpClient Client)> StaffAsync(HttpClient admin, Guid? managerId = null)
    {
        var res = await admin.PostJsonAsync("/api/v1/employees", new
        {
            firstName = "Dash", lastName = Guid.NewGuid().ToString("N")[..6], workEmail = Scenario.NewEmail("dash"),
            dateOfJoining = "2020-01-01", managerId, phone = "0987654321",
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

    [Fact]
    public async Task Staff_see_their_own_numbers_and_managers_see_what_waits_for_them()
    {
        var admin = await app.AdminAsync();
        var (boss, bossClient) = await StaffAsync(admin);
        var (_, staff) = await StaffAsync(admin, boss.Id);
        var cl = (await (await staff.GetAsync("/api/v1/leave/types")).ReadAsync<List<LeaveTypeDto>>()).Single(t => t.Code == "CL");
        var future = new DateOnly(2096, 3, 5);
        await staff.PostJsonAsync("/api/v1/leave/requests", new { leaveTypeId = cl.Id, fromDate = future, toDate = future, halfDay = false, reason = "Wedding" });

        var mine = await (await staff.GetAsync("/api/v1/dashboard")).ReadAsync<DashboardDto>();
        Assert.True(mine.EmployeeLinked);
        Assert.Equal(1, mine.MyPendingLeave);
        Assert.Null(mine.Headcount);          // HR-only sections are left out
        Assert.Null(mine.AttendanceToday);
        Assert.Null(mine.Payroll);
        Assert.Null(mine.Backup);

        var bosses = await (await bossClient.GetAsync("/api/v1/dashboard")).ReadAsync<DashboardDto>();
        Assert.Equal(1, bosses.ApprovalsWaiting);
    }

    [Fact]
    public async Task Administrators_see_headcount_attendance_payroll_and_backup()
    {
        var admin = await app.AdminAsync();
        await StaffAsync(admin);
        var d = await (await admin.GetAsync("/api/v1/dashboard")).ReadAsync<DashboardDto>();
        Assert.False(d.EmployeeLinked); // the test administrator has no employee record
        Assert.NotNull(d.Headcount);
        Assert.True(d.Headcount!.Active >= 1);
        Assert.NotEmpty(d.Headcount.ByDepartment);
        Assert.NotNull(d.AttendanceToday);
        Assert.True(d.AttendanceToday!.Expected >= 1);
        Assert.NotNull(d.Payroll);
        Assert.NotNull(d.Backup);
        Assert.False(d.Backup!.Configured); // no nightly task on a test machine
    }

    [Fact]
    public async Task Reports_download_as_excel_for_the_right_people()
    {
        var admin = await app.AdminAsync();
        var (emp, staff) = await StaffAsync(admin);

        var employees = await admin.GetAsync("/api/v1/reports/employees");
        Assert.Equal(HttpStatusCode.OK, employees.StatusCode);
        using (var wb = new XLWorkbook(await employees.Content.ReadAsStreamAsync()))
        {
            var ws = wb.Worksheets.First();
            Assert.Equal("Code", ws.Cell(3, 1).GetString());
            var row = ws.RowsUsed().First(r => r.Cell(1).GetString() == emp.EmployeeCode);
            Assert.Equal("0987654321", row.Cell(12).GetString()); // phone kept as text, leading zero intact
        }

        var balances = await admin.GetAsync("/api/v1/reports/leave-balances?year=2026");
        Assert.Equal(HttpStatusCode.OK, balances.StatusCode);
        using (var wb = new XLWorkbook(await balances.Content.ReadAsStreamAsync()))
            Assert.Contains(wb.Worksheets.First().Row(3).CellsUsed(), c => c.GetString() == "CL left");

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/v1/reports/employees")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/v1/reports/leave-balances")).StatusCode);
    }

    private static IConfiguration ConfigFor(string path) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Backup:StatusFile"] = path }).Build();

    [Fact]
    public void The_backup_status_file_written_by_the_nightly_task_is_understood()
    {
        var path = Path.Combine(Path.GetTempPath(), $"backup-status-{Guid.NewGuid():N}.json");
        try
        {
            Assert.False(DashboardEndpoints.ReadBackupStatus(ConfigFor(path)).Configured);

            // Windows PowerShell 5.1 writes UTF-8 with a byte-order mark
            var recent = DateTime.UtcNow.AddHours(-3).ToString("o");
            File.WriteAllText(path, $"{{ \"lastRunUtc\": \"{recent}\", \"ok\": true, \"file\": \"aakam-hrms-x.dump\", \"sizeMb\": 1.25, \"message\": \"Backup OK\" }}",
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            var ok = DashboardEndpoints.ReadBackupStatus(ConfigFor(path));
            Assert.True(ok.Configured && ok.Ok);
            Assert.Equal(1.25m, ok.SizeMb);

            var old = DateTime.UtcNow.AddDays(-3).ToString("o");
            File.WriteAllText(path, $"{{ \"lastRunUtc\": \"{old}\", \"ok\": true }}");
            var stale = DashboardEndpoints.ReadBackupStatus(ConfigFor(path));
            Assert.False(stale.Ok);
            Assert.Contains("more than two days", stale.Message);

            File.WriteAllText(path, "not json");
            Assert.False(DashboardEndpoints.ReadBackupStatus(ConfigFor(path)).Ok);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
