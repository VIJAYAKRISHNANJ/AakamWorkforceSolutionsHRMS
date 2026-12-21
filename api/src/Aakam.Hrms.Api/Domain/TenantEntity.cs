namespace Aakam.Hrms.Api.Domain;

/// <summary>
/// Base for every business record. Every row belongs to one tenant (customer) and,
/// where relevant, one company; queries are filtered by these automatically (FR-GEN-001).
/// Records referenced by transactions are deactivated, never hard-deleted (FR-GEN-020).
/// </summary>
public abstract class TenantEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid? CompanyId { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? CreatedBy { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public Guid? UpdatedBy { get; set; }
}
