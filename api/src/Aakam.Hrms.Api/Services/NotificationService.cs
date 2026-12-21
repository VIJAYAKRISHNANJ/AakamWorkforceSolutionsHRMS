using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Services;

/// <summary>In-app notifications (FR-NTF-001). Adds rows to the context; the caller saves.</summary>
public class NotificationService(AppDbContext db)
{
    public void Notify(Guid tenantId, Guid userId, string kind, string title, string? body = null, string? link = null) =>
        db.Notifications.Add(new Notification
        {
            TenantId = tenantId, UserId = userId, Kind = kind, Title = title, Body = body, Link = link,
        });

    /// <summary>Notifies every active user in the tenant who holds <paramref name="permission"/>, e.g. all user administrators.</summary>
    public async Task NotifyHoldersAsync(Guid tenantId, string permission, string kind, string title, string? body = null,
        string? link = null, Guid? except = null)
    {
        var userIds = await (from u in db.Users
                             join ur in db.UserRoles on u.Id equals ur.UserId
                             join c in db.RoleClaims on ur.RoleId equals c.RoleId
                             where u.TenantId == tenantId && u.IsActive
                                   && c.ClaimType == Permissions.ClaimType && c.ClaimValue == permission
                             select u.Id).Distinct().ToListAsync();
        foreach (var id in userIds.Where(id => id != except)) Notify(tenantId, id, kind, title, body, link);
    }
}
