using System.Net;
using Aakam.Hrms.Api.Endpoints;
using Aakam.Hrms.Api.Services;
using Aakam.Hrms.Api.Tests.Infrastructure;

namespace Aakam.Hrms.Api.Tests;

/// <summary>User management (Users &amp; Roles screen).</summary>
[Collection(ApiCollection.Name)]
public class UserTests(ApiFactory app)
{
    [Fact]
    public async Task Creating_a_user_gives_a_strong_one_time_password()
    {
        var created = await app.CreateUserAsync(["Manager"]);

        Assert.Equal(14, created.TemporaryPassword.Length);
        Assert.Matches("[A-Z]", created.TemporaryPassword);
        Assert.Matches("[a-z]", created.TemporaryPassword);
        Assert.Matches("[0-9]", created.TemporaryPassword);
        Assert.Matches("[^A-Za-z0-9]", created.TemporaryPassword);
        Assert.Equal(["Manager"], created.User.Roles);
        Assert.True(created.User.IsActive);
    }

    [Fact]
    public async Task Duplicate_email_and_unknown_role_are_rejected()
    {
        var admin = await app.AdminAsync();
        var email = Scenario.NewEmail();
        await app.CreateUserAsync(["Employee"], email);

        var duplicate = await admin.PostJsonAsync("/api/v1/users", new { fullName = "Again", email, roles = Array.Empty<string>() });
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);

        var badRole = await admin.PostJsonAsync("/api/v1/users", new { fullName = "X Y", email = Scenario.NewEmail(), roles = new[] { "NoSuchRole" } });
        Assert.Equal(HttpStatusCode.BadRequest, badRole.StatusCode);
    }

    [Fact]
    public async Task List_supports_search()
    {
        var created = await app.CreateUserAsync(["Recruiter"]);
        var admin = await app.AdminAsync();

        var res = await admin.GetAsync($"/api/v1/users?search={Uri.EscapeDataString(created.User.Email)}");
        var page = await res.ReadAsync<PagedResult<UserListItem>>();
        Assert.Equal(1, page.Total);
        Assert.Equal(created.User.Id, page.Items[0].Id);
    }

    [Fact]
    public async Task Roles_without_permission_cannot_manage_users()
    {
        var (manager, _, _) = await app.ReadyUserAsync("Manager");
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/v1/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostJsonAsync("/api/v1/users",
            new { fullName = "Sneaky", email = Scenario.NewEmail(), roles = new[] { "SuperAdmin" } })).StatusCode);
    }

    [Fact]
    public async Task HR_admin_can_view_users_but_not_change_them()
    {
        var (hr, _, _) = await app.ReadyUserAsync("HRAdmin");
        Assert.Equal(HttpStatusCode.OK, (await hr.GetAsync("/api/v1/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await hr.PostJsonAsync("/api/v1/users",
            new { fullName = "New Person", email = Scenario.NewEmail(), roles = Array.Empty<string>() })).StatusCode);
    }

    [Fact]
    public async Task Role_change_takes_effect_immediately()
    {
        var (user, created, _) = await app.ReadyUserAsync("Employee");
        var admin = await app.AdminAsync();

        var res = await admin.PutJsonAsync($"/api/v1/users/{created.Id}",
            new { fullName = created.FullName, roles = new[] { "Employee", "Recruiter" }, isActive = true });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        // The old session carried the old roles, so it is signed out
        Assert.Equal(HttpStatusCode.Unauthorized, (await user.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Deactivated_user_cannot_sign_in()
    {
        var (_, created, password) = await app.ReadyUserAsync("Employee");
        var admin = await app.AdminAsync();
        await admin.PutJsonAsync($"/api/v1/users/{created.Id}", new { fullName = created.FullName, roles = created.Roles, isActive = false });

        var res = await app.CreateClient().RawLoginAsync(created.Email, password);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Locked_user_can_be_unlocked_by_admin()
    {
        var (_, created, password) = await app.ReadyUserAsync("Employee");
        var client = app.CreateClient();
        for (var i = 0; i < 5; i++) await client.RawLoginAsync(created.Email, "Wrong@Pass1");

        var admin = await app.AdminAsync();
        var list = await (await admin.GetAsync($"/api/v1/users?status=locked&search={Uri.EscapeDataString(created.Email)}"))
            .ReadAsync<PagedResult<UserListItem>>();
        Assert.True(list.Items.Single().IsLockedOut);

        Assert.Equal(HttpStatusCode.OK, (await admin.PostJsonAsync($"/api/v1/users/{created.Id}/unlock")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.RawLoginAsync(created.Email, password)).StatusCode);
    }

    [Fact]
    public async Task Admin_password_reset_gives_new_temporary_password_and_signs_user_out()
    {
        var (user, created, oldPassword) = await app.ReadyUserAsync("Employee");
        var admin = await app.AdminAsync();

        var res = await admin.PostJsonAsync($"/api/v1/users/{created.Id}/reset-password");
        var reset = await res.ReadAsync<TempPasswordResponse>();
        Assert.True(reset.User.MustChangePassword);

        Assert.Equal(HttpStatusCode.Unauthorized, (await user.GetAsync("/api/v1/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().RawLoginAsync(created.Email, oldPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.CreateClient().RawLoginAsync(created.Email, reset.TemporaryPassword)).StatusCode);
    }

    [Fact]
    public async Task Admin_cannot_lock_themselves_out()
    {
        var admin = await app.AdminAsync();
        var me = await (await admin.GetAsync("/api/v1/auth/me")).ReadAsync<UserDto>();

        var deactivateSelf = await admin.PutJsonAsync($"/api/v1/users/{me.Id}",
            new { fullName = me.Name, roles = new[] { "SuperAdmin" }, isActive = false });
        Assert.Equal(HttpStatusCode.BadRequest, deactivateSelf.StatusCode);

        var dropOwnAdmin = await admin.PutJsonAsync($"/api/v1/users/{me.Id}",
            new { fullName = me.Name, roles = new[] { "HRAdmin" }, isActive = true });
        Assert.Equal(HttpStatusCode.BadRequest, dropOwnAdmin.StatusCode);
    }

    [Fact]
    public async Task Company_admin_cannot_grant_or_change_super_admin()
    {
        var (companyAdmin, _, _) = await app.ReadyUserAsync("CompanyAdmin");

        var grant = await companyAdmin.PostJsonAsync("/api/v1/users",
            new { fullName = "Climber", email = Scenario.NewEmail(), roles = new[] { "SuperAdmin" } });
        Assert.Equal(HttpStatusCode.BadRequest, grant.StatusCode);

        var superId = (await (await (await app.AdminAsync()).GetAsync("/api/v1/auth/me")).ReadAsync<UserDto>()).Id;
        var reset = await companyAdmin.PostJsonAsync($"/api/v1/users/{superId}/reset-password");
        Assert.Equal(HttpStatusCode.Forbidden, reset.StatusCode);
    }
}
