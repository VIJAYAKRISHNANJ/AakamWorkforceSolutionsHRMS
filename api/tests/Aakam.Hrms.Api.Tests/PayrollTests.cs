using System.Net;
using Aakam.Hrms.Api.Domain;
using Aakam.Hrms.Api.Endpoints;
using Aakam.Hrms.Api.Tests.Infrastructure;
using ClosedXML.Excel;

namespace Aakam.Hrms.Api.Tests;

/// <summary>Payroll (MVP Step 6): salaries, the run from locked attendance, adjustments, finalizing and payslips.</summary>
[Collection(ApiCollection.Name)]
public class PayrollTests(ApiFactory app)
{
    private async Task<(EmployeeDto Employee, HttpClient Client)> StaffAsync(HttpClient admin)
    {
        var res = await admin.PostJsonAsync("/api/v1/employees", new
        {
            firstName = "Pay", lastName = Guid.NewGuid().ToString("N")[..6], workEmail = Scenario.NewEmail("pay"),
            dateOfJoining = "2020-01-01", pan = "ABCDE1234F", bankName = "State Bank of India", bankAccountNumber = "123456789012",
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

    private static Task<HttpResponseMessage> SalaryAsync(HttpClient admin, Guid employeeId, string from = "2023-01-01", decimal basic = 15000) =>
        admin.PostJsonAsync("/api/v1/payroll/salaries", new
        {
            employeeId, effectiveFrom = from, basic, hra = 6000, specialAllowance = 4000, otherAllowance = 0,
            pfApplicable = true, esiApplicable = true, ptApplicable = true, monthlyTds = 0,
        });

    /// <summary>Marks every working day of the month present (9:30–18:30), so the whole month is paid.</summary>
    private static async Task FullMonthAsync(HttpClient admin, Guid employeeId, int year, int month)
    {
        var days = DateTime.DaysInMonth(year, month);
        for (var d = 1; d <= days; d++)
        {
            var date = new DateOnly(year, month, d);
            if (date.DayOfWeek == DayOfWeek.Sunday) continue;
            var res = await admin.PutJsonAsync("/api/v1/attendance/records", new { employeeId, date, checkIn = "09:30", checkOut = "18:30" });
            Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        }
    }

    private static async Task<PayrollRunDetail> RunAsync(HttpClient admin, int year, int month)
    {
        var res = await admin.PostJsonAsync("/api/v1/payroll/runs", new { year, month });
        if (res.StatusCode != HttpStatusCode.OK) Assert.Fail((await res.ReadProblemAsync()).Detail);
        return await res.ReadAsync<PayrollRunDetail>();
    }

    [Fact]
    public async Task A_full_month_run_pays_the_salary_and_publishes_payslips_on_finalize()
    {
        var admin = await app.AdminAsync();
        var (emp, staff) = await StaffAsync(admin);
        var (_, stranger) = await StaffAsync(admin);
        Assert.Equal(HttpStatusCode.OK, (await SalaryAsync(admin, emp.Id)).StatusCode);
        await FullMonthAsync(admin, emp.Id, 2023, 6);

        // Attendance must be locked before payroll
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJsonAsync("/api/v1/payroll/runs", new { year = 2023, month = 6 })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostJsonAsync("/api/v1/attendance/locks", new { year = 2023, month = 6 })).StatusCode);

        var run = await RunAsync(admin, 2023, 6);
        var slip = run.Payslips.Single(p => p.EmployeeId == emp.Id);
        Assert.Equal((30m, 0m), (slip.PayableDays, slip.LopDays));
        Assert.Equal((25000m, 1800m, 200m, 23000m), (slip.Gross, slip.PfEmployee, slip.ProfessionalTax, slip.NetPay));
        Assert.Contains(run.MissingSalary, m => m.EmployeeId != emp.Id); // colleagues without a salary are listed

        // A bonus on the draft, kept through a recalculation
        var adjusted = await (await admin.PutJsonAsync($"/api/v1/payroll/runs/{run.Run.Id}/payslips/{slip.Id}",
            new { extraEarnings = 1000, otherDeductions = 0, tds = (decimal?)null, note = "Diwali bonus" })).ReadAsync<Payslip>();
        Assert.Equal(24000m, adjusted.NetPay);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutJsonAsync($"/api/v1/payroll/runs/{run.Run.Id}/payslips/{slip.Id}",
            new { extraEarnings = 0, otherDeductions = 99999, tds = (decimal?)null, note = "" })).StatusCode);
        var again = await (await admin.PostJsonAsync($"/api/v1/payroll/runs/{run.Run.Id}/recalculate")).ReadAsync<PayrollRunDetail>();
        Assert.Equal(1000m, again.Payslips.Single(p => p.EmployeeId == emp.Id).ExtraEarnings);

        // Not visible to the employee until finalized
        Assert.Empty(await (await staff.GetAsync("/api/v1/payroll/payslips/mine")).ReadAsync<List<MyPayslipDto>>());
        Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync($"/api/v1/payroll/payslips/{slip.Id}/pdf")).StatusCode);

        var final = await (await admin.PostJsonAsync($"/api/v1/payroll/runs/{run.Run.Id}/finalize")).ReadAsync<PayrollRunDetail>();
        Assert.Equal("Finalized", final.Run.Status);
        var mine = Assert.Single(await (await staff.GetAsync("/api/v1/payroll/payslips/mine")).ReadAsync<List<MyPayslipDto>>());
        Assert.Equal(24000m, mine.NetPay);

        var pdf = await staff.GetAsync($"/api/v1/payroll/payslips/{slip.Id}/pdf");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("%PDF"u8.ToArray(), (await pdf.Content.ReadAsByteArrayAsync())[..4]);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/v1/payroll/payslips/{slip.Id}/pdf")).StatusCode);

        // Finalized means fixed: no delete, no changes, attendance stays locked, salary changes start later
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.DeleteAsync($"/api/v1/payroll/runs/{run.Run.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJsonAsync($"/api/v1/payroll/runs/{run.Run.Id}/recalculate")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.DeleteAsync("/api/v1/attendance/locks/2023/6")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SalaryAsync(admin, emp.Id, "2023-06-01", 20000)).StatusCode);

        var export = await admin.GetAsync($"/api/v1/payroll/runs/{run.Run.Id}/export");
        using var wb = new XLWorkbook(await export.Content.ReadAsStreamAsync());
        Assert.Contains("Salary register", wb.Worksheets.First().Cell(1, 1).GetString());
    }

    [Fact]
    public async Task Days_without_attendance_are_loss_of_pay()
    {
        var admin = await app.AdminAsync();
        var (emp, _) = await StaffAsync(admin);
        await SalaryAsync(admin, emp.Id);
        await admin.PostJsonAsync("/api/v1/attendance/locks", new { year = 2023, month = 7 });

        // July 2023: no punches, so only the 5 Sundays are paid
        var run = await RunAsync(admin, 2023, 7);
        var slip = run.Payslips.Single(p => p.EmployeeId == emp.Id);
        Assert.Equal((5m, 26m), (slip.PayableDays, slip.LopDays));
        Assert.Equal(2419m, slip.Basic); // 15,000 × 5 ÷ 31
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/payroll/runs/{run.Run.Id}")).StatusCode);
    }

    [Fact]
    public async Task Salaries_keep_their_history()
    {
        var admin = await app.AdminAsync();
        var (emp, _) = await StaffAsync(admin);
        await SalaryAsync(admin, emp.Id, "2025-01-15", 15000); // any date: stored as the first of that month
        await SalaryAsync(admin, emp.Id, "2025-07-01", 18000);
        var history = await (await admin.GetAsync($"/api/v1/payroll/salaries/{emp.Id}")).ReadAsync<List<SalaryDto>>();
        Assert.Equal([new DateOnly(2025, 7, 1), new DateOnly(2025, 1, 1)], history.Select(h => h.EffectiveFrom));
        Assert.Equal(28000m, history[0].MonthlyGross);

        Assert.Equal(HttpStatusCode.BadRequest, (await SalaryAsync(admin, emp.Id, "2025-08-01", 0)).StatusCode); // basic needed
        var rows = await (await admin.GetAsync("/api/v1/payroll/salaries")).ReadAsync<List<EmployeeSalaryRow>>();
        Assert.Equal(18000m, rows.Single(r => r.EmployeeId == emp.Id).Current!.Basic);
    }

    [Fact]
    public async Task Only_payroll_staff_see_salaries_and_rates_are_checked()
    {
        var admin = await app.AdminAsync();
        var (_, staff) = await StaffAsync(admin);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/v1/payroll/runs")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/v1/payroll/salaries")).StatusCode);
        var (hr, _, _) = await app.ReadyUserAsync("HRAdmin");
        Assert.Equal(HttpStatusCode.Forbidden, (await hr.GetAsync("/api/v1/payroll/salaries")).StatusCode);

        var current = await (await admin.GetAsync("/api/v1/payroll/settings")).ReadAsync<PayrollSettingsDto>();
        try
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutJsonAsync("/api/v1/payroll/settings", current with { ProfessionalTaxSlabs = "25000-200" })).StatusCode);
            var saved = await (await admin.PutJsonAsync("/api/v1/payroll/settings", current with { ProfessionalTaxSlabs = "15000:150, 0:0, 20000:200" })).ReadAsync<PayrollSettingsDto>();
            Assert.Equal("0:0,15000:150,20000:200", saved.ProfessionalTaxSlabs);
        }
        finally
        {
            await admin.PutJsonAsync("/api/v1/payroll/settings", current);
        }
    }
}
