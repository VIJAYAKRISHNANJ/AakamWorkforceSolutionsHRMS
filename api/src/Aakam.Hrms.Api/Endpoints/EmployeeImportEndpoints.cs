using System.Globalization;
using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using Aakam.Hrms.Api.Services;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Endpoints;

public record ImportRowResult(int Row, string? EmployeeCode, string? Name, IReadOnlyList<string> Errors);
public record ImportResult(bool Imported, int Total, int Valid, IReadOnlyList<ImportRowResult> Rows);

/// <summary>
/// Loads many employees from an Excel sheet (MVP Step 3). The file is checked first; nothing is saved unless every row is valid.
/// New employees only: a row whose code already exists is reported, not overwritten.
/// </summary>
public static class EmployeeImportEndpoints
{
    public const int MaxRows = 500;
    public const long MaxBytes = 2 * 1024 * 1024;
    private const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>Template columns: header text, and the key used to read it back. * marks required columns.</summary>
    private static readonly (string Header, string Key, string Hint)[] Columns =
    [
        ("Employee code", "employeecode", "Leave blank to get EMP0001, EMP0002 …"),
        ("First name *", "firstname", ""),
        ("Last name", "lastname", ""),
        ("Work email", "workemail", "Becomes their sign-in later"),
        ("Phone", "phone", "10 digits"),
        ("Department", "department", "Name or code from Organization → Departments"),
        ("Designation", "designation", "Name from Organization → Designations"),
        ("Manager code", "managercode", "Employee code of their manager"),
        ("Date of joining *", "dateofjoining", "DD-MM-YYYY"),
        ("Employment type", "employmenttype", string.Join(", ", EmploymentTypes.All)),
        ("Work location", "worklocation", ""),
        ("Gender", "gender", string.Join(", ", EmployeeRules.Genders)),
        ("Date of birth", "dateofbirth", "DD-MM-YYYY"),
        ("Marital status", "maritalstatus", string.Join(", ", EmployeeRules.MaritalStatuses)),
        ("Blood group", "bloodgroup", string.Join(", ", EmployeeRules.BloodGroups)),
        ("Personal email", "personalemail", ""),
        ("Alternate phone", "alternatephone", ""),
        ("Current address", "currentaddress", ""),
        ("Permanent address", "permanentaddress", ""),
        ("Bank name", "bankname", ""),
        ("Bank account number", "bankaccountnumber", "9 to 18 digits"),
        ("IFSC", "ifsc", "Like SBIN0001234"),
        ("PAN", "pan", "Like ABCDE1234F"),
        ("UAN", "uan", "12 digits"),
        ("ESI number", "esinumber", "10 or 17 digits"),
        ("Emergency contact name", "emergencycontactname", ""),
        ("Emergency contact relation", "emergencycontactrelation", ""),
        ("Emergency contact phone", "emergencycontactphone", ""),
    ];

    public static RouteGroupBuilder MapEmployeeImportEndpoints(this RouteGroupBuilder group)
    {
        var g = group.MapGroup("/employees/import").WithTags("Employee import");
        g.MapGet("/template", Template).RequireAuthorization(Permissions.EmployeesManage);
        g.MapPost("/", Import).RequireAuthorization(Permissions.EmployeesManage).DisableAntiforgery();
        return group;
    }

    private static async Task<IResult> Template(AppDbContext db, CurrentUser me)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Employees");
        for (var i = 0; i < Columns.Length; i++)
        {
            var col = ws.Column(i + 1);
            col.Style.NumberFormat.Format = "@"; // text, so leading zeros and long numbers survive
            var head = ws.Cell(1, i + 1);
            head.Value = Columns[i].Header;
            head.Style.Font.Bold = true;
            head.Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF2FF");
            if (Columns[i].Hint.Length > 0) head.CreateComment().AddText(Columns[i].Hint);
            col.Width = Math.Max(14, Columns[i].Header.Length + 4);
        }
        ws.SheetView.FreezeRows(1);

        // A second sheet listing the values the import accepts
        var help = wb.AddWorksheet("Allowed values");
        var departments = await db.Departments.Where(d => d.TenantId == me.TenantId && d.IsActive).OrderBy(d => d.Name)
            .Select(d => d.Code + " — " + d.Name).ToListAsync();
        var designations = await db.Designations.Where(d => d.TenantId == me.TenantId && d.IsActive).OrderBy(d => d.Name)
            .Select(d => d.Name).ToListAsync();
        var lists = new (string Title, IEnumerable<string> Values)[]
        {
            ("Department (code — name)", departments), ("Designation", designations),
            ("Employment type", EmploymentTypes.All), ("Gender", EmployeeRules.Genders),
            ("Marital status", EmployeeRules.MaritalStatuses), ("Blood group", EmployeeRules.BloodGroups),
        };
        for (var i = 0; i < lists.Length; i++)
        {
            help.Cell(1, i + 1).Value = lists[i].Title;
            help.Cell(1, i + 1).Style.Font.Bold = true;
            var r = 2;
            foreach (var v in lists[i].Values) help.Cell(r++, i + 1).Value = v;
            help.Column(i + 1).Width = 28;
        }

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return Results.File(ms.ToArray(), XlsxType, "employee-import-template.xlsx");
    }

    /// <summary>One cell, read out of the workbook: its text, and its date when it holds one.</summary>
    private record CellValue(string? Text, DateOnly? Date);

    private static async Task<IResult> Import(IFormFile? file, bool? dryRun, AppDbContext db, CurrentUser me, AuditService audit)
    {
        if (file is null || file.Length == 0) return Bad("Choose the filled-in Excel file (.xlsx).");
        if (file.Length > MaxBytes) return Bad("The file must be 2 MB or smaller.");

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms);
        if (ms.Length < 4 || ms.GetBuffer()[0] != 0x50 || ms.GetBuffer()[1] != 0x4B) // .xlsx files are zip archives ("PK")
            return Bad("That is not an Excel .xlsx file. In Excel use File → Save As → Excel Workbook (.xlsx).");
        ms.Position = 0;

        var rows = new List<(int Row, Dictionary<string, CellValue> Cells)>();
        try
        {
            using var wb = new XLWorkbook(ms);
            var ws = wb.Worksheets.First();
            var known = Columns.Select(c => c.Key).ToHashSet();
            var headers = new Dictionary<string, int>();
            foreach (var cell in ws.Row(1).CellsUsed())
            {
                var key = HeaderKey(cell.GetString());
                if (known.Contains(key)) headers.TryAdd(key, cell.Address.ColumnNumber);
            }
            if (!headers.ContainsKey("firstname") || !headers.ContainsKey("dateofjoining"))
                return Bad("The first row must have the template's column names, including First name and Date of joining. Download the template and copy your data into it.");

            var last = ws.LastRowUsed()?.RowNumber() ?? 1;
            for (var r = 2; r <= last; r++)
            {
                var cells = headers.ToDictionary(h => h.Key, h => Read(ws.Cell(r, h.Value)));
                if (cells.Values.All(c => c.Text is null)) continue;
                rows.Add((r, cells));
                if (rows.Count > MaxRows) return Bad($"At most {MaxRows} employees can be imported at once.");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Bad("The Excel file could not be read. Save it again as .xlsx and retry.");
        }
        if (rows.Count == 0) return Bad("The sheet has no employees under the header row.");
        return await ProcessAsync(rows, dryRun ?? true, db, me, audit);
    }

    private static async Task<IResult> ProcessAsync(List<(int Row, Dictionary<string, CellValue> Cells)> rows, bool dryRun,
        AppDbContext db, CurrentUser me, AuditService audit)
    {
        var departments = await db.Departments.Where(d => d.TenantId == me.TenantId && d.IsActive).ToListAsync();
        var designations = await db.Designations.Where(d => d.TenantId == me.TenantId && d.IsActive).ToListAsync();
        var existing = await db.Employees.Where(e => e.TenantId == me.TenantId)
            .Select(e => new { e.Id, e.EmployeeCode, e.WorkEmail }).ToListAsync();
        var existingCodes = existing.ToDictionary(e => e.EmployeeCode, e => e.Id);
        var existingEmails = existing.Where(e => e.WorkEmail != null).Select(e => e.WorkEmail!).ToHashSet();
        var today = EmployeeEndpoints.Today();

        var errorsByRow = new List<List<string>>();
        var pending = new List<(Employee Employee, string? ManagerCode)>();
        var fileCodes = new HashSet<string>();
        var fileEmails = new HashSet<string>();

        foreach (var (_, cells) in rows)
        {
            var errors = new List<string>();
            string? S(string key) => cells.TryGetValue(key, out var c) ? c.Text : null;
            DateOnly? D(string key, string label)
            {
                if (!cells.TryGetValue(key, out var c) || c.Text is null) return null;
                if (c.Date is null) errors.Add($"{label} \"{c.Text}\" is not a date (use DD-MM-YYYY).");
                return c.Date;
            }

            Guid? departmentId = null;
            if (S("department") is { } depName)
            {
                var dep = departments.FirstOrDefault(d => d.Name.Equals(depName, StringComparison.OrdinalIgnoreCase)
                                                          || d.Code.Equals(depName, StringComparison.OrdinalIgnoreCase));
                if (dep is null) errors.Add($"Department \"{depName}\" is not in Organization → Departments.");
                departmentId = dep?.Id;
            }
            Guid? designationId = null;
            if (S("designation") is { } desName)
            {
                var des = designations.FirstOrDefault(d => d.Name.Equals(desName, StringComparison.OrdinalIgnoreCase));
                if (des is null) errors.Add($"Designation \"{desName}\" is not in Organization → Designations.");
                designationId = des?.Id;
            }

            var dob = D("dateofbirth", "Date of birth");
            var doj = D("dateofjoining", "Date of joining");
            var input = new EmployeeInput(
                S("employeecode"), S("firstname"), S("lastname"), S("gender"), dob, S("maritalstatus"), S("bloodgroup"),
                S("workemail"), S("personalemail"), S("phone"), S("alternatephone"), S("currentaddress"), S("permanentaddress"),
                departmentId, designationId, null, doj, S("employmenttype"), null, null, S("worklocation"),
                S("bankname"), S("bankaccountnumber"), S("ifsc"), S("pan"), S("uan"), S("esinumber"),
                S("emergencycontactname"), S("emergencycontactrelation"), S("emergencycontactphone"));

            var e = new Employee { TenantId = me.TenantId, EmployeeCode = "", FirstName = "", CreatedBy = me.Id };
            var fieldErrors = EmployeeRules.Apply(e, input, today);
            // A date that could not be read is already reported; skip "is required" for it
            if (doj is null && S("dateofjoining") is not null) fieldErrors.Remove("Date of joining is required.");
            errors.AddRange(fieldErrors);

            var code = EmployeeRules.NormalizeCode(input.EmployeeCode, errors);
            if (code is not null)
            {
                if (existingCodes.ContainsKey(code)) errors.Add($"Code {code} already belongs to an employee in the system.");
                else if (!fileCodes.Add(code)) errors.Add($"Code {code} appears more than once in the file.");
                e.EmployeeCode = code;
            }
            if (e.WorkEmail is not null)
            {
                if (existingEmails.Contains(e.WorkEmail)) errors.Add($"Work email {e.WorkEmail} already belongs to an employee.");
                else if (!fileEmails.Add(e.WorkEmail)) errors.Add($"Work email {e.WorkEmail} appears more than once in the file.");
            }

            errorsByRow.Add(errors);
            pending.Add((e, S("managercode")?.ToUpperInvariant()));
        }

        // Managers may be existing employees or other rows of this file
        for (var i = 0; i < pending.Count; i++)
        {
            var mgr = pending[i].ManagerCode;
            if (mgr is null) continue;
            if (mgr == pending[i].Employee.EmployeeCode) errorsByRow[i].Add("An employee cannot be their own manager.");
            else if (!existingCodes.ContainsKey(mgr) && !fileCodes.Contains(mgr))
                errorsByRow[i].Add($"Manager code {mgr} is not an employee in the system or in this file.");
        }

        var valid = errorsByRow.Count(x => x.Count == 0);
        var allValid = valid == rows.Count;
        if (!dryRun && allValid)
        {
            // Give blank codes the next EMP numbers, then save every row together
            var nextCode = await EmployeeRules.CodeAllocatorAsync(db, me.TenantId, fileCodes);
            foreach (var (e, _) in pending)
                if (string.IsNullOrEmpty(e.EmployeeCode)) e.EmployeeCode = nextCode();
            var byCode = pending.ToDictionary(p => p.Employee.EmployeeCode, p => p.Employee.Id);
            foreach (var (e, mgr) in pending)
                if (mgr is not null) e.ManagerId = byCode.TryGetValue(mgr, out var id) ? id : existingCodes[mgr];

            db.Employees.AddRange(pending.Select(p => p.Employee));
            audit.Record("employee.import", null, "employee", null,
                new { count = pending.Count, codes = pending.Select(p => p.Employee.EmployeeCode).ToList() }, me.TenantId);
            await db.SaveChangesAsync();
        }

        var results = rows.Select((r, i) => new ImportRowResult(r.Row,
            string.IsNullOrEmpty(pending[i].Employee.EmployeeCode) ? null : pending[i].Employee.EmployeeCode,
            pending[i].Employee.FirstName.Length > 0 ? pending[i].Employee.FullName : null, errorsByRow[i])).ToList();
        return Results.Ok(new ImportResult(!dryRun && allValid, rows.Count, valid, results));
    }

    private static CellValue Read(IXLCell c) => new(Text(c), Date(c));

    /// <summary>"First name *" → "firstname"</summary>
    private static string HeaderKey(string header) =>
        new string(header.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    /// <summary>A cell as text; long numbers keep every digit (no 1.23E+11).</summary>
    private static string? Text(IXLCell c)
    {
        if (c.IsEmpty()) return null;
        var v = c.Value;
        var s = v.Type switch
        {
            XLDataType.Number => ((decimal)v.GetNumber()).ToString("0.##########", CultureInfo.InvariantCulture),
            XLDataType.DateTime => v.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            XLDataType.Boolean => v.GetBoolean() ? "Yes" : "No",
            _ => c.GetString(),
        };
        return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }

    private static readonly string[] DateFormats =
        ["dd-MM-yyyy", "d-M-yyyy", "dd/MM/yyyy", "d/M/yyyy", "dd.MM.yyyy", "yyyy-MM-dd", "d-MMM-yyyy", "dd-MMM-yyyy", "d MMM yyyy", "dd MMM yyyy"];

    private static DateOnly? Date(IXLCell c)
    {
        var v = c.Value;
        if (v.Type == XLDataType.DateTime) return DateOnly.FromDateTime(v.GetDateTime());
        if (v.Type == XLDataType.Number)
        {
            var n = v.GetNumber();
            return n is > 1 and < 100000 ? DateOnly.FromDateTime(DateTime.FromOADate(n)) : null;
        }
        var s = c.GetString().Trim();
        return DateOnly.TryParseExact(s, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    private static IResult Bad(string detail) => Results.Problem(statusCode: 400, title: "Check the details", detail: detail);
}
