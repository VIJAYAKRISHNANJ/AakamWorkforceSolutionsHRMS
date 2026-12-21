using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using Aakam.Hrms.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Endpoints;

public record AuditItem(long Id, DateTime OccurredAtUtc, string? UserName, string Action, string? Entity, string? EntityId,
    string? Details, string? IpAddress);
public record LoginItem(long Id, DateTime OccurredAtUtc, string UserNameAttempted, bool Succeeded, string? FailureReason,
    string? IpAddress, string? UserAgent);

/// <summary>Audit log viewer (FR-AUD-004) and sign-in history (FR-AUTH-009). Read-only.</summary>
public static class AuditEndpoints
{
    public static RouteGroupBuilder MapAuditEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/audit-logs", AuditLogs).WithTags("Audit").RequireAuthorization(Permissions.AuditRead);
        group.MapGet("/login-history", LoginHistory).WithTags("Audit").RequireAuthorization(Permissions.AuditRead);
        return group;
    }

    private static async Task<IResult> AuditLogs(AppDbContext db, CurrentUser me,
        string? search, string? action, DateOnly? from, DateOnly? to, int? page, int? pageSize)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var q = db.AuditLogs.Where(a => a.TenantId == me.TenantId);
        if (!string.IsNullOrWhiteSpace(action)) q = q.Where(a => a.Action.StartsWith(action));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = $"%{search.Trim()}%";
            q = q.Where(a => EF.Functions.ILike(a.UserName!, s) || EF.Functions.ILike(a.Action, s) || EF.Functions.ILike(a.EntityId!, s));
        }
        if (from is { } f) q = q.Where(a => a.OccurredAtUtc >= f.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        if (to is { } t) q = q.Where(a => a.OccurredAtUtc < t.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));

        var total = await q.CountAsync();
        var items = await q.OrderByDescending(a => a.Id).Skip((p - 1) * size).Take(size)
            .Select(a => new AuditItem(a.Id, a.OccurredAtUtc, a.UserName, a.Action, a.Entity, a.EntityId, a.Details, a.IpAddress))
            .ToListAsync();
        return Results.Ok(new PagedResult<AuditItem>(items, total, p, size));
    }

    private static async Task<IResult> LoginHistory(AppDbContext db, CurrentUser me,
        string? search, bool? succeeded, DateOnly? from, DateOnly? to, int? page, int? pageSize)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        // Attempts for unknown usernames have no tenant; only Super Administrators see those
        var q = me.IsSuperAdmin
            ? db.LoginHistory.Where(l => l.TenantId == me.TenantId || l.TenantId == null)
            : db.LoginHistory.Where(l => l.TenantId == me.TenantId);
        if (succeeded is { } ok) q = q.Where(l => l.Succeeded == ok);
        if (!string.IsNullOrWhiteSpace(search)) q = q.Where(l => EF.Functions.ILike(l.UserNameAttempted, $"%{search.Trim()}%"));
        if (from is { } f) q = q.Where(l => l.OccurredAtUtc >= f.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        if (to is { } t) q = q.Where(l => l.OccurredAtUtc < t.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));

        var total = await q.CountAsync();
        var items = await q.OrderByDescending(l => l.Id).Skip((p - 1) * size).Take(size)
            .Select(l => new LoginItem(l.Id, l.OccurredAtUtc, l.UserNameAttempted, l.Succeeded, l.FailureReason, l.IpAddress, l.UserAgent))
            .ToListAsync();
        return Results.Ok(new PagedResult<LoginItem>(items, total, p, size));
    }
}
