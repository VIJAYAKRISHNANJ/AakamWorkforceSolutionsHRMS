using System.Net;
using System.Net.Http.Headers;
using Aakam.Hrms.Api.Endpoints;
using Aakam.Hrms.Api.Services;
using Aakam.Hrms.Api.Tests.Infrastructure;
using ClosedXML.Excel;

namespace Aakam.Hrms.Api.Tests;

/// <summary>Employees (MVP Step 3): records, privacy, sign-in accounts, documents and Excel import.</summary>
[Collection(ApiCollection.Name)]
public class EmployeeTests(ApiFactory app)
{
    private static readonly byte[] Pdf = "%PDF-1.4\n%test\n"u8.ToArray();

    private static string Unique(string prefix) => prefix + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    private static Dictionary<string, object?> NewEmployee(string? code = null, string? workEmail = null) => new()
    {
        ["employeeCode"] = code,
        ["firstName"] = "Priya",
        ["lastName"] = "Raman",
        ["workEmail"] = workEmail ?? Scenario.NewEmail("emp"),
        ["phone"] = "98765 43210",
        ["dateOfJoining"] = "2025-06-02",
        ["dateOfBirth"] = "1996-03-14",
        ["bankAccountNumber"] = "123456789012",
        ["bankIfsc"] = "sbin0001234",
        ["pan"] = "abcde1234f",
        ["uan"] = "100200300400",
    };

    private static async Task<EmployeeDto> CreateAsync(HttpClient admin, Dictionary<string, object?> body)
    {
        var res = await admin.PostJsonAsync("/api/v1/employees", body);
        if (res.StatusCode != HttpStatusCode.OK) Assert.Fail((await res.ReadProblemAsync()).Detail);
        return await res.ReadAsync<EmployeeDto>();
    }

    /// <summary>An employee with a sign-in account whose first password change is done; returns their signed-in client.</summary>
    private async Task<(EmployeeDto Employee, HttpClient Client)> EmployeeWithLoginAsync(HttpClient admin)
    {
        var emp = await CreateAsync(admin, NewEmployee());
        var acct = await (await admin.PostJsonAsync($"/api/v1/employees/{emp.Id}/account", new { sendEmail = false })).ReadAsync<TempPasswordResponse>();
        var client = app.CreateClient();
        var first = await client.LoginAsync(acct.User.Email, acct.TemporaryPassword);
        var changed = await client.WithToken(first.AccessToken).PostJsonAsync("/api/v1/auth/change-password",
            new { currentPassword = acct.TemporaryPassword, newPassword = "Ready@Pass789" });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        client.WithToken((await changed.ReadAsync<LoginResponse>()).AccessToken);
        return (emp, client);
    }

    [Fact]
    public async Task New_employees_get_the_next_code_and_tidied_details()
    {
        var admin = await app.AdminAsync();
        var a = await CreateAsync(admin, NewEmployee());
        var b = await CreateAsync(admin, NewEmployee());
        Assert.Matches("^EMP[0-9]{4}$", a.EmployeeCode);
        Assert.True(int.Parse(b.EmployeeCode[3..]) > int.Parse(a.EmployeeCode[3..]));

        Assert.Equal("Priya Raman", a.FullName);
        Assert.Equal("9876543210", a.Phone);
        Assert.Equal("SBIN0001234", a.BankIfsc);
        Assert.Equal("ABCDE1234F", a.Pan);
        Assert.Equal("Permanent", a.EmploymentType);
        Assert.Equal("Active", a.Status);
    }

    [Theory]
    [InlineData("bankIfsc", "SBIN1001234")]   // 5th character must be 0
    [InlineData("pan", "ABCD1234F")]
    [InlineData("uan", "12345")]
    [InlineData("phone", "12345")]
    [InlineData("dateOfJoining", null)]
    [InlineData("dateOfBirth", "2020-01-01")]  // too young
    public async Task Wrong_details_are_refused(string field, string? value)
    {
        var admin = await app.AdminAsync();
        var body = NewEmployee();
        body[field] = value;
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJsonAsync("/api/v1/employees", body)).StatusCode);
    }

    [Fact]
    public async Task Codes_and_work_emails_are_unique()
    {
        var admin = await app.AdminAsync();
        var code = Unique("T");
        var email = Scenario.NewEmail("dup");
        await CreateAsync(admin, NewEmployee(code, email));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJsonAsync("/api/v1/employees", NewEmployee(code.ToLowerInvariant()))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJsonAsync("/api/v1/employees", NewEmployee(null, email.ToUpperInvariant()))).StatusCode);
    }

    [Fact]
    public async Task Managers_cannot_form_a_loop()
    {
        var admin = await app.AdminAsync();
        var boss = await CreateAsync(admin, NewEmployee());
        var report = NewEmployee();
        report["managerId"] = boss.Id;
        var worker = await CreateAsync(admin, report);
        Assert.Equal(boss.FullName, worker.ManagerName);

        var bossBody = NewEmployee(boss.EmployeeCode, boss.WorkEmail);
        bossBody["managerId"] = worker.Id;
        var loop = await admin.PutJsonAsync($"/api/v1/employees/{boss.Id}", bossBody);
        Assert.Equal(HttpStatusCode.BadRequest, loop.StatusCode);
        Assert.Contains("loop", (await loop.ReadProblemAsync()).Detail);
    }

    [Fact]
    public async Task Staff_see_the_directory_and_their_own_record_but_not_others()
    {
        var admin = await app.AdminAsync();
        var other = await CreateAsync(admin, NewEmployee());
        var (me, client) = await EmployeeWithLoginAsync(admin);

        var dir = await (await client.GetAsync($"/api/v1/employees?search={other.EmployeeCode}")).ReadAsync<PagedResult<EmployeeListItem>>();
        Assert.Equal(other.Id, Assert.Single(dir.Items).Id);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/employees/{other.Id}")).StatusCode);
        var mine = await (await client.GetAsync("/api/v1/employees/me")).ReadAsync<EmployeeDto>();
        Assert.Equal(me.Id, mine.Id);
        Assert.Equal("ABCDE1234F", mine.Pan); // their own statutory numbers are visible to them

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutJsonAsync($"/api/v1/employees/{me.Id}", NewEmployee())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostJsonAsync("/api/v1/employees", NewEmployee())).StatusCode);
    }

    [Fact]
    public async Task Employees_update_their_contact_details_but_not_their_job_or_bank()
    {
        var admin = await app.AdminAsync();
        var (me, client) = await EmployeeWithLoginAsync(admin);
        var res = await client.PutJsonAsync("/api/v1/employees/me", new
        {
            phone = "9000000001", personalEmail = "Priya@Home.test", bloodGroup = "o+",
            emergencyContactName = "Ravi Raman", emergencyContactRelation = "Brother", emergencyContactPhone = "9000000002",
        });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var updated = await res.ReadAsync<EmployeeDto>();
        Assert.Equal("9000000001", updated.Phone);
        Assert.Equal("priya@home.test", updated.PersonalEmail);
        Assert.Equal("O+", updated.BloodGroup);
        Assert.Equal(me.BankAccountNumber, updated.BankAccountNumber); // unchanged
        Assert.Equal(me.DateOfJoining, updated.DateOfJoining);
    }

    [Fact]
    public async Task Marking_an_employee_as_left_closes_their_sign_in()
    {
        var admin = await app.AdminAsync();
        var (me, client) = await EmployeeWithLoginAsync(admin);
        var body = NewEmployee(me.EmployeeCode, me.WorkEmail);
        body["status"] = "Exited";
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutJsonAsync($"/api/v1/employees/{me.Id}", body)).StatusCode); // needs a last day
        body["exitDate"] = "2026-11-30";
        Assert.Equal(HttpStatusCode.OK, (await admin.PutJsonAsync($"/api/v1/employees/{me.Id}", body)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/employees/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().RawLoginAsync(me.WorkEmail!, "Ready@Pass789")).StatusCode);
    }

    [Fact]
    public async Task An_existing_sign_in_can_be_linked_once()
    {
        var admin = await app.AdminAsync();
        var created = await app.CreateUserAsync(["Employee"]);
        var emp = await CreateAsync(admin, NewEmployee());
        var linked = await admin.PostJsonAsync($"/api/v1/employees/{emp.Id}/account", new { linkUserId = created.User.Id });
        Assert.Equal(created.User.Email, (await linked.ReadAsync<EmployeeDto>()).AccountEmail);

        var other = await CreateAsync(admin, NewEmployee());
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.PostJsonAsync($"/api/v1/employees/{other.Id}/account", new { linkUserId = created.User.Id })).StatusCode);

        var unlinked = await admin.DeleteAsync($"/api/v1/employees/{emp.Id}/account");
        Assert.Null((await unlinked.ReadAsync<EmployeeDto>()).UserId);
    }

    private static MultipartFormDataContent Upload(byte[] bytes, string name, string category = "ID proof")
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return new MultipartFormDataContent { { file, "file", name }, { new StringContent(category), "category" } };
    }

    [Fact]
    public async Task Documents_are_checked_and_private()
    {
        var admin = await app.AdminAsync();
        var (me, client) = await EmployeeWithLoginAsync(admin);
        var (_, stranger) = await EmployeeWithLoginAsync(admin);

        var byHr = await admin.PostAsync($"/api/v1/employees/{me.Id}/documents", Upload(Pdf, "../../aadhaar card.exe"));
        Assert.Equal(HttpStatusCode.OK, byHr.StatusCode);
        var doc = await byHr.ReadAsync<EmployeeDocumentDto>();
        Assert.Equal("application/pdf", doc.ContentType);
        Assert.Equal("aadhaar card.pdf", doc.FileName); // folders dropped, extension matches the real type

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/v1/employees/{me.Id}/documents", Upload(Pdf, "degree.pdf", "Education"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/api/v1/employees/{me.Id}/documents", Upload("hello"u8.ToArray(), "note.pdf"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/api/v1/employees/{me.Id}/documents", Upload(Pdf, "x.pdf", "Selfie"))).StatusCode);

        var list = await (await client.GetAsync($"/api/v1/employees/{me.Id}/documents")).ReadAsync<List<EmployeeDocumentDto>>();
        Assert.Equal(2, list.Count);
        var file = await client.GetAsync($"/api/v1/employees/documents/{doc.Id}/file");
        Assert.Equal(Pdf, await file.Content.ReadAsByteArrayAsync());

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/v1/employees/documents/{doc.Id}/file")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsync($"/api/v1/employees/{me.Id}/documents", Upload(Pdf, "x.pdf"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync($"/api/v1/employees/documents/{doc.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/employees/documents/{doc.Id}")).StatusCode);
    }

    private static MultipartFormDataContent Workbook(params string?[][] rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Employees");
        string[] headers = ["Employee code", "First name *", "Last name", "Work email", "Manager code", "Date of joining *", "IFSC"];
        for (var c = 0; c < headers.Length; c++) ws.Cell(1, c + 1).Value = headers[c];
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                if (rows[r][c] is { } v) ws.Cell(r + 2, c + 1).Value = v;
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        var file = new ByteArrayContent(ms.ToArray());
        return new MultipartFormDataContent { { file, "file", "staff.xlsx" } };
    }

    [Fact]
    public async Task Import_checks_every_row_before_saving_any()
    {
        var admin = await app.AdminAsync();
        var template = await admin.GetAsync("/api/v1/employees/import/template");
        Assert.Equal(HttpStatusCode.OK, template.StatusCode);
        Assert.Equal("Employees", new XLWorkbook(await template.Content.ReadAsStreamAsync()).Worksheets.First().Name);

        var boss = Unique("B");
        var e1 = Scenario.NewEmail("imp");
        var e2 = Scenario.NewEmail("imp");

        // One bad row (date and IFSC): nothing is saved, and each problem names its row
        var bad = await (await admin.PostAsync("/api/v1/employees/import?dryRun=false", Workbook(
            [boss, "Anil", "Kumar", e1, null, "01-04-2024", null],
            [null, "Meena", null, e2, boss, "31-02-2024", "SBIN1001234"]))).ReadAsync<ImportResult>();
        Assert.False(bad.Imported);
        Assert.Equal(1, bad.Valid);
        var row3 = bad.Rows.Single(r => r.Row == 3);
        Assert.True(row3.Errors.Count == 2, string.Join(" | ", row3.Errors));
        var noneYet = await (await admin.GetAsync($"/api/v1/employees?search={boss}")).ReadAsync<PagedResult<EmployeeListItem>>();
        Assert.Empty(noneYet.Items);

        // Fixed: both rows go in, and the manager is found in the same file
        var good = await (await admin.PostAsync("/api/v1/employees/import?dryRun=false", Workbook(
            [boss, "Anil", "Kumar", e1, null, "01-04-2024", null],
            [null, "Meena", null, e2, boss, "15-02-2024", "SBIN0001234"]))).ReadAsync<ImportResult>();
        Assert.True(good.Imported, string.Join(" | ", good.Rows.SelectMany(r => r.Errors)));
        var meenaCode = good.Rows.Single(r => r.Row == 3).EmployeeCode;
        Assert.Matches("^EMP[0-9]{4}$", meenaCode);

        var meena = (await (await admin.GetAsync($"/api/v1/employees?search={meenaCode}")).ReadAsync<PagedResult<EmployeeListItem>>()).Items.Single();
        var full = await (await admin.GetAsync($"/api/v1/employees/{meena.Id}")).ReadAsync<EmployeeDto>();
        Assert.Equal("Anil Kumar", full.ManagerName);
        Assert.Equal(new DateOnly(2024, 2, 15), full.DateOfJoining);

        // The same file again: the codes and emails now exist
        var again = await (await admin.PostAsync("/api/v1/employees/import?dryRun=true", Workbook(
            [boss, "Anil", "Kumar", e1, null, "01-04-2024", null]))).ReadAsync<ImportResult>();
        Assert.Equal(0, again.Valid);
    }

    [Fact]
    public async Task Import_refuses_files_that_are_not_excel()
    {
        var admin = await app.AdminAsync();
        var csv = new MultipartFormDataContent { { new ByteArrayContent("a,b\n1,2"u8.ToArray()), "file", "staff.csv" } };
        var res = await admin.PostAsync("/api/v1/employees/import", csv);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }
}
