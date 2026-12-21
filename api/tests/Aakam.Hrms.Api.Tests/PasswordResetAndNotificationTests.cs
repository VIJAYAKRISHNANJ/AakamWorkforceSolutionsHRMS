using System.Net;
using System.Text.RegularExpressions;
using Aakam.Hrms.Api.Endpoints;
using Aakam.Hrms.Api.Services;
using Aakam.Hrms.Api.Tests.Infrastructure;
using Npgsql;

namespace Aakam.Hrms.Api.Tests;

/// <summary>MVP Step 1: forgot / reset password by email (FR-AUTH-004) and notifications (FR-NTF).</summary>
[Collection(ApiCollection.Name)]
public partial class PasswordResetAndNotificationTests(ApiFactory app)
{
    [GeneratedRegex(@"http://hrms\.test/reset-password\?email=(?<email>[^&\s]+)&token=(?<token>[A-Za-z0-9_\-]+)")]
    private static partial Regex ResetLink();

    private async Task<(string Email, string Token)> RequestResetAsync(string email)
    {
        var before = app.Emails.To(email).Count;
        var res = await app.CreateClient().PostJsonAsync("/api/v1/auth/forgot-password", new { email });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var mail = await app.Emails.WaitForAsync(email, e => e.Subject.Contains("Reset") && app.Emails.To(email).Count > before);
        var m = ResetLink().Match(mail.Text);
        Assert.True(m.Success, "reset email should contain the link");
        return (Uri.UnescapeDataString(m.Groups["email"].Value), m.Groups["token"].Value);
    }

    [Fact]
    public async Task Forgot_password_gives_the_same_answer_whether_or_not_the_account_exists()
    {
        var (_, user, _) = await app.ReadyUserAsync("Employee");
        var client = app.CreateClient();
        var known = await (await client.PostJsonAsync("/api/v1/auth/forgot-password", new { email = user.Email })).ReadAsync<MessageResponse>();
        var unknown = await (await client.PostJsonAsync("/api/v1/auth/forgot-password", new { email = "ghost@test.local" })).ReadAsync<MessageResponse>();

        Assert.Equal(known.Message, unknown.Message);
        await app.Emails.WaitForAsync(user.Email);
        Assert.Empty(app.Emails.To("ghost@test.local"));
    }

    [Fact]
    public async Task Reset_link_sets_a_new_password_and_works_only_once()
    {
        var (_, user, oldPassword) = await app.ReadyUserAsync("Employee");
        var (email, token) = await RequestResetAsync(user.Email);

        var reset = await app.CreateClient().PostJsonAsync("/api/v1/auth/reset-password",
            new { email, token, newPassword = "Fresh@Pass2026" });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);

        var client = app.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.RawLoginAsync(user.Email, oldPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.RawLoginAsync(user.Email, "Fresh@Pass2026")).StatusCode);

        var again = await app.CreateClient().PostJsonAsync("/api/v1/auth/reset-password",
            new { email, token, newPassword = "Other@Pass2026" });
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        Assert.Contains("invalid or has expired", (await again.ReadProblemAsync()).Detail);
    }

    [Fact]
    public async Task Reset_rejects_a_made_up_token_and_old_passwords()
    {
        var (_, user, oldPassword) = await app.ReadyUserAsync("Employee");

        var fake = await app.CreateClient().PostJsonAsync("/api/v1/auth/reset-password",
            new { email = user.Email, token = "bm90LWEtcmVhbC10b2tlbg", newPassword = "Fresh@Pass2026" });
        Assert.Equal(HttpStatusCode.BadRequest, fake.StatusCode);

        var (email, token) = await RequestResetAsync(user.Email);
        var reuse = await app.CreateClient().PostJsonAsync("/api/v1/auth/reset-password",
            new { email, token, newPassword = oldPassword });
        Assert.Equal(HttpStatusCode.BadRequest, reuse.StatusCode);
        Assert.Contains("last 5 passwords", (await reuse.ReadProblemAsync()).Detail);
    }

    [Fact]
    public async Task Reset_also_unlocks_a_locked_account()
    {
        var (_, user, _) = await app.ReadyUserAsync("Employee");
        var client = app.CreateClient();
        for (var i = 0; i < 5; i++) await client.RawLoginAsync(user.Email, "Wrong@Pass1");

        var (email, token) = await RequestResetAsync(user.Email);
        await app.CreateClient().PostJsonAsync("/api/v1/auth/reset-password", new { email, token, newPassword = "Fresh@Pass2026" });

        Assert.Equal(HttpStatusCode.OK, (await client.RawLoginAsync(user.Email, "Fresh@Pass2026")).StatusCode);
    }

    [Fact]
    public async Task Password_change_sends_a_notice_in_the_app_and_by_email()
    {
        var (client, user, _) = await app.ReadyUserAsync("Employee"); // ReadyUser changes the starting password

        await app.Emails.WaitForAsync(user.Email, e => e.Subject.Contains("password was changed"));
        var list = await (await client.GetAsync("/api/v1/notifications")).ReadAsync<PagedResult<NotificationDto>>();
        Assert.Contains(list.Items, n => n.Title == "Your password was changed" && !n.IsRead);
    }

    [Fact]
    public async Task New_user_gets_a_welcome_notification_and_optional_welcome_email()
    {
        var admin = await app.AdminAsync();
        var email = Scenario.NewEmail("welcome");
        var res = await admin.PostJsonAsync("/api/v1/users", new { fullName = "Welcome Person", email, roles = new[] { "Employee" }, sendEmail = true });
        var created = await res.ReadAsync<TempPasswordResponse>();
        Assert.True(created.Emailed);

        var mail = await app.Emails.WaitForAsync(email, e => e.Subject == "Your Aakam HRMS account");
        Assert.Contains(created.TemporaryPassword, mail.Text);
        Assert.Contains("http://hrms.test/login", mail.Text);

        var client = app.CreateClient();
        var login = await client.LoginAsync(email, created.TemporaryPassword);
        // Until the starting password is changed only the sign-in endpoints work, notifications included
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.WithToken(login.AccessToken).GetAsync("/api/v1/notifications")).StatusCode);
    }

    [Fact]
    public async Task Locked_account_alerts_user_administrators()
    {
        var admin = await app.AdminAsync();
        var before = (await (await admin.GetAsync("/api/v1/notifications/unread-count")).ReadAsync<UnreadCount>()).Count;

        var (_, user, _) = await app.ReadyUserAsync("Employee");
        var client = app.CreateClient();
        for (var i = 0; i < 5; i++) await client.RawLoginAsync(user.Email, "Wrong@Pass1");

        var after = (await (await admin.GetAsync("/api/v1/notifications/unread-count")).ReadAsync<UnreadCount>()).Count;
        Assert.Equal(before + 1, after);
        var list = await (await admin.GetAsync("/api/v1/notifications?unreadOnly=true")).ReadAsync<PagedResult<NotificationDto>>();
        Assert.Contains(list.Items, n => n.Title == "Account locked: Test Person" && n.Link == "/admin/users");
    }

    [Fact]
    public async Task Notifications_can_be_marked_read_and_are_private()
    {
        var (client, _, _) = await app.ReadyUserAsync("Employee");
        var (other, _, _) = await app.ReadyUserAsync("Employee");
        var mine = (await (await client.GetAsync("/api/v1/notifications")).ReadAsync<PagedResult<NotificationDto>>()).Items;
        Assert.NotEmpty(mine);

        // Someone else cannot mark my notification as read
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostJsonAsync($"/api/v1/notifications/{mine[0].Id}/read")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostJsonAsync($"/api/v1/notifications/{mine[0].Id}/read")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostJsonAsync("/api/v1/notifications/read-all")).StatusCode);
        var unread = await (await client.GetAsync("/api/v1/notifications/unread-count")).ReadAsync<UnreadCount>();
        Assert.Equal(0, unread.Count);
    }

    [Fact]
    public async Task Sent_emails_are_logged_without_their_text()
    {
        var (_, user, _) = await app.ReadyUserAsync("Employee");
        await RequestResetAsync(user.Email);

        await using var conn = new NpgsqlConnection(app.ConnectionString);
        await conn.OpenAsync();
        // The background sender records the result just after sending; wait up to 3 seconds for it
        string? status = null;
        for (var i = 0; i < 30 && status != "sent"; i++)
        {
            await using var cmd = new NpgsqlCommand(
                "select status from email_log where to_address = @to and kind = 'password_reset' order by id desc limit 1", conn);
            cmd.Parameters.AddWithValue("to", user.Email);
            status = (string?)await cmd.ExecuteScalarAsync();
            if (status != "sent") await Task.Delay(100);
        }
        Assert.Equal("sent", status);

        // The table has no column for the message text, so reset links are never stored
        await using var cols = new NpgsqlCommand(
            "select string_agg(column_name, ',') from information_schema.columns where table_name = 'email_log'", conn);
        var columns = (string)(await cols.ExecuteScalarAsync())!;
        Assert.DoesNotContain("body", columns);
        Assert.DoesNotContain("html", columns);
    }
}
