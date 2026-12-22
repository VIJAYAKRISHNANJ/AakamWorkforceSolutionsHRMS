using System.Globalization;
using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using Aakam.Hrms.Api.Services;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Endpoints;

public record PayrollSettingsDto(decimal PfEmployeeRate, decimal PfEmployerRate, decimal PfWageCeiling, bool PfOnFullBasic,
    decimal EsiEmployeeRate, decimal EsiEmployerRate, decimal EsiWageLimit, string ProfessionalTaxSlabs);

public record SalaryDto(Guid Id, Guid EmployeeId, DateOnly EffectiveFrom, decimal Basic, decimal Hra, decimal SpecialAllowance,
    decimal OtherAllowance, decimal MonthlyGross, bool PfApplicable, bool EsiApplicable, bool PtApplicable, decimal MonthlyTds,
    string? Note, DateTime CreatedAtUtc);
public record SaveSalaryRequest(Guid EmployeeId, DateOnly EffectiveFrom, decimal Basic, decimal Hra, decimal SpecialAllowance,
    decimal OtherAllowance, bool PfApplicable, bool EsiApplicable, bool PtApplicable, decimal MonthlyTds, string? Note);
public record EmployeeSalaryRow(Guid EmployeeId, string EmployeeCode, string Name, string? Department, string? Designation,
    string Status, SalaryDto? Current, SalaryDto? Upcoming);

public record PayrollRunDto(Guid Id, int Year, int Month, string Status, DateTime CreatedAtUtc, DateTime? CalculatedAtUtc,
    DateTime? FinalizedAtUtc, string? FinalizedByName, int Employees, decimal TotalGross, decimal TotalDeductions, decimal TotalNet,
    decimal EmployerContributions);
public record MissingSalary(Guid EmployeeId, string EmployeeCode, string Name);
public record PayrollRunDetail(PayrollRunDto Run, IReadOnlyList<Payslip> Payslips, IReadOnlyList<MissingSalary> MissingSalary);
public record CreateRunRequest(int Year, int Month);
public record AdjustPayslipRequest(decimal ExtraEarnings, decimal OtherDeductions, decimal? Tds, string? Note);
public record MyPayslipDto(Guid Id, int Year, int Month, decimal Gross, decimal TotalDeductions, decimal NetPay, decimal PayableDays,
    DateTime? FinalizedAtUtc);

/// <summary>
/// Payroll (MVP Step 6): salaries with history, statutory rates, the monthly run from locked attendance (paid days and
/// loss of pay), HR adjustments on a draft, finalizing (payslips published), payslip PDFs and the salary register.
/// </summary>
public static class PayrollEndpoints
{
    public static RouteGroupBuilder MapPayrollEndpoints(this RouteGroupBuilder group)
    {
        var g = group.MapGroup("/payroll").WithTags("Payroll");
        g.MapGet("/settings", GetSettings).RequireAuthorization(Permissions.PayrollRead);
        g.MapPut("/settings", UpdateSettings).RequireAuthorization(Permissions.PayrollManage);

        g.MapGet("/salaries", Salaries).RequireAuthorization(Permissions.PayrollRead);
        g.MapGet("/salaries/{employeeId:guid}", SalaryHistory).RequireAuthorization(Permissions.PayrollRead);
        g.MapPost("/salaries", SaveSalary).RequireAuthorization(Permissions.PayrollManage);
        g.MapDelete("/salaries/{id:guid}", DeleteSalary).RequireAuthorization(Permissions.PayrollManage);

        g.MapGet("/runs", Runs).RequireAuthorization(Permissions.PayrollRead);
        g.MapPost("/runs", CreateRun).RequireAuthorization(Permissions.PayrollManage);
        g.MapGet("/runs/{id:guid}", RunDetail).RequireAuthorization(Permissions.PayrollRead);
        g.MapPost("/runs/{id:guid}/recalculate", Recalculate).RequireAuthorization(Permissions.PayrollManage);
        g.MapPut("/runs/{id:guid}/payslips/{payslipId:guid}", Adjust).RequireAuthorization(Permissions.PayrollManage);
        g.MapPost("/runs/{id:guid}/finalize", FinalizeRun).RequireAuthorization(Permissions.PayrollManage);
        g.MapDelete("/runs/{id:guid}", DeleteRun).RequireAuthorization(Permissions.PayrollManage);
        g.MapGet("/runs/{id:guid}/export", Export).RequireAuthorization(Permissions.PayrollRead);

        g.MapGet("/payslips/mine", MyPayslips).RequireAuthorization();
        g.MapGet("/payslips/{id:guid}/pdf", PayslipPdfFile).RequireAuthorization();
        return group;
    }

    // ---------- Statutory settings ----------

    private static async Task<IResult> GetSettings(AppDbContext db, CurrentUser me) => Results.Ok(ToDto(await SettingsAsync(db, me.TenantId)));

    private static async Task<IResult> UpdateSettings(PayrollSettingsDto req, AppDbContext db, CurrentUser me, AuditService audit)
    {
        if (new[] { req.PfEmployeeRate, req.PfEmployerRate, req.EsiEmployeeRate, req.EsiEmployerRate }.Any(r => r is < 0 or > 50))
            return Bad("Rates are percentages from 0 to 50.");
        if (req.PfWageCeiling < 0 || req.EsiWageLimit < 0) return Bad("Ceilings and limits cannot be negative.");
        try { PayrollRules.ParseSlabs(req.ProfessionalTaxSlabs); }
        catch (FormatException ex) { return Bad(ex.Message); }
        if ((req.ProfessionalTaxSlabs ?? "").Length > 300) return Bad("The professional tax slabs are too long.");

        var s = await db.PayrollSettings.FirstOrDefaultAsync(x => x.TenantId == me.TenantId);
        var before = s is null ? null : ToDto(s);
        if (s is null)
        {
            s = new PayrollSettings { TenantId = me.TenantId };
            db.PayrollSettings.Add(s);
        }
        s.PfEmployeeRate = req.PfEmployeeRate;
        s.PfEmployerRate = req.PfEmployerRate;
        s.PfWageCeiling = req.PfWageCeiling;
        s.PfOnFullBasic = req.PfOnFullBasic;
        s.EsiEmployeeRate = req.EsiEmployeeRate;
        s.EsiEmployerRate = req.EsiEmployerRate;
        s.EsiWageLimit = req.EsiWageLimit;
        s.ProfessionalTaxSlabs = string.Join(",", PayrollRules.ParseSlabs(req.ProfessionalTaxSlabs)
            .Select(x => $"{x.From.ToString(CultureInfo.InvariantCulture)}:{x.Amount.ToString(CultureInfo.InvariantCulture)}"));
        s.UpdatedAtUtc = DateTime.UtcNow;
        s.UpdatedBy = me.Id;
        audit.Record("payroll.settings", null, "payroll_settings", me.TenantId.ToString(), new { before, after = ToDto(s) }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.Ok(ToDto(s));
    }

    // ---------- Salaries ----------

    private static async Task<IResult> Salaries(AppDbContext db, CurrentUser me)
    {
        var thisMonth = MonthStart(DateTime.Today);
        var people = await db.Employees.Include(e => e.Department).Include(e => e.Designation)
            .Where(e => e.TenantId == me.TenantId && e.Status != EmployeeStatuses.Exited)
            .OrderBy(e => e.FirstName).ThenBy(e => e.LastName).ToListAsync();
        var ids = people.Select(p => p.Id).ToList();
        var all = await db.SalaryStructures.Where(s => ids.Contains(s.EmployeeId)).ToListAsync();
        return Results.Ok(people.Select(p =>
        {
            var mine = all.Where(s => s.EmployeeId == p.Id).OrderBy(s => s.EffectiveFrom).ToList();
            var current = mine.LastOrDefault(s => s.EffectiveFrom <= thisMonth);
            var upcoming = mine.FirstOrDefault(s => s.EffectiveFrom > thisMonth);
            return new EmployeeSalaryRow(p.Id, p.EmployeeCode, p.FullName, p.Department?.Name, p.Designation?.Name, p.Status,
                current is null ? null : ToDto(current), upcoming is null ? null : ToDto(upcoming));
        }).ToList());
    }

    private static async Task<IResult> SalaryHistory(Guid employeeId, AppDbContext db, CurrentUser me)
    {
        if (!await db.Employees.AnyAsync(e => e.Id == employeeId && e.TenantId == me.TenantId)) return NotFound("That employee does not exist.");
        var list = await db.SalaryStructures.Where(s => s.EmployeeId == employeeId).OrderByDescending(s => s.EffectiveFrom).ToListAsync();
        return Results.Ok(list.Select(ToDto).ToList());
    }

    /// <summary>Adds a salary from the given month (or replaces the one already starting that month).</summary>
    private static async Task<IResult> SaveSalary(SaveSalaryRequest req, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var emp = await db.Employees.FirstOrDefaultAsync(e => e.Id == req.EmployeeId && e.TenantId == me.TenantId);
        if (emp is null) return NotFound("That employee does not exist.");
        var amounts = new[] { req.Basic, req.Hra, req.SpecialAllowance, req.OtherAllowance, req.MonthlyTds };
        if (amounts.Any(a => a < 0 || a > 10_000_000)) return Bad("Amounts must be between 0 and 1,00,00,000.");
        if (req.Basic <= 0) return Bad("Enter the basic salary.");
        if (req.EffectiveFrom.Year < 2000) return Bad("Choose the month the salary starts from.");
        var from = new DateOnly(req.EffectiveFrom.Year, req.EffectiveFrom.Month, 1);
        if (await db.PayrollRuns.AnyAsync(r => r.TenantId == me.TenantId && r.Status == PayrollStatuses.Finalized
                                               && (r.Year > from.Year || (r.Year == from.Year && r.Month >= from.Month))
                                               && db.Payslips.Any(p => p.RunId == r.Id && p.EmployeeId == emp.Id)))
            return Bad("Payroll is already finalized for that month or later. Start the new salary from the next open month.");
        var note = req.Note?.Trim();
        if (note?.Length > 300) return Bad("The note can be at most 300 characters.");

        var s = await db.SalaryStructures.FirstOrDefaultAsync(x => x.EmployeeId == emp.Id && x.EffectiveFrom == from);
        var before = s is null ? null : ToDto(s);
        if (s is null)
        {
            s = new SalaryStructure { TenantId = me.TenantId, EmployeeId = emp.Id, EffectiveFrom = from, CreatedBy = me.Id };
            db.SalaryStructures.Add(s);
        }
        s.Basic = PayrollRules.Rupees(req.Basic);
        s.Hra = PayrollRules.Rupees(req.Hra);
        s.SpecialAllowance = PayrollRules.Rupees(req.SpecialAllowance);
        s.OtherAllowance = PayrollRules.Rupees(req.OtherAllowance);
        s.PfApplicable = req.PfApplicable;
        s.EsiApplicable = req.EsiApplicable;
        s.PtApplicable = req.PtApplicable;
        s.MonthlyTds = PayrollRules.Rupees(req.MonthlyTds);
        s.Note = string.IsNullOrEmpty(note) ? null : note;

        audit.Record(before is null ? "payroll.salary_add" : "payroll.salary_update", null, "employee", emp.Id.ToString(),
            new { from, before = before?.MonthlyGross, after = s.MonthlyGross }, me.TenantId); // amounts kept out of the audit detail beyond the gross
        await db.SaveChangesAsync();
        return Results.Ok(ToDto(s));
    }

    private static async Task<IResult> DeleteSalary(Guid id, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var s = await db.SalaryStructures.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == me.TenantId);
        if (s is null) return NotFound("That salary does not exist.");
        var usedByFinalized = await db.PayrollRuns.AnyAsync(r => r.TenantId == me.TenantId && r.Status == PayrollStatuses.Finalized
            && (r.Year > s.EffectiveFrom.Year || (r.Year == s.EffectiveFrom.Year && r.Month >= s.EffectiveFrom.Month))
            && db.Payslips.Any(p => p.RunId == r.Id && p.EmployeeId == s.EmployeeId));
        if (usedByFinalized) return Bad("This salary was used in a finalized payroll and stays as history.");
        db.SalaryStructures.Remove(s);
        audit.Record("payroll.salary_delete", null, "employee", s.EmployeeId.ToString(), new { from = s.EffectiveFrom }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    // ---------- Runs ----------

    private static async Task<IResult> Runs(AppDbContext db, CurrentUser me)
    {
        var runs = await db.PayrollRuns.Where(r => r.TenantId == me.TenantId).OrderByDescending(r => r.Year).ThenByDescending(r => r.Month).ToListAsync();
        var dtos = new List<PayrollRunDto>();
        foreach (var r in runs) dtos.Add(await RunDtoAsync(db, r));
        return Results.Ok(dtos);
    }

    private static async Task<IResult> CreateRun(CreateRunRequest req, AppDbContext db, CurrentUser me, AuditService audit)
    {
        if (req.Year is < 2000 or > 2100 || req.Month is < 1 or > 12) return Bad("Choose a month between 2000 and 2100.");
        if (await db.PayrollRuns.AnyAsync(r => r.TenantId == me.TenantId && r.Year == req.Year && r.Month == req.Month))
            return Bad("Payroll for that month already exists. Open it instead.");
        if (!await AttendanceEndpoints.IsLockedAsync(db, me.TenantId, new DateOnly(req.Year, req.Month, 1)))
            return Bad("Lock that month's attendance first (Attendance → Register → Lock month), so paid days cannot change under the payroll.");

        var run = new PayrollRun { TenantId = me.TenantId, Year = req.Year, Month = req.Month, CreatedBy = me.Id };
        db.PayrollRuns.Add(run);
        await CalculateAsync(db, me, run);
        audit.Record("payroll.run_create", null, "payroll_run", run.Id.ToString(), new { run.Year, run.Month }, me.TenantId);
        await db.SaveChangesAsync();
        return await RunDetail(run.Id, db, me);
    }

    private static async Task<IResult> RunDetail(Guid id, AppDbContext db, CurrentUser me)
    {
        var run = await db.PayrollRuns.FirstOrDefaultAsync(r => r.Id == id && r.TenantId == me.TenantId);
        if (run is null) return NotFound("That payroll does not exist.");
        var slips = await db.Payslips.Where(p => p.RunId == run.Id).OrderBy(p => p.EmployeeName).ToListAsync();
        var missing = run.Status == PayrollStatuses.Draft ? await MissingSalaryAsync(db, me.TenantId, run) : [];
        return Results.Ok(new PayrollRunDetail(await RunDtoAsync(db, run), slips, missing));
    }

    private static async Task<IResult> Recalculate(Guid id, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var run = await db.PayrollRuns.FirstOrDefaultAsync(r => r.Id == id && r.TenantId == me.TenantId);
        if (run is null) return NotFound("That payroll does not exist.");
        if (run.Status != PayrollStatuses.Draft) return Bad("A finalized payroll cannot be recalculated.");
        await CalculateAsync(db, me, run);
        audit.Record("payroll.run_recalculate", null, "payroll_run", run.Id.ToString(), new { run.Year, run.Month }, me.TenantId);
        await db.SaveChangesAsync();
        return await RunDetail(run.Id, db, me);
    }

    private static async Task<IResult> Adjust(Guid id, Guid payslipId, AdjustPayslipRequest req, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var run = await db.PayrollRuns.FirstOrDefaultAsync(r => r.Id == id && r.TenantId == me.TenantId);
        if (run is null) return NotFound("That payroll does not exist.");
        if (run.Status != PayrollStatuses.Draft) return Bad("A finalized payroll cannot be changed.");
        var slip = await db.Payslips.FirstOrDefaultAsync(p => p.Id == payslipId && p.RunId == run.Id);
        if (slip is null) return NotFound("That payslip does not exist.");
        if (req.ExtraEarnings is < 0 or > 10_000_000 || req.OtherDeductions is < 0 or > 10_000_000 || req.Tds is < 0 or > 10_000_000)
            return Bad("Amounts must be between 0 and 1,00,00,000.");
        var note = req.Note?.Trim();
        if (note?.Length > 300) return Bad("The note can be at most 300 characters.");

        var before = new { slip.ExtraEarnings, slip.OtherDeductions, slip.Tds, slip.NetPay };
        slip.ExtraEarnings = PayrollRules.Rupees(req.ExtraEarnings);
        slip.OtherDeductions = PayrollRules.Rupees(req.OtherDeductions);
        slip.TdsOverridden = req.Tds is not null;
        if (req.Tds is { } t) slip.Tds = PayrollRules.Rupees(t);
        slip.Note = string.IsNullOrEmpty(note) ? null : note;

        var salary = await SalaryForAsync(db, slip.EmployeeId, run);
        var ps = await SettingsAsync(db, me.TenantId);
        if (salary is not null) Apply(slip, salary, ps);
        if (slip.NetPay == 0 && slip.Gross > 0 && slip.TotalDeductions > slip.Gross)
            return Bad("Deductions are more than the gross pay. Reduce them.");

        audit.Record("payroll.payslip_adjust", null, "employee", slip.EmployeeId.ToString(),
            new { run = $"{run.Year}-{run.Month:D2}", before, after = new { slip.ExtraEarnings, slip.OtherDeductions, slip.Tds, slip.NetPay } }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.Ok(slip);
    }

    private static async Task<IResult> FinalizeRun(Guid id, AppDbContext db, CurrentUser me, AuditService audit, NotificationService notify)
    {
        var run = await db.PayrollRuns.FirstOrDefaultAsync(r => r.Id == id && r.TenantId == me.TenantId);
        if (run is null) return NotFound("That payroll does not exist.");
        if (run.Status != PayrollStatuses.Draft) return Bad("This payroll is already finalized.");
        var slips = await db.Payslips.Where(p => p.RunId == run.Id).ToListAsync();
        if (slips.Count == 0) return Bad("There are no payslips to finalize. Add salaries and recalculate first.");

        run.Status = PayrollStatuses.Finalized;
        run.FinalizedAtUtc = DateTime.UtcNow;
        run.FinalizedBy = me.Id;
        var monthName = new DateTime(run.Year, run.Month, 1).ToString("MMMM yyyy", CultureInfo.InvariantCulture);
        var users = await db.Employees.Where(e => slips.Select(s => s.EmployeeId).Contains(e.Id) && e.UserId != null)
            .Select(e => e.UserId!.Value).ToListAsync();
        foreach (var u in users) notify.Notify(me.TenantId, u, "payroll", $"Payslip for {monthName} is ready", "Open Payslips to view or download it.", "/payslips");

        audit.Record("payroll.run_finalize", null, "payroll_run", run.Id.ToString(),
            new { run.Year, run.Month, payslips = slips.Count, totalNet = slips.Sum(s => s.NetPay) }, me.TenantId);
        await db.SaveChangesAsync();
        return await RunDetail(run.Id, db, me);
    }

    private static async Task<IResult> DeleteRun(Guid id, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var run = await db.PayrollRuns.FirstOrDefaultAsync(r => r.Id == id && r.TenantId == me.TenantId);
        if (run is null) return NotFound("That payroll does not exist.");
        if (run.Status != PayrollStatuses.Draft) return Bad("A finalized payroll cannot be deleted.");
        db.PayrollRuns.Remove(run); // its payslips go with it
        audit.Record("payroll.run_delete", null, "payroll_run", run.Id.ToString(), new { run.Year, run.Month }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    /// <summary>Salary register for the month as an Excel sheet.</summary>
    private static async Task<IResult> Export(Guid id, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var run = await db.PayrollRuns.FirstOrDefaultAsync(r => r.Id == id && r.TenantId == me.TenantId);
        if (run is null) return NotFound("That payroll does not exist.");
        var slips = await db.Payslips.Where(p => p.RunId == run.Id).OrderBy(p => p.EmployeeName).ToListAsync();

        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Salary register");
        ws.Cell(1, 1).Value = $"Salary register — {new DateTime(run.Year, run.Month, 1):MMMM yyyy} ({run.Status.ToLowerInvariant()})";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;

        (string Header, Func<Payslip, object?> Value, bool Money)[] cols =
        [
            ("Code", p => p.EmployeeCode, false), ("Name", p => p.EmployeeName, false), ("Department", p => p.Department, false),
            ("Paid days", p => p.PayableDays, false), ("LOP days", p => p.LopDays, false),
            ("Basic", p => p.Basic, true), ("HRA", p => p.Hra, true), ("Special", p => p.SpecialAllowance, true),
            ("Other allowance", p => p.OtherAllowance, true), ("Additional", p => p.ExtraEarnings, true), ("Gross", p => p.Gross, true),
            ("PF", p => p.PfEmployee, true), ("ESI", p => p.EsiEmployee, true), ("Prof. tax", p => p.ProfessionalTax, true),
            ("TDS", p => p.Tds, true), ("Other deductions", p => p.OtherDeductions, true), ("Total deductions", p => p.TotalDeductions, true),
            ("Net pay", p => p.NetPay, true), ("PF (employer)", p => p.PfEmployer, true), ("ESI (employer)", p => p.EsiEmployer, true),
            ("Bank", p => p.BankName, false), ("Account", p => p.BankAccountNumber, false), ("PAN", p => p.Pan, false), ("UAN", p => p.Uan, false),
        ];
        const int head = 3;
        for (var c = 0; c < cols.Length; c++)
        {
            ws.Cell(head, c + 1).Value = cols[c].Header;
            ws.Column(c + 1).Width = cols[c].Money ? 12 : c == 1 ? 24 : 14;
        }
        var header = ws.Range(head, 1, head, cols.Length);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF2FF");

        for (var r = 0; r < slips.Count; r++)
            for (var c = 0; c < cols.Length; c++)
            {
                var cell = ws.Cell(head + 1 + r, c + 1);
                cell.Value = XLCellValue.FromObject(cols[c].Value(slips[r]));
                if (cols[c].Money) cell.Style.NumberFormat.Format = "#,##0";
                if (cols[c].Header is "Account" or "UAN") cell.Style.NumberFormat.Format = "@";
            }
        var totalRow = head + 1 + slips.Count;
        ws.Cell(totalRow, 2).Value = "Total";
        for (var c = 0; c < cols.Length; c++)
            if (cols[c].Money && slips.Count > 0)
            {
                var col = ws.Column(c + 1).ColumnLetter();
                ws.Cell(totalRow, c + 1).FormulaA1 = $"SUM({col}{head + 1}:{col}{totalRow - 1})";
                ws.Cell(totalRow, c + 1).Style.NumberFormat.Format = "#,##0";
            }
        ws.Row(totalRow).Style.Font.Bold = true;
        ws.SheetView.FreezeRows(head);
        ws.SheetView.FreezeColumns(2);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        audit.Record("payroll.export", null, "payroll_run", run.Id.ToString(), new { run.Year, run.Month }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"salary-register-{run.Year}-{run.Month:D2}.xlsx");
    }

    // ---------- Payslips ----------

    private static async Task<IResult> MyPayslips(AppDbContext db, CurrentUser me)
    {
        var emp = await AttendanceEndpoints.MyEmployeeAsync(db, me);
        if (emp is null) return Results.Problem(statusCode: 404, title: "No employee record",
            detail: "Your sign-in is not linked to an employee record yet. Ask HR to link it under Employees.");
        var list = await (from p in db.Payslips
                          join r in db.PayrollRuns on p.RunId equals r.Id
                          where p.EmployeeId == emp.Id && r.Status == PayrollStatuses.Finalized
                          orderby r.Year descending, r.Month descending
                          select new MyPayslipDto(p.Id, r.Year, r.Month, p.Gross, p.TotalDeductions, p.NetPay, p.PayableDays, r.FinalizedAtUtc))
            .ToListAsync();
        return Results.Ok(list);
    }

    /// <summary>The payslip PDF: the employee's own finalized payslip, or any payslip for payroll.read holders.</summary>
    private static async Task<IResult> PayslipPdfFile(Guid id, bool? download, AppDbContext db, CurrentUser me, HttpContext http, AuditService audit)
    {
        var slip = await db.Payslips.FirstOrDefaultAsync(p => p.Id == id && p.TenantId == me.TenantId);
        if (slip is null) return NotFound("That payslip does not exist.");
        var run = await db.PayrollRuns.FirstAsync(r => r.Id == slip.RunId);
        var own = await db.Employees.AnyAsync(e => e.Id == slip.EmployeeId && e.UserId == me.Id);
        if (!me.Has(Permissions.PayrollRead) && !(own && run.Status == PayrollStatuses.Finalized))
            return NotFound("That payslip does not exist.");

        var company = await db.CompanyProfiles.FirstOrDefaultAsync(c => c.TenantId == me.TenantId);
        var legal = company?.LegalName ?? await db.Tenants.Where(t => t.Id == me.TenantId).Select(t => t.Name).FirstAsync();
        var address = company is null ? null : string.Join(", ", new[] { company.AddressLine1, company.AddressLine2, company.City,
            company.State is null ? null : company.State + (company.Pincode is null ? "" : " " + company.Pincode) }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var pdf = PayslipPdf.Render(slip, run.Year, run.Month, new PayslipPdf.Company(legal, address, company?.LogoDataUrl));

        if (!own) audit.Record("payroll.payslip_view", null, "employee", slip.EmployeeId.ToString(), new { run = $"{run.Year}-{run.Month:D2}" }, me.TenantId);
        await db.SaveChangesAsync();
        http.Response.Headers.CacheControl = "private, no-store";
        var name = $"payslip-{slip.EmployeeCode}-{run.Year}-{run.Month:D2}.pdf";
        return download == true ? Results.File(pdf, "application/pdf", name) : Results.File(pdf, "application/pdf");
    }

    // ---------- Calculation ----------

    /// <summary>
    /// Builds the run's payslips from the locked attendance and current salaries. HR's adjustments on existing payslips
    /// (additional earnings, other deductions, a typed TDS, the note) are kept.
    /// </summary>
    private static async Task CalculateAsync(AppDbContext db, CurrentUser me, PayrollRun run)
    {
        var first = new DateOnly(run.Year, run.Month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var people = await db.Employees.Include(e => e.Department).Include(e => e.Designation)
            .Where(e => e.TenantId == me.TenantId && e.DateOfJoining <= last && (e.ExitDate == null || e.ExitDate >= first))
            .ToListAsync();
        var ids = people.Select(p => p.Id).ToList();
        var salaries = (await db.SalaryStructures.Where(s => ids.Contains(s.EmployeeId) && s.EffectiveFrom <= first).ToListAsync())
            .GroupBy(s => s.EmployeeId).ToDictionary(g => g.Key, g => g.OrderBy(s => s.EffectiveFrom).Last());
        var paid = people.Where(p => salaries.ContainsKey(p.Id)).ToList();

        var settings = await AttendanceEndpoints.SettingsAsync(db, me.TenantId);
        var tz = AttendanceRules.Zone(settings);
        var today = AttendanceRules.LocalDate(DateTime.UtcNow, tz);
        var days = await AttendanceEndpoints.DaysForAsync(db, me.TenantId, paid, first, today, settings, tz);
        var ps = await SettingsAsync(db, me.TenantId);

        var existing = await db.Payslips.Where(p => p.RunId == run.Id).ToDictionaryAsync(p => p.EmployeeId);
        foreach (var gone in existing.Values.Where(x => !salaries.ContainsKey(x.EmployeeId) || !ids.Contains(x.EmployeeId)))
            db.Payslips.Remove(gone);

        foreach (var e in paid)
        {
            var slip = existing.GetValueOrDefault(e.Id);
            if (slip is null)
            {
                slip = new Payslip { TenantId = me.TenantId, RunId = run.Id, EmployeeId = e.Id, EmployeeCode = "", EmployeeName = "" };
                db.Payslips.Add(slip);
            }
            var summary = AttendanceRules.Summarize(days[e.Id]);
            slip.EmployeeCode = e.EmployeeCode;
            slip.EmployeeName = e.FullName;
            slip.Designation = e.Designation?.Name;
            slip.Department = e.Department?.Name;
            slip.DateOfJoining = e.DateOfJoining;
            slip.Pan = e.Pan;
            slip.Uan = e.Uan;
            slip.EsiNumber = e.EsiNumber;
            slip.BankName = e.BankName;
            slip.BankAccountNumber = e.BankAccountNumber;
            slip.DaysInMonth = last.Day;
            slip.PayableDays = Math.Min(summary.PayableDays, last.Day);
            slip.LopDays = last.Day - slip.PayableDays;
            Apply(slip, salaries[e.Id], ps);
        }
        run.CalculatedAtUtc = DateTime.UtcNow;
    }

    /// <summary>Works out the amounts of one payslip from its salary, days and HR adjustments.</summary>
    private static void Apply(Payslip slip, SalaryStructure s, PayrollSettings ps)
    {
        var r = PayrollRules.Calculate(s, ps, slip.DaysInMonth, slip.PayableDays, slip.ExtraEarnings, slip.OtherDeductions,
            slip.TdsOverridden ? slip.Tds : null);
        slip.FullBasic = s.Basic;
        slip.FullHra = s.Hra;
        slip.FullSpecial = s.SpecialAllowance;
        slip.FullOther = s.OtherAllowance;
        slip.Basic = r.Basic;
        slip.Hra = r.Hra;
        slip.SpecialAllowance = r.SpecialAllowance;
        slip.OtherAllowance = r.OtherAllowance;
        slip.ExtraEarnings = r.ExtraEarnings;
        slip.Gross = r.Gross;
        slip.PfEmployee = r.PfEmployee;
        slip.EsiEmployee = r.EsiEmployee;
        slip.ProfessionalTax = r.ProfessionalTax;
        slip.Tds = r.Tds;
        slip.OtherDeductions = r.OtherDeductions;
        slip.TotalDeductions = r.TotalDeductions;
        slip.NetPay = r.NetPay;
        slip.PfEmployer = r.PfEmployer;
        slip.EsiEmployer = r.EsiEmployer;
    }

    private static async Task<List<MissingSalary>> MissingSalaryAsync(AppDbContext db, Guid tenantId, PayrollRun run)
    {
        var first = new DateOnly(run.Year, run.Month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        return await db.Employees
            .Where(e => e.TenantId == tenantId && e.DateOfJoining <= last && (e.ExitDate == null || e.ExitDate >= first)
                        && !db.SalaryStructures.Any(s => s.EmployeeId == e.Id && s.EffectiveFrom <= first))
            .OrderBy(e => e.FirstName)
            .Select(e => new MissingSalary(e.Id, e.EmployeeCode, e.FirstName + (e.LastName == null ? "" : " " + e.LastName))).ToListAsync();
    }

    private static Task<SalaryStructure?> SalaryForAsync(AppDbContext db, Guid employeeId, PayrollRun run)
    {
        var first = new DateOnly(run.Year, run.Month, 1);
        return db.SalaryStructures.Where(s => s.EmployeeId == employeeId && s.EffectiveFrom <= first)
            .OrderByDescending(s => s.EffectiveFrom).FirstOrDefaultAsync();
    }

    private static async Task<PayrollRunDto> RunDtoAsync(AppDbContext db, PayrollRun r)
    {
        var totals = await db.Payslips.Where(p => p.RunId == r.Id)
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Gross = g.Sum(p => p.Gross), Ded = g.Sum(p => p.TotalDeductions), Net = g.Sum(p => p.NetPay),
                Er = g.Sum(p => p.PfEmployer + p.EsiEmployer) })
            .FirstOrDefaultAsync();
        var by = r.FinalizedBy is null ? null : await db.Users.Where(u => u.Id == r.FinalizedBy).Select(u => u.FullName).FirstOrDefaultAsync();
        return new PayrollRunDto(r.Id, r.Year, r.Month, r.Status, r.CreatedAtUtc, r.CalculatedAtUtc, r.FinalizedAtUtc, by,
            totals?.Count ?? 0, totals?.Gross ?? 0, totals?.Ded ?? 0, totals?.Net ?? 0, totals?.Er ?? 0);
    }

    internal static async Task<PayrollSettings> SettingsAsync(AppDbContext db, Guid tenantId) =>
        await db.PayrollSettings.AsNoTracking().FirstOrDefaultAsync(x => x.TenantId == tenantId) ?? new PayrollSettings { TenantId = tenantId };

    private static DateOnly MonthStart(DateTime d) => new(d.Year, d.Month, 1);

    private static PayrollSettingsDto ToDto(PayrollSettings s) => new(s.PfEmployeeRate, s.PfEmployerRate, s.PfWageCeiling, s.PfOnFullBasic,
        s.EsiEmployeeRate, s.EsiEmployerRate, s.EsiWageLimit, s.ProfessionalTaxSlabs);

    private static SalaryDto ToDto(SalaryStructure s) => new(s.Id, s.EmployeeId, s.EffectiveFrom, s.Basic, s.Hra, s.SpecialAllowance,
        s.OtherAllowance, s.MonthlyGross, s.PfApplicable, s.EsiApplicable, s.PtApplicable, s.MonthlyTds, s.Note, s.CreatedAtUtc);

    private static IResult Bad(string detail) => Results.Problem(statusCode: 400, title: "Check the details", detail: detail);
    private static IResult NotFound(string detail) => Results.Problem(statusCode: 404, title: "Not found", detail: detail);
}
