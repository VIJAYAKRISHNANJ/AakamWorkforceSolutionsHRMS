using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Endpoints;

public record NotificationDto(long Id, string Kind, string Title, string? Body, string? Link, DateTime CreatedAtUtc, bool IsRead);
public record UnreadCount(int Count);

/// <summary>The signed-in user's own notifications (bell and Notifications page).</summary>
public static class NotificationEndpoints
{
    public static RouteGroupBuilder MapNotificationEndpoints(this RouteGroupBuilder group)
    {
        var g = group.MapGroup("/notifications").WithTags("Notifications").RequireAuthorization();
        g.MapGet("/", List);
        g.MapGet("/unread-count", Count);
        g.MapPost("/{id:long}/read", MarkRead);
        g.MapPost("/read-all", MarkAllRead);
        return group;
    }

    private static async Task<IResult> List(AppDbContext db, CurrentUser me, bool? unreadOnly, int? page, int? pageSize)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var q = db.Notifications.Where(n => n.UserId == me.Id);
        if (unreadOnly == true) q = q.Where(n => n.ReadAtUtc == null);
        var total = await q.CountAsync();
        var items = await q.OrderByDescending(n => n.Id).Skip((p - 1) * size).Take(size)
            .Select(n => new NotificationDto(n.Id, n.Kind, n.Title, n.Body, n.Link, n.CreatedAtUtc, n.ReadAtUtc != null))
            .ToListAsync();
        return Results.Ok(new PagedResult<NotificationDto>(items, total, p, size));
    }

    private static async Task<IResult> Count(AppDbContext db, CurrentUser me) =>
        Results.Ok(new UnreadCount(await db.Notifications.CountAsync(n => n.UserId == me.Id && n.ReadAtUtc == null)));

    private static async Task<IResult> MarkRead(long id, AppDbContext db, CurrentUser me)
    {
        var n = await db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == me.Id);
        if (n is null) return Results.Problem(statusCode: 404, title: "Not found");
        n.ReadAtUtc ??= DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> MarkAllRead(AppDbContext db, CurrentUser me)
    {
        await db.Notifications.Where(n => n.UserId == me.Id && n.ReadAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAtUtc, DateTime.UtcNow));
        return Results.NoContent();
    }
}
