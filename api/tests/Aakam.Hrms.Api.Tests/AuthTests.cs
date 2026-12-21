using System.Net;
using Aakam.Hrms.Api.Endpoints;
using Aakam.Hrms.Api.Tests.Infrastructure;

namespace Aakam.Hrms.Api.Tests;

/// <summary>Sign-in and password rules (FR-AUTH-001 to 012).</summary>
[Collection(ApiCollection.Name)]
public class AuthTests(ApiFactory app)
{
    [Fact]
    public async Task Health_check_answers()
    {
        var res = await app.CreateClient().GetAsync("/api/v1/health");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_user_get_the_same_message()
    {
        var client = app.CreateClient();
        var wrong = await client.RawLoginAsync(ApiFactory.AdminEmail, "Wrong@Pass1");
        var unknown = await client.RawLoginAsync("nobody@test.local", "Wrong@Pass1");

        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        // Same text, so nobody can find out which emails have accounts
        Assert.Equal((await wrong.ReadProblemAsync()).Detail, (await unknown.ReadProblemAsync()).Detail);
    }

    [Fact]
    public async Task Correct_sign_in_returns_token_roles_and_permissions()
    {
        var login = await app.CreateClient().LoginAsync(ApiFactory.AdminEmail, ApiFactory.AdminPassword);

        Assert.False(string.IsNullOrEmpty(login.AccessToken));
        Assert.Contains("SuperAdmin", login.User.Roles);
        Assert.Contains("users.manage", login.User.Permissions);
        Assert.Equal("Aakam Workforce Solution", login.User.TenantName);
        Assert.False(login.User.MustChangePassword);
    }

    [Fact]
    public async Task Protected_endpoint_needs_a_token()
    {
        var res = await app.CreateClient().GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task New_user_must_change_starting_password_before_anything_else()
    {
        var created = await app.CreateUserAsync(["CompanyAdmin"]);
        Assert.True(created.User.MustChangePassword);

        var client = app.CreateClient();
        var login = await client.LoginAsync(created.User.Email, created.TemporaryPassword);
        Assert.True(login.User.MustChangePassword);

        // Even with admin permissions, only the sign-in endpoints work until the password is changed
        var users = await client.WithToken(login.AccessToken).GetAsync("/api/v1/users");
        Assert.Equal(HttpStatusCode.Unauthorized, users.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Change_password_checks_current_password_and_rules()
    {
        var created = await app.CreateUserAsync(["Employee"]);
        var client = app.CreateClient();
        var login = await client.LoginAsync(created.User.Email, created.TemporaryPassword);
        client.WithToken(login.AccessToken);

        var wrongCurrent = await client.PostJsonAsync("/api/v1/auth/change-password",
            new { currentPassword = "Not@Mine123", newPassword = "Good@Pass123" });
        Assert.Equal(HttpStatusCode.BadRequest, wrongCurrent.StatusCode);
        Assert.Contains("current password is incorrect", (await wrongCurrent.ReadProblemAsync()).Detail);

        var tooWeak = await client.PostJsonAsync("/api/v1/auth/change-password",
            new { currentPassword = created.TemporaryPassword, newPassword = "abc" });
        Assert.Equal(HttpStatusCode.BadRequest, tooWeak.StatusCode);
    }

    [Fact]
    public async Task Changing_password_signs_out_old_sessions()
    {
        var (client, user, password) = await app.ReadyUserAsync("Employee");
        // A second device signed in with the same password
        var oldSession = (await app.CreateClient().LoginAsync(user.Email, password)).AccessToken;

        var changed = await client.PostJsonAsync("/api/v1/auth/change-password",
            new { currentPassword = password, newPassword = "Next@Pass321" });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);

        var withOld = await app.CreateClient().WithToken(oldSession).GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, withOld.StatusCode);
    }

    [Fact]
    public async Task Last_five_passwords_cannot_be_reused()
    {
        var (client, _, password) = await app.ReadyUserAsync("Employee");
        var changed = await client.PostJsonAsync("/api/v1/auth/change-password",
            new { currentPassword = password, newPassword = "Second@Pass1" });
        client.WithToken((await changed.ReadAsync<LoginResponse>()).AccessToken);

        var reuse = await client.PostJsonAsync("/api/v1/auth/change-password",
            new { currentPassword = "Second@Pass1", newPassword = password });
        Assert.Equal(HttpStatusCode.BadRequest, reuse.StatusCode);
        Assert.Contains("last 5 passwords", (await reuse.ReadProblemAsync()).Detail);
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_even_for_the_right_password()
    {
        var (_, user, password) = await app.ReadyUserAsync("Employee");
        var client = app.CreateClient();

        for (var i = 1; i <= 4; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.RawLoginAsync(user.Email, $"Wrong@Pass{i}")).StatusCode);
        var fifth = await client.RawLoginAsync(user.Email, "Wrong@Pass5");
        Assert.Contains("locked", (await fifth.ReadProblemAsync()).Detail);

        var right = await client.RawLoginAsync(user.Email, password);
        Assert.Equal(HttpStatusCode.Unauthorized, right.StatusCode);
        Assert.Contains("locked", (await right.ReadProblemAsync()).Detail);
    }

    [Fact]
    public async Task Own_sign_in_history_is_available()
    {
        var (client, _, _) = await app.ReadyUserAsync("Employee");
        var res = await client.GetAsync("/api/v1/auth/my-logins");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var items = await res.ReadAsync<List<MyLoginDto>>();
        Assert.Contains(items, l => l.Succeeded);
    }
}

/// <summary>Login rate limit, in its own app instance with a low limit (NFR-05). Same collection, so it never runs
/// at the same time as the shared app's start-up (both set process-wide settings while starting).</summary>
[Collection(ApiCollection.Name)]
public class RateLimitTests
{
    [Fact]
    public async Task Too_many_sign_in_attempts_are_refused()
    {
        var app = new ApiFactory(loginPerMinute: 3);
        await app.InitializeAsync(); // uses 1 attempt (the admin's first sign-in)
        try
        {
            var client = app.CreateClient();
            var statuses = new List<HttpStatusCode>();
            for (var i = 0; i < 4; i++) statuses.Add((await client.RawLoginAsync("nobody@test.local", "Wrong@Pass1")).StatusCode);
            Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
        }
        finally
        {
            await app.DisposeAsync();
        }
    }
}
