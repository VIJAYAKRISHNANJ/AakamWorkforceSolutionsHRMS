using System.Text.RegularExpressions;
using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using Aakam.Hrms.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Endpoints;

public record CompanyDto(
    string LegalName, string? DisplayName,
    string? AddressLine1, string? AddressLine2, string? City, string? State, string? Pincode, string Country,
    string? Phone, string? Email, string? Website,
    string? Pan, string? Tan, string? Gstin, string? PfRegistrationNo, string? EsiRegistrationNo,
    int FinancialYearStartMonth, string? LogoDataUrl, DateTime? UpdatedAtUtc);

public record UpdateCompanyRequest(
    string LegalName, string? DisplayName,
    string? AddressLine1, string? AddressLine2, string? City, string? State, string? Pincode, string? Country,
    string? Phone, string? Email, string? Website,
    string? Pan, string? Tan, string? Gstin, string? PfRegistrationNo, string? EsiRegistrationNo,
    int FinancialYearStartMonth);

public record SetLogoRequest(string? DataUrl);

public record DepartmentDto(Guid Id, string Code, string Name, string? Description, bool IsActive);
public record SaveDepartmentRequest(string Code, string Name, string? Description, bool IsActive = true);

public record DesignationDto(Guid Id, string Name, string? Description, bool IsActive);
public record SaveDesignationRequest(string Name, string? Description, bool IsActive = true);

public record HolidayDto(Guid Id, DateOnly Date, string Name, string Type);
public record SaveHolidayRequest(DateOnly Date, string Name, string? Type);

/// <summary>
/// Company setup (MVP Step 2): company details, departments, designations and the holiday calendar.
/// Lists are open to every signed-in person (forms and the holiday list need them); changes need company.manage.
/// </summary>
public static partial class OrganizationEndpoints
{
    public const int MaxLogoBytes = 300 * 1024;

    public static RouteGroupBuilder MapOrganizationEndpoints(this RouteGroupBuilder group)
    {
        var company = group.MapGroup("/company").WithTags("Company");
        company.MapGet("/", GetCompany).RequireAuthorization(Permissions.CompanyRead);
        company.MapPut("/", UpdateCompany).RequireAuthorization(Permissions.CompanyManage);
        company.MapPut("/logo", SetLogo).RequireAuthorization(Permissions.CompanyManage);

        var dept = group.MapGroup("/departments").WithTags("Departments");
        dept.MapGet("/", ListDepartments).RequireAuthorization();
        dept.MapPost("/", CreateDepartment).RequireAuthorization(Permissions.CompanyManage);
        dept.MapPut("/{id:guid}", UpdateDepartment).RequireAuthorization(Permissions.CompanyManage);

        var desig = group.MapGroup("/designations").WithTags("Designations");
        desig.MapGet("/", ListDesignations).RequireAuthorization();
        desig.MapPost("/", CreateDesignation).RequireAuthorization(Permissions.CompanyManage);
        desig.MapPut("/{id:guid}", UpdateDesignation).RequireAuthorization(Permissions.CompanyManage);

        var hol = group.MapGroup("/holidays").WithTags("Holidays");
        hol.MapGet("/", ListHolidays).RequireAuthorization();
        hol.MapPost("/", CreateHoliday).RequireAuthorization(Permissions.CompanyManage);
        hol.MapPut("/{id:guid}", UpdateHoliday).RequireAuthorization(Permissions.CompanyManage);
        hol.MapDelete("/{id:guid}", DeleteHoliday).RequireAuthorization(Permissions.CompanyManage);
        return group;
    }

    // ---------- Company details ----------

    private static async Task<IResult> GetCompany(AppDbContext db, CurrentUser me) =>
        Results.Ok(ToDto(await db.CompanyProfiles.FirstOrDefaultAsync(c => c.TenantId == me.TenantId)
                         ?? await NewProfileAsync(db, me)));

    private static async Task<IResult> UpdateCompany(UpdateCompanyRequest req, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var legalName = Clean(req.LegalName);
        if (legalName is null || legalName.Length < 2) return Bad("Enter the company's legal name.");
        if (legalName.Length > 200) return Bad("The legal name can be at most 200 characters.");

        var country = Clean(req.Country) ?? "India";
        var pincode = Clean(req.Pincode);
        var email = Clean(req.Email);
        var pan = Upper(req.Pan);
        var tan = Upper(req.Tan);
        var gstin = Upper(req.Gstin);

        if (country.Equals("India", StringComparison.OrdinalIgnoreCase) && pincode is not null && !PincodeRx().IsMatch(pincode))
            return Bad("A PIN code has 6 digits and does not start with 0.");
        if (email is not null && (!email.Contains('@') || email.Length > 256)) return Bad("Enter a valid company email address.");
        if (pan is not null && !PanRx().IsMatch(pan)) return Bad("A PAN looks like ABCDE1234F (5 letters, 4 digits, 1 letter).");
        if (tan is not null && !TanRx().IsMatch(tan)) return Bad("A TAN looks like ABCD12345E (4 letters, 5 digits, 1 letter).");
        if (gstin is not null && !GstinRx().IsMatch(gstin)) return Bad("A GSTIN has 15 characters, for example 29ABCDE1234F1Z5.");
        if (gstin is not null && pan is not null && gstin[2..12] != pan) return Bad("The GSTIN should contain the company's PAN (characters 3 to 12).");
        if (req.FinancialYearStartMonth is < 1 or > 12) return Bad("Choose the month the financial year starts in.");

        var fields = new (string Label, string? Value, int Max)[]
        {
            ("Display name", req.DisplayName, 100), ("Address line 1", req.AddressLine1, 200), ("Address line 2", req.AddressLine2, 200),
            ("City", req.City, 100), ("State", req.State, 100), ("Country", country, 100), ("Phone", req.Phone, 30),
            ("Website", req.Website, 200), ("PF registration number", req.PfRegistrationNo, 30), ("ESI registration number", req.EsiRegistrationNo, 30),
        };
        foreach (var (label, value, max) in fields)
            if (Clean(value)?.Length > max) return Bad($"{label} can be at most {max} characters.");

        var profile = await db.CompanyProfiles.FirstOrDefaultAsync(c => c.TenantId == me.TenantId);
        var isNew = profile is null;
        profile ??= await NewProfileAsync(db, me);
        var before = isNew ? null : ToDto(profile) with { LogoDataUrl = null };

        profile.LegalName = legalName;
        profile.DisplayName = Clean(req.DisplayName);
        profile.AddressLine1 = Clean(req.AddressLine1);
        profile.AddressLine2 = Clean(req.AddressLine2);
        profile.City = Clean(req.City);
        profile.State = Clean(req.State);
        profile.Pincode = pincode;
        profile.Country = country;
        profile.Phone = Clean(req.Phone);
        profile.Email = email;
        profile.Website = Clean(req.Website);
        profile.Pan = pan;
        profile.Tan = tan;
        profile.Gstin = gstin;
        profile.PfRegistrationNo = Upper(req.PfRegistrationNo);
        profile.EsiRegistrationNo = Upper(req.EsiRegistrationNo);
        profile.FinancialYearStartMonth = req.FinancialYearStartMonth;
        profile.UpdatedAtUtc = DateTime.UtcNow;
        profile.UpdatedBy = me.Id;
        if (isNew) db.CompanyProfiles.Add(profile);

        audit.Record("company.update", null, "company", profile.Id.ToString(),
            new { before, after = ToDto(profile) with { LogoDataUrl = null } }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.Ok(ToDto(profile));
    }

    private static async Task<IResult> SetLogo(SetLogoRequest req, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var dataUrl = Clean(req.DataUrl);
        if (dataUrl is not null)
        {
            var match = LogoRx().Match(dataUrl);
            if (!match.Success) return Bad("The logo must be a PNG, JPEG or WebP image.");
            byte[] bytes;
            try { bytes = Convert.FromBase64String(match.Groups["data"].Value); }
            catch (FormatException) { return Bad("The logo file could not be read."); }
            if (bytes.Length > MaxLogoBytes) return Bad("The logo must be 300 KB or smaller.");
        }

        var profile = await db.CompanyProfiles.FirstOrDefaultAsync(c => c.TenantId == me.TenantId);
        if (profile is null)
        {
            profile = await NewProfileAsync(db, me);
            db.CompanyProfiles.Add(profile);
        }
        profile.LogoDataUrl = dataUrl;
        profile.UpdatedAtUtc = DateTime.UtcNow;
        profile.UpdatedBy = me.Id;

        audit.Record(dataUrl is null ? "company.logo.remove" : "company.logo.set", null, "company", profile.Id.ToString(), null, me.TenantId);
        await db.SaveChangesAsync();
        return Results.Ok(ToDto(profile));
    }

    /// <summary>An unsaved profile that starts from the tenant's name.</summary>
    private static async Task<CompanyProfile> NewProfileAsync(AppDbContext db, CurrentUser me)
    {
        var tenantName = await db.Tenants.Where(t => t.Id == me.TenantId).Select(t => t.Name).FirstOrDefaultAsync();
        return new CompanyProfile { TenantId = me.TenantId, LegalName = tenantName ?? "My company" };
    }

    private static CompanyDto ToDto(CompanyProfile c) => new(
        c.LegalName, c.DisplayName, c.AddressLine1, c.AddressLine2, c.City, c.State, c.Pincode, c.Country,
        c.Phone, c.Email, c.Website, c.Pan, c.Tan, c.Gstin, c.PfRegistrationNo, c.EsiRegistrationNo,
        c.FinancialYearStartMonth, c.LogoDataUrl, c.UpdatedAtUtc);

    // ---------- Departments ----------

    private static async Task<IResult> ListDepartments(AppDbContext db, CurrentUser me, bool? includeInactive)
    {
        var q = db.Departments.Where(d => d.TenantId == me.TenantId);
        if (includeInactive != true) q = q.Where(d => d.IsActive);
        var items = await q.OrderBy(d => d.Name).ToListAsync();
        return Results.Ok(items.Select(ToDto).ToList());
    }

    private static Task<IResult> CreateDepartment(SaveDepartmentRequest req, AppDbContext db, CurrentUser me, AuditService audit) =>
        SaveDepartment(null, req, db, me, audit);

    private static Task<IResult> UpdateDepartment(Guid id, SaveDepartmentRequest req, AppDbContext db, CurrentUser me, AuditService audit) =>
        SaveDepartment(id, req, db, me, audit);

    private static async Task<IResult> SaveDepartment(Guid? id, SaveDepartmentRequest req, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var code = Upper(req.Code);
        var name = Clean(req.Name);
        var description = Clean(req.Description);
        if (code is null || !CodeRx().IsMatch(code)) return Bad("Enter a short code of letters, digits or hyphens (up to 20), for example HR.");
        if (name is null || name.Length < 2 || name.Length > 100) return Bad("Enter a department name (2 to 100 characters).");
        if (description?.Length > 500) return Bad("The description can be at most 500 characters.");

        Department? dept = null;
        if (id is not null)
        {
            dept = await db.Departments.FirstOrDefaultAsync(d => d.Id == id && d.TenantId == me.TenantId);
            if (dept is null) return NotFound("That department does not exist.");
        }

        var others = db.Departments.Where(d => d.TenantId == me.TenantId && d.Id != id);
        if (await others.AnyAsync(d => d.Code == code)) return Bad($"Another department already uses the code {code}.");
        if (await others.AnyAsync(d => d.Name.ToLower() == name.ToLower())) return Bad($"A department named {name} already exists.");

        var before = dept is null ? null : ToDto(dept);
        if (dept is null)
        {
            dept = new Department { TenantId = me.TenantId, Code = code, Name = name, CreatedBy = me.Id };
            db.Departments.Add(dept);
        }
        else
        {
            dept.UpdatedAtUtc = DateTime.UtcNow;
            dept.UpdatedBy = me.Id;
        }
        dept.Code = code;
        dept.Name = name;
        dept.Description = description;
        dept.IsActive = id is null || req.IsActive;

        audit.Record(before is null ? "department.create" : "department.update", null, "department", dept.Id.ToString(),
            new { before, after = ToDto(dept) }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.Ok(ToDto(dept));
    }

    private static DepartmentDto ToDto(Department d) => new(d.Id, d.Code, d.Name, d.Description, d.IsActive);

    // ---------- Designations ----------

    private static async Task<IResult> ListDesignations(AppDbContext db, CurrentUser me, bool? includeInactive)
    {
        var q = db.Designations.Where(d => d.TenantId == me.TenantId);
        if (includeInactive != true) q = q.Where(d => d.IsActive);
        var items = await q.OrderBy(d => d.Name).ToListAsync();
        return Results.Ok(items.Select(ToDto).ToList());
    }

    private static Task<IResult> CreateDesignation(SaveDesignationRequest req, AppDbContext db, CurrentUser me, AuditService audit) =>
        SaveDesignation(null, req, db, me, audit);

    private static Task<IResult> UpdateDesignation(Guid id, SaveDesignationRequest req, AppDbContext db, CurrentUser me, AuditService audit) =>
        SaveDesignation(id, req, db, me, audit);

    private static async Task<IResult> SaveDesignation(Guid? id, SaveDesignationRequest req, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var name = Clean(req.Name);
        var description = Clean(req.Description);
        if (name is null || name.Length < 2 || name.Length > 100) return Bad("Enter a designation (2 to 100 characters).");
        if (description?.Length > 500) return Bad("The description can be at most 500 characters.");

        Designation? desig = null;
        if (id is not null)
        {
            desig = await db.Designations.FirstOrDefaultAsync(d => d.Id == id && d.TenantId == me.TenantId);
            if (desig is null) return NotFound("That designation does not exist.");
        }
        if (await db.Designations.AnyAsync(d => d.TenantId == me.TenantId && d.Id != id && d.Name.ToLower() == name.ToLower()))
            return Bad($"A designation named {name} already exists.");

        var before = desig is null ? null : ToDto(desig);
        if (desig is null)
        {
            desig = new Designation { TenantId = me.TenantId, Name = name, CreatedBy = me.Id };
            db.Designations.Add(desig);
        }
        else
        {
            desig.UpdatedAtUtc = DateTime.UtcNow;
            desig.UpdatedBy = me.Id;
        }
        desig.Name = name;
        desig.Description = description;
        desig.IsActive = id is null || req.IsActive;

        audit.Record(before is null ? "designation.create" : "designation.update", null, "designation", desig.Id.ToString(),
            new { before, after = ToDto(desig) }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.Ok(ToDto(desig));
    }

    private static DesignationDto ToDto(Designation d) => new(d.Id, d.Name, d.Description, d.IsActive);

    // ---------- Holidays ----------

    private static async Task<IResult> ListHolidays(AppDbContext db, CurrentUser me, int? year)
    {
        var y = year ?? DateTime.Today.Year;
        if (y is < 2000 or > 2100) return Bad("Choose a year between 2000 and 2100.");
        var from = new DateOnly(y, 1, 1);
        var to = from.AddYears(1);
        var items = await db.Holidays.Where(h => h.TenantId == me.TenantId && h.Date >= from && h.Date < to)
            .OrderBy(h => h.Date).ToListAsync();
        return Results.Ok(items.Select(ToDto).ToList());
    }

    private static Task<IResult> CreateHoliday(SaveHolidayRequest req, AppDbContext db, CurrentUser me, AuditService audit) =>
        SaveHoliday(null, req, db, me, audit);

    private static Task<IResult> UpdateHoliday(Guid id, SaveHolidayRequest req, AppDbContext db, CurrentUser me, AuditService audit) =>
        SaveHoliday(id, req, db, me, audit);

    private static async Task<IResult> SaveHoliday(Guid? id, SaveHolidayRequest req, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var name = Clean(req.Name);
        var type = HolidayTypes.All.FirstOrDefault(t => t.Equals(Clean(req.Type) ?? HolidayTypes.Public, StringComparison.OrdinalIgnoreCase));
        if (req.Date.Year is < 2000 or > 2100) return Bad("Choose a date between 2000 and 2100.");
        if (name is null || name.Length < 2 || name.Length > 100) return Bad("Enter the holiday's name (2 to 100 characters).");
        if (type is null) return Bad("The holiday type must be Public or Optional.");

        Holiday? holiday = null;
        if (id is not null)
        {
            holiday = await db.Holidays.FirstOrDefaultAsync(h => h.Id == id && h.TenantId == me.TenantId);
            if (holiday is null) return NotFound("That holiday does not exist.");
        }
        var clash = await db.Holidays.Where(h => h.TenantId == me.TenantId && h.Id != id && h.Date == req.Date)
            .Select(h => h.Name).FirstOrDefaultAsync();
        if (clash is not null) return Bad($"{req.Date:d MMM yyyy} is already a holiday ({clash}).");

        var before = holiday is null ? null : ToDto(holiday);
        if (holiday is null)
        {
            holiday = new Holiday { TenantId = me.TenantId, Name = name, CreatedBy = me.Id };
            db.Holidays.Add(holiday);
        }
        else
        {
            holiday.UpdatedAtUtc = DateTime.UtcNow;
            holiday.UpdatedBy = me.Id;
        }
        holiday.Date = req.Date;
        holiday.Name = name;
        holiday.Type = type;

        audit.Record(before is null ? "holiday.create" : "holiday.update", null, "holiday", holiday.Id.ToString(),
            new { before, after = ToDto(holiday) }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.Ok(ToDto(holiday));
    }

    /// <summary>Holidays are not referenced by other records yet, so they can be removed outright.</summary>
    private static async Task<IResult> DeleteHoliday(Guid id, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var holiday = await db.Holidays.FirstOrDefaultAsync(h => h.Id == id && h.TenantId == me.TenantId);
        if (holiday is null) return NotFound("That holiday does not exist.");
        db.Holidays.Remove(holiday);
        audit.Record("holiday.delete", null, "holiday", holiday.Id.ToString(), new { before = ToDto(holiday) }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static HolidayDto ToDto(Holiday h) => new(h.Id, h.Date, h.Name, h.Type);

    // ---------- Helpers ----------

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string? Upper(string? s) => Clean(s)?.ToUpperInvariant();

    private static IResult Bad(string detail) => Results.Problem(statusCode: 400, title: "Check the details", detail: detail);
    private static IResult NotFound(string detail) => Results.Problem(statusCode: 404, title: "Not found", detail: detail);

    [GeneratedRegex("^[1-9][0-9]{5}$")] private static partial Regex PincodeRx();
    [GeneratedRegex("^[A-Z]{5}[0-9]{4}[A-Z]$")] private static partial Regex PanRx();
    [GeneratedRegex("^[A-Z]{4}[0-9]{5}[A-Z]$")] private static partial Regex TanRx();
    [GeneratedRegex("^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]$")] private static partial Regex GstinRx();
    [GeneratedRegex("^[A-Z0-9][A-Z0-9-]{0,19}$")] private static partial Regex CodeRx();
    [GeneratedRegex("^data:image/(png|jpeg|webp);base64,(?<data>[A-Za-z0-9+/=]+)$")] private static partial Regex LogoRx();
}
