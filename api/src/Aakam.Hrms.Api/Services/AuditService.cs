using System.Text.Json;
using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;

namespace Aakam.Hrms.Api.Services;

/// <summary>Writes audit entries and sign-in history with request metadata (FR-AUD-001, FR-AUTH-009).</summary>
public class AuditService(AppDbContext db, IHttpContextAccessor http)
{
    public void Record(string action, AppUser? user = null, string? entity = null, string? entityId = null,
        object? details = null, Guid? tenantId = null)
    {
        var ctx = http.HttpContext;
        db.AuditLogs.Add(new AuditLog
        {
            Action = action,
            TenantId = tenantId ?? user?.TenantId,
            UserId = user?.Id,
            UserName = user?.UserName,
            Entity = entity,
            EntityId = entityId,
            Details = details is null ? null : JsonSerializer.Serialize(details),
            IpAddress = ctx?.Connection.RemoteIpAddress?.ToString(),
            UserAgent = Truncate(ctx?.Request.Headers.UserAgent.ToString(), 512),
            RequestId = ctx?.TraceIdentifier,
        });
    }

    public void RecordLogin(string userNameAttempted, AppUser? user, bool succeeded, string? failureReason = null)
    {
        var ctx = http.HttpContext;
        db.LoginHistory.Add(new LoginHistory
        {
            UserNameAttempted = Truncate(userNameAttempted, 256)!,
            UserId = user?.Id,
            TenantId = user?.TenantId,
            Succeeded = succeeded,
            FailureReason = failureReason,
            IpAddress = ctx?.Connection.RemoteIpAddress?.ToString(),
            UserAgent = Truncate(ctx?.Request.Headers.UserAgent.ToString(), 512),
        });
        Record(succeeded ? "login.success" : "login.failure", user,
            details: succeeded ? null : new { reason = failureReason, attempted = userNameAttempted });
    }

    private static string? Truncate(string? s, int max) =>
        string.IsNullOrEmpty(s) ? s : s.Length <= max ? s : s[..max];
}
