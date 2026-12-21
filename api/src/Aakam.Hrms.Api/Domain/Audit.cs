namespace Aakam.Hrms.Api.Domain;

/// <summary>
/// One immutable record of a critical action (FR-AUD-001). The table rejects UPDATE and DELETE
/// at database level (FR-AUD-003).
/// </summary>
public class AuditLog
{
    public long Id { get; set; }
    public Guid? TenantId { get; set; }
    public Guid? UserId { get; set; }
    public string? UserName { get; set; }

    /// <summary>e.g. login.success, password.change, role.assign</summary>
    public required string Action { get; set; }
    public string? Entity { get; set; }
    public string? EntityId { get; set; }

    /// <summary>JSON with old/new values or other details.</summary>
    public string? Details { get; set; }

    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public string? RequestId { get; set; }
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Every sign-in attempt, successful or not (FR-AUTH-009).</summary>
public class LoginHistory
{
    public long Id { get; set; }
    public Guid? TenantId { get; set; }
    public Guid? UserId { get; set; }
    public required string UserNameAttempted { get; set; }
    public bool Succeeded { get; set; }
    public string? FailureReason { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
}
