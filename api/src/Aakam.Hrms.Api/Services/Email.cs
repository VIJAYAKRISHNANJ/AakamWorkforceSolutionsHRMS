using System.Net;
using System.Threading.Channels;
using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Aakam.Hrms.Api.Services;

/// <summary>
/// "Email" settings. Mode "Log" (default) writes emails to the API log instead of sending them, for development
/// and until an email account is chosen. Mode "Smtp" sends through a real mail server, e.g. Gmail:
/// Host smtp.gmail.com, Port 587, Username the Gmail address, Password a Google "app password".
/// </summary>
public class EmailOptions
{
    public const string Section = "Email";
    public string Mode { get; set; } = "Log";
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string FromAddress { get; set; } = "no-reply@aakam.local";
    public string FromName { get; set; } = "Aakam HRMS";
    public bool IsSmtp => Mode.Equals("Smtp", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Address people use to open the app; links in emails start with it.</summary>
public class AppOptions
{
    public const string Section = "App";
    public string PublicUrl { get; set; } = "http://localhost:5173";
}

public record OutgoingEmail(long LogId, string To, string Subject, string Html, string Text);

public interface IEmailTransport
{
    Task SendAsync(OutgoingEmail email, CancellationToken ct);
}

/// <summary>Development: prints the email (including links) to the API log instead of sending it.</summary>
public class LogEmailTransport(ILogger<LogEmailTransport> log) : IEmailTransport
{
    public Task SendAsync(OutgoingEmail email, CancellationToken ct)
    {
        log.LogInformation("EMAIL (not sent, Email:Mode=Log)\n  To: {To}\n  Subject: {Subject}\n{Text}", email.To, email.Subject, email.Text);
        return Task.CompletedTask;
    }
}

public class SmtpEmailTransport(EmailOptions options) : IEmailTransport
{
    public async Task SendAsync(OutgoingEmail email, CancellationToken ct)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(options.FromName, options.FromAddress));
        message.To.Add(MailboxAddress.Parse(email.To));
        message.Subject = email.Subject;
        message.Body = new BodyBuilder { HtmlBody = email.Html, TextBody = email.Text }.ToMessageBody();

        using var client = new SmtpClient();
        await client.ConnectAsync(options.Host, options.Port, options.Port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls, ct);
        if (!string.IsNullOrEmpty(options.Username)) await client.AuthenticateAsync(options.Username, options.Password, ct);
        await client.SendAsync(new MailKit.SendRequest(message), ct);
        await client.DisconnectAsync(true, ct);
    }
}

/// <summary>
/// Queues emails for the background sender, so a request never waits on (or fails because of) the mail server,
/// and "forgot password" takes the same time whether or not the account exists.
/// </summary>
public class EmailQueue(AppDbContext db, EmailChannel channel)
{
    /// <summary>Records the email and queues it. Call SaveChanges first or after; the send happens once saved.</summary>
    public async Task EnqueueAsync(string to, EmailContent content, string kind, Guid? tenantId)
    {
        var log = new EmailLog { ToAddress = to, Subject = content.Subject, Kind = kind, TenantId = tenantId };
        db.EmailLogs.Add(log);
        await db.SaveChangesAsync();
        await channel.Writer.WriteAsync(new OutgoingEmail(log.Id, to, content.Subject, content.Html, content.Text));
    }
}

/// <summary>The in-memory queue between requests and the background sender (one per running app).</summary>
public class EmailChannel
{
    private readonly Channel<OutgoingEmail> _channel = Channel.CreateUnbounded<OutgoingEmail>();
    public ChannelWriter<OutgoingEmail> Writer => _channel.Writer;
    public ChannelReader<OutgoingEmail> Reader => _channel.Reader;
}

/// <summary>Sends queued emails one by one, retrying up to 3 times, and records the result.</summary>
public class EmailSenderService(IServiceScopeFactory scopes, IEmailTransport transport, EmailChannel channel,
    ILogger<EmailSenderService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var email in channel.Reader.ReadAllAsync(stoppingToken))
        {
            string? error = null;
            var attempts = 0;
            for (; attempts < 3; attempts++)
            {
                try
                {
                    await transport.SendAsync(email, stoppingToken);
                    error = null;
                    break;
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    error = e.Message;
                    log.LogWarning(e, "Sending email {Id} failed (attempt {Attempt})", email.LogId, attempts + 1);
                    await Task.Delay(TimeSpan.FromSeconds(2 * (attempts + 1)), stoppingToken);
                }
            }

            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var row = await db.EmailLogs.FindAsync([email.LogId], stoppingToken);
            if (row is null) continue;
            row.Attempts = Math.Min(attempts + 1, 3);
            row.Status = error is null ? EmailStatus.Sent : EmailStatus.Failed;
            row.SentAtUtc = error is null ? DateTime.UtcNow : null;
            row.Error = error is null ? null : (error.Length > 500 ? error[..500] : error);
            await db.SaveChangesAsync(stoppingToken);
        }
    }
}

public record EmailContent(string Subject, string Html, string Text);

/// <summary>Email texts in the Aakam style (FR-NTF-005).</summary>
public static class EmailTemplates
{
    private static string Layout(string heading, string bodyHtml) => $"""
        <div style="font-family:Segoe UI,Arial,sans-serif;background:#f8fafc;padding:24px">
          <div style="max-width:520px;margin:0 auto;background:#fff;border-radius:12px;overflow:hidden;border:1px solid #e2e8f0">
            <div style="background:linear-gradient(135deg,#1f5bff,#7b1fe0);color:#fff;padding:20px 24px">
              <div style="font-size:18px;font-weight:700">Aakam HRMS</div>
            </div>
            <div style="padding:24px;color:#0f172a;font-size:14px;line-height:1.6">
              <h2 style="margin:0 0 12px;font-size:20px">{WebUtility.HtmlEncode(heading)}</h2>
              {bodyHtml}
            </div>
            <div style="padding:12px 24px;color:#64748b;font-size:12px;border-top:1px solid #e2e8f0">
              This is an automatic message from Aakam HRMS. If you did not expect it, tell your administrator.
            </div>
          </div>
        </div>
        """;

    private static string Button(string url, string label) =>
        $"""<p><a href="{WebUtility.HtmlEncode(url)}" style="display:inline-block;background:#1f5bff;color:#fff;padding:10px 18px;border-radius:8px;text-decoration:none;font-weight:600">{WebUtility.HtmlEncode(label)}</a></p>""";

    public static EmailContent PasswordReset(string name, string link, int minutes) => new(
        "Reset your Aakam HRMS password",
        Layout("Reset your password", $"""
            <p>Hello {WebUtility.HtmlEncode(name)},</p>
            <p>Someone asked to reset the password for your Aakam HRMS account. Use the button below within {minutes} minutes.</p>
            {Button(link, "Choose a new password")}
            <p style="color:#64748b">If you did not ask for this, ignore this email: your password stays the same.</p>
            """),
        $"Hello {name},\n\nReset your Aakam HRMS password within {minutes} minutes:\n{link}\n\nIf you did not ask for this, ignore this email.");

    public static EmailContent Welcome(string name, string email, string tempPassword, string signInUrl) => new(
        "Your Aakam HRMS account",
        Layout("Welcome to Aakam HRMS", $"""
            <p>Hello {WebUtility.HtmlEncode(name)},</p>
            <p>An account has been created for you.</p>
            <p>Email: <strong>{WebUtility.HtmlEncode(email)}</strong><br>Temporary password: <strong style="font-family:Consolas,monospace">{WebUtility.HtmlEncode(tempPassword)}</strong></p>
            <p>You will choose your own password when you first sign in.</p>
            {Button(signInUrl, "Sign in")}
            """),
        $"Hello {name},\n\nAn Aakam HRMS account has been created for you.\nEmail: {email}\nTemporary password: {tempPassword}\n\nSign in at {signInUrl} and choose your own password.");

    public static EmailContent PasswordResetByAdmin(string name, string tempPassword, string signInUrl) => new(
        "Your Aakam HRMS password was reset",
        Layout("Your password was reset", $"""
            <p>Hello {WebUtility.HtmlEncode(name)},</p>
            <p>Your administrator reset your Aakam HRMS password.</p>
            <p>Temporary password: <strong style="font-family:Consolas,monospace">{WebUtility.HtmlEncode(tempPassword)}</strong></p>
            <p>You will choose your own password when you next sign in.</p>
            {Button(signInUrl, "Sign in")}
            """),
        $"Hello {name},\n\nYour administrator reset your Aakam HRMS password.\nTemporary password: {tempPassword}\n\nSign in at {signInUrl} and choose your own password.");

    public static EmailContent PasswordChanged(string name, string when) => new(
        "Your Aakam HRMS password was changed",
        Layout("Password changed", $"""
            <p>Hello {WebUtility.HtmlEncode(name)},</p>
            <p>The password for your Aakam HRMS account was changed on {WebUtility.HtmlEncode(when)}.</p>
            <p style="color:#64748b">If this was not you, contact your administrator straight away.</p>
            """),
        $"Hello {name},\n\nYour Aakam HRMS password was changed on {when}. If this was not you, contact your administrator straight away.");
}
