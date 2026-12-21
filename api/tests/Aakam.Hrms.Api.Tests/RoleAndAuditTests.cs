using System.Net;
using System.Text.Json;
using Aakam.Hrms.Api.Endpoints;
using Aakam.Hrms.Api.Services;
using Aakam.Hrms.Api.Tests.Infrastructure;
using Npgsql;

namespace Aakam.Hrms.Api.Tests;

/// <summary>Roles and permissions (FR-RBAC) and the audit log (FR-AUD).</summary>
[Collection(ApiCollection.Name)]
public class RoleAndAuditTests(ApiFactory app)
{
    private async Task<RoleDto> RoleAsync(HttpClient admin, string name) =>
        (await (await admin.GetAsync("/api/v1/roles")).ReadAsync<RolesResponse>()).Roles.Single(r => r.Name == name);

    [Fact]
    public async Task All_eight_standard_roles_exist()
    {
        var admin = await app.AdminAsync();
        var roles = (await (await admin.GetAsync("/api/v1/roles")).ReadAsync<RolesResponse>()).Roles.Select(r => r.Name);
        Assert.Equal(["SuperAdmin", "CompanyAdmin", "HRAdmin", "Recruiter", "PayrollAdmin", "Manager", "Employee", "ClientUser"], roles);
    }

    [Fact]
    public async Task Super_admin_role_cannot_be_weakened()
    {
        var admin = await app.AdminAsync();
        var super = await RoleAsync(admin, "SuperAdmin");
        Assert.False(super.Editable);
        var res = await admin.PutJsonAsync($"/api/v1/roles/{super.Id}/permissions", new { permissions = Array.Empty<string>() });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task Granting_a_permission_works_and_unknown_ones_are_rejected()
    {
        var admin = await app.AdminAsync();
        var payroll = await RoleAsync(admin, "PayrollAdmin");
        try
        {
            Assert.Equal(HttpStatusCode.BadRequest,
                (await admin.PutJsonAsync($"/api/v1/roles/{payroll.Id}/permissions", new { permissions = new[] { "bogus.perm" } })).StatusCode);

            var ok = await admin.PutJsonAsync($"/api/v1/roles/{payroll.Id}/permissions", new { permissions = new[] { "users.read" } });
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

            // A Payroll Administrator signing in now may view users
            var (client, _, _) = await app.ReadyUserAsync("PayrollAdmin");
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/users")).StatusCode);
        }
        finally
        {
            await admin.PutJsonAsync($"/api/v1/roles/{payroll.Id}/permissions", new { permissions = payroll.Permissions });
        }
    }

    [Fact]
    public async Task Admin_actions_are_recorded_with_who_did_them()
    {
        var created = await app.CreateUserAsync(["Employee"]);
        var admin = await app.AdminAsync();

        var page = await (await admin.GetAsync($"/api/v1/audit-logs?search={created.User.Id}&pageSize=50"))
            .ReadAsync<PagedResult<AuditItem>>();
        var entry = Assert.Single(page.Items, a => a.Action == "user.create");
        Assert.Equal(ApiFactory.AdminEmail, entry.UserName);
        using var details = JsonDocument.Parse(entry.Details!);
        Assert.Equal(created.User.Email, details.RootElement.GetProperty("email").GetString());
    }

    [Fact]
    public async Task Failed_sign_ins_appear_in_sign_in_history()
    {
        var email = Scenario.NewEmail("ghost");
        await app.CreateClient().RawLoginAsync(email, "Wrong@Pass1");
        var admin = await app.AdminAsync();

        var page = await (await admin.GetAsync($"/api/v1/login-history?succeeded=false&search={Uri.EscapeDataString(email)}"))
            .ReadAsync<PagedResult<LoginItem>>();
        var item = Assert.Single(page.Items);
        Assert.Equal("unknown_user", item.FailureReason);
    }

    [Fact]
    public async Task Audit_and_history_need_permission()
    {
        var (employee, _, _) = await app.ReadyUserAsync("Employee");
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/api/v1/audit-logs")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/api/v1/login-history")).StatusCode);
    }

    [Theory]
    [InlineData("UPDATE audit_logs SET action = 'tampered'")]
    [InlineData("DELETE FROM audit_logs")]
    [InlineData("TRUNCATE audit_logs")]
    public async Task Database_refuses_to_change_audit_records(string sql)
    {
        await using var conn = new NpgsqlConnection(app.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        var error = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
        Assert.Contains("append-only", error.MessageText);
    }
}
