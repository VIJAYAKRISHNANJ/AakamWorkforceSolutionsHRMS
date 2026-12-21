namespace Aakam.Hrms.Api.Domain;

/// <summary>
/// Delivery record of one email (FR-NTF-007). The message body is deliberately not stored:
/// it can contain password-reset links.
/// </summary>
public class EmailLog
{
    public long Id { get; set; }
    public Guid? TenantId { get; set; }
    public required string ToAddress { get; set; }
    public required string Subject { get; set; }
    /// <summary>e.g. password_reset, welcome, password_changed</summary>
    public required string Kind { get; set; }
    public string Status { get; set; } = EmailStatus.Queued;
    public int Attempts { get; set; }
    public string? Error { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? SentAtUtc { get; set; }
}

public static class EmailStatus
{
    public const string Queued = "queued";
    public const string Sent = "sent";
    public const string Failed = "failed";
}

/// <summary>An in-app notification shown under the bell (FR-NTF-001).</summary>
public class Notification
{
    public long Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public required string Title { get; set; }
    public string? Body { get; set; }
    /// <summary>Path inside the app to open, e.g. /admin/users</summary>
    public string? Link { get; set; }
    /// <summary>e.g. security, account, approval</summary>
    public required string Kind { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ReadAtUtc { get; set; }
}
