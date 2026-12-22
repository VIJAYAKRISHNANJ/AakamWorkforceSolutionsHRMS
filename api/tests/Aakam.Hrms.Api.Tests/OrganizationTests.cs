using System.Net;
using Aakam.Hrms.Api.Endpoints;
using Aakam.Hrms.Api.Tests.Infrastructure;

namespace Aakam.Hrms.Api.Tests;

/// <summary>Company setup (MVP Step 2): company details, departments, designations and holidays.</summary>
[Collection(ApiCollection.Name)]
public class OrganizationTests(ApiFactory app)
{
    // A tiny valid PNG (1x1 pixel)
    private const string Png1x1 =
        "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    private static object Company(string? pan = "ABCDE1234F", string? gstin = "29ABCDE1234F1Z5", string? pincode = "560001") => new
    {
        legalName = "Aakam Workforce Solution Pvt Ltd",
        displayName = "Aakam",
        addressLine1 = "12 MG Road",
        city = "Bengaluru",
        state = "Karnataka",
        pincode,
        country = "India",
        email = "hr@aakam.test",
        pan,
        tan = "blra12345b",
        gstin,
        financialYearStartMonth = 4,
    };

    /// <summary>A code no other test uses, since tests share one database.</summary>
    private static string UniqueCode() => "D" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    /// <summary>A date in a year no other test uses.</summary>
    private static DateOnly UniqueDate() => new(2030 + Random.Shared.Next(0, 60), Random.Shared.Next(1, 13), Random.Shared.Next(1, 29));

    [Fact]
    public async Task Company_details_start_from_the_tenant_name_and_save()
    {
        var admin = await app.AdminAsync();
        var first = await (await admin.GetAsync("/api/v1/company")).ReadAsync<CompanyDto>();
        Assert.False(string.IsNullOrWhiteSpace(first.LegalName));

        var res = await admin.PutJsonAsync("/api/v1/company", Company());
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var saved = await res.ReadAsync<CompanyDto>();
        Assert.Equal("BLRA12345B", saved.Tan); // stored in capitals
        Assert.Equal(4, saved.FinancialYearStartMonth);

        var again = await (await admin.GetAsync("/api/v1/company")).ReadAsync<CompanyDto>();
        Assert.Equal("Aakam Workforce Solution Pvt Ltd", again.LegalName);
        Assert.Equal("29ABCDE1234F1Z5", again.Gstin);
    }

    [Theory]
    [InlineData("ABCD1234F", "29ABCDE1234F1Z5", "560001")]   // PAN too short
    [InlineData("ABCDE1234F", "29ZZZZZ9999Z1Z5", "560001")]  // GSTIN does not contain the PAN
    [InlineData("ABCDE1234F", "29ABCDE1234F1Z5", "060001")]  // PIN code starts with 0
    public async Task Company_details_with_bad_statutory_numbers_are_rejected(string pan, string gstin, string pincode)
    {
        var admin = await app.AdminAsync();
        var res = await admin.PutJsonAsync("/api/v1/company", Company(pan, gstin, pincode));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Logo_accepts_small_images_only()
    {
        var admin = await app.AdminAsync();
        var ok = await admin.PutJsonAsync("/api/v1/company/logo", new { dataUrl = Png1x1 });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(Png1x1, (await ok.ReadAsync<CompanyDto>()).LogoDataUrl);

        var svg = await admin.PutJsonAsync("/api/v1/company/logo", new { dataUrl = "data:image/svg+xml;base64,PHN2Zy8+" });
        Assert.Equal(HttpStatusCode.BadRequest, svg.StatusCode);

        var huge = "data:image/png;base64," + Convert.ToBase64String(new byte[OrganizationEndpoints.MaxLogoBytes + 1]);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutJsonAsync("/api/v1/company/logo", new { dataUrl = huge })).StatusCode);

        var removed = await admin.PutJsonAsync("/api/v1/company/logo", new { dataUrl = (string?)null });
        Assert.Null((await removed.ReadAsync<CompanyDto>()).LogoDataUrl);
    }

    [Fact]
    public async Task Departments_need_unique_codes_and_names_and_can_be_deactivated()
    {
        var admin = await app.AdminAsync();
        var code = UniqueCode();
        var name = "Dept " + code;
        var res = await admin.PostJsonAsync("/api/v1/departments", new { code = code.ToLowerInvariant(), name });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var dept = await res.ReadAsync<DepartmentDto>();
        Assert.Equal(code, dept.Code); // stored in capitals
        Assert.True(dept.IsActive);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJsonAsync("/api/v1/departments", new { code, name = "Other " + code })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJsonAsync("/api/v1/departments", new { code = UniqueCode(), name = name.ToUpperInvariant() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJsonAsync("/api/v1/departments", new { code = "has space", name = "Spaced" })).StatusCode);

        var off = await admin.PutJsonAsync($"/api/v1/departments/{dept.Id}", new { code, name, description = "Closed", isActive = false });
        Assert.Equal(HttpStatusCode.OK, off.StatusCode);

        var active = await (await admin.GetAsync("/api/v1/departments")).ReadAsync<List<DepartmentDto>>();
        Assert.DoesNotContain(active, d => d.Id == dept.Id);
        var all = await (await admin.GetAsync("/api/v1/departments?includeInactive=true")).ReadAsync<List<DepartmentDto>>();
        Assert.Contains(all, d => d.Id == dept.Id && !d.IsActive && d.Description == "Closed");
    }

    [Fact]
    public async Task Designations_can_be_added_and_renamed_without_duplicates()
    {
        var admin = await app.AdminAsync();
        var name = "Title " + UniqueCode();
        var desig = await (await admin.PostJsonAsync("/api/v1/designations", new { name })).ReadAsync<DesignationDto>();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJsonAsync("/api/v1/designations", new { name = name.ToLowerInvariant() })).StatusCode);

        var renamed = await admin.PutJsonAsync($"/api/v1/designations/{desig.Id}", new { name = name + " II", isActive = true });
        Assert.Equal(name + " II", (await renamed.ReadAsync<DesignationDto>()).Name);
    }

    [Fact]
    public async Task Holidays_are_one_per_date_and_listed_by_year()
    {
        var admin = await app.AdminAsync();
        var date = UniqueDate();
        while ((await (await admin.GetAsync($"/api/v1/holidays?year={date.Year}")).ReadAsync<List<HolidayDto>>()).Count > 0)
            date = UniqueDate();

        var res = await admin.PostJsonAsync("/api/v1/holidays", new { date, name = "Founders Day", type = "optional" });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var holiday = await res.ReadAsync<HolidayDto>();
        Assert.Equal("Optional", holiday.Type);

        var clash = await admin.PostJsonAsync("/api/v1/holidays", new { date, name = "Another" });
        Assert.Equal(HttpStatusCode.BadRequest, clash.StatusCode);
        Assert.Contains("Founders Day", (await clash.ReadProblemAsync()).Detail);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.PostJsonAsync("/api/v1/holidays", new { date = date.AddDays(1), name = "Bad type", type = "Bank" })).StatusCode);

        var year = await (await admin.GetAsync($"/api/v1/holidays?year={date.Year}")).ReadAsync<List<HolidayDto>>();
        Assert.Equal(holiday.Id, Assert.Single(year).Id);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/holidays/{holiday.Id}")).StatusCode);
        Assert.Empty(await (await admin.GetAsync($"/api/v1/holidays?year={date.Year}")).ReadAsync<List<HolidayDto>>());
    }

    [Fact]
    public async Task Employees_see_lists_but_cannot_change_them_or_see_company_details()
    {
        var (employee, _, _) = await app.ReadyUserAsync("Employee");
        Assert.Equal(HttpStatusCode.OK, (await employee.GetAsync("/api/v1/holidays")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await employee.GetAsync("/api/v1/departments")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await employee.GetAsync("/api/v1/designations")).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/api/v1/company")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.PostJsonAsync("/api/v1/holidays", new { date = UniqueDate(), name = "Mine" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.PostJsonAsync("/api/v1/departments", new { code = UniqueCode(), name = "Mine" })).StatusCode);
    }

    [Fact]
    public async Task HR_admins_manage_setup_and_payroll_admins_only_read_company_details()
    {
        var (hr, _, _) = await app.ReadyUserAsync("HRAdmin");
        var code = UniqueCode();
        Assert.Equal(HttpStatusCode.OK, (await hr.PostJsonAsync("/api/v1/departments", new { code, name = "HR made " + code })).StatusCode);

        var (payroll, _, _) = await app.ReadyUserAsync("PayrollAdmin");
        Assert.Equal(HttpStatusCode.OK, (await payroll.GetAsync("/api/v1/company")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await payroll.PutJsonAsync("/api/v1/company", Company())).StatusCode);
    }

    [Fact]
    public async Task Setup_changes_are_audited()
    {
        var admin = await app.AdminAsync();
        var code = UniqueCode();
        var dept = await (await admin.PostJsonAsync("/api/v1/departments", new { code, name = "Audited " + code })).ReadAsync<DepartmentDto>();
        var log = await (await admin.GetAsync("/api/v1/audit-logs?action=department.create&pageSize=100")).ReadAsync<Services.PagedResult<AuditItemProbe>>();
        Assert.Contains(log.Items, a => a.EntityId == dept.Id.ToString());
    }

    public record AuditItemProbe(string Action, string? EntityId);
}
