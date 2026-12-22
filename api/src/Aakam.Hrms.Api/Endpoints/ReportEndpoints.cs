using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using Aakam.Hrms.Api.Services;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Endpoints;

/// <summary>
/// Excel reports (MVP Step 7): the employee list and leave balances. The attendance register and salary register
/// are exported from their own pages (Attendance → Register, Payroll → run).
/// </summary>
public static class ReportEndpoints
{
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static RouteGroupBuilder MapReportEndpoints(this RouteGroupBuilder group)
    {
        var g = group.MapGroup("/reports").WithTags("Reports");
        g.MapGet("/employees", Employees).RequireAuthorization(Permissions.EmployeesRead);
        g.MapGet("/leave-balances", LeaveBalances).RequireAuthorization(Permissions.LeaveRead);
        return group;
    }

    private static async Task<IResult> Employees(bool? includeLeft, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var q = db.Employees.Include(e => e.Department).Include(e => e.Designation).Include(e => e.Manager)
            .Where(e => e.TenantId == me.TenantId);
        if (includeLeft != true) q = q.Where(e => e.Status != EmployeeStatuses.Exited);
        var people = await q.OrderBy(e => e.EmployeeCode).ToListAsync();

        (string Header, Func<Employee, object?> Value)[] cols =
        [
            ("Code", e => e.EmployeeCode), ("Name", e => e.FullName), ("Department", e => e.Department?.Name),
            ("Designation", e => e.Designation?.Name), ("Reports to", e => e.Manager?.FullName),
            ("Date of joining", e => e.DateOfJoining), ("Employment type", e => e.EmploymentType),
            ("Status", e => e.Status == EmployeeStatuses.OnNotice ? "On notice" : e.Status == EmployeeStatuses.Exited ? "Left" : e.Status),
            ("Last working day", e => e.ExitDate), ("Work location", e => e.WorkLocation),
            ("Work email", e => e.WorkEmail), ("Phone", e => e.Phone), ("Personal email", e => e.PersonalEmail),
            ("Gender", e => e.Gender), ("Date of birth", e => e.DateOfBirth), ("Blood group", e => e.BloodGroup),
            ("PAN", e => e.Pan), ("UAN", e => e.Uan), ("ESI number", e => e.EsiNumber),
            ("Bank", e => e.BankName), ("Account number", e => e.BankAccountNumber), ("IFSC", e => e.BankIfsc),
            ("Emergency contact", e => e.EmergencyContactName), ("Emergency phone", e => e.EmergencyContactPhone),
        ];
        var bytes = Sheet("Employees", $"Employee list — {DateTime.Today:d MMM yyyy} ({people.Count})",
            cols.Select(c => c.Header).ToArray(), people.Select(p => cols.Select(c => c.Value(p)).ToArray()).ToList(),
            textColumns: ["Phone", "UAN", "ESI number", "Account number"]);
        audit.Record("report.employees", null, "report", "employees", new { count = people.Count, includeLeft = includeLeft == true }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.File(bytes, Xlsx, $"employees-{DateTime.Today:yyyy-MM-dd}.xlsx");
    }

    private static async Task<IResult> LeaveBalances(int? year, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var y = year ?? DateTime.Today.Year;
        if (y is < 2000 or > 2100) return Results.Problem(statusCode: 400, title: "Check the details", detail: "Choose a year between 2000 and 2100.");
        var people = await db.Employees.Include(e => e.Department)
            .Where(e => e.TenantId == me.TenantId && e.DateOfJoining.Year <= y && (e.ExitDate == null || e.ExitDate.Value.Year >= y))
            .OrderBy(e => e.EmployeeCode).ToListAsync();
        var balances = await LeaveEndpoints.BalancesAsync(db, me.TenantId, people, y);
        var types = balances.Values.FirstOrDefault() ?? [];

        var headers = new List<string> { "Code", "Name", "Department" };
        foreach (var t in types)
            headers.AddRange(t.IsPaid
                ? [$"{t.Code} allowed", $"{t.Code} used", $"{t.Code} waiting", $"{t.Code} left"]
                : [$"{t.Code} taken"]);
        var rows = people.Select(p =>
        {
            var row = new List<object?> { p.EmployeeCode, p.FullName, p.Department?.Name };
            foreach (var b in balances[p.Id])
                if (b.IsPaid) row.AddRange([b.Allocated, b.Used, b.Pending, b.Available]);
                else row.Add(b.Used);
            return row.ToArray();
        }).ToList();

        var bytes = Sheet("Leave balances", $"Leave balances {y} ({people.Count} employees)", headers.ToArray(), rows);
        audit.Record("report.leave_balances", null, "report", "leave-balances", new { year = y }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.File(bytes, Xlsx, $"leave-balances-{y}.xlsx");
    }

    /// <summary>A sheet with a title row, a bold header row, frozen panes and sensible widths.</summary>
    private static byte[] Sheet(string name, string title, string[] headers, List<object?[]> rows, string[]? textColumns = null)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet(name);
        ws.Cell(1, 1).Value = title;
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        const int head = 3;
        for (var c = 0; c < headers.Length; c++)
        {
            ws.Cell(head, c + 1).Value = headers[c];
            if (textColumns?.Contains(headers[c]) == true) ws.Column(c + 1).Style.NumberFormat.Format = "@";
        }
        var header = ws.Range(head, 1, head, headers.Length);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF2FF");
        for (var r = 0; r < rows.Count; r++)
            for (var c = 0; c < rows[r].Length; c++)
            {
                var cell = ws.Cell(head + 1 + r, c + 1);
                switch (rows[r][c])
                {
                    case DateOnly d:
                        cell.Value = d.ToDateTime(TimeOnly.MinValue);
                        cell.Style.DateFormat.Format = "dd-mmm-yyyy";
                        break;
                    case string s when textColumns?.Contains(headers[c]) == true:
                        cell.Value = s; // keeps leading zeros and long numbers as typed
                        break;
                    case var v:
                        cell.Value = XLCellValue.FromObject(v);
                        break;
                }
            }
        ws.Columns(1, headers.Length).AdjustToContents(head, head + Math.Min(rows.Count, 200));
        foreach (var col in ws.Columns(1, headers.Length)) col.Width = Math.Min(Math.Max(col.Width, 9), 40);
        ws.SheetView.FreezeRows(head);
        ws.SheetView.FreezeColumns(2);
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
