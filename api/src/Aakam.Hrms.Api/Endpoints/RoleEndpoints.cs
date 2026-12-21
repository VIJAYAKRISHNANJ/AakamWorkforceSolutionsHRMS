using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using Aakam.Hrms.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Endpoints;

public record PermissionDto(string Key, string Module, string Label);
public record RoleDto(Guid Id, string Name, string? Description, bool IsSystem, bool Editable, int UserCount, IReadOnlyList<string> Permissions);
public record RolesResponse(IReadOnlyList<RoleDto> Roles, IReadOnlyList<PermissionDto> AllPermissions);
public record SetPermissionsRequest(List<string> Permissions);

/// <summary>Roles and their permissions (FR-RBAC-001, 006).</summary>
public static class RoleEndpoints
{
    public static RouteGroupBuilder MapRoleEndpoints(this RouteGroupBuilder group)
    {
        var g = group.MapGroup("/roles").WithTags("Roles");
        g.MapGet("/", List).RequireAuthorization(Permissions.RolesRead);
        g.MapPut("/{id:guid}/permissions", SetPermissions).RequireAuthorization(Permissions.RolesManage);
        return group;
    }

    private static async Task<IResult> List(AppDbContext db, CurrentUser me)
    {
        var roles = await db.Roles.Where(r => r.TenantId == null || r.TenantId == me.TenantId).ToListAsync();
        var claims = await db.RoleClaims.Where(c => c.ClaimType == Permissions.ClaimType).ToListAsync();
        var counts = await (from ur in db.UserRoles
                            join u in db.Users on ur.UserId equals u.Id
                            where u.TenantId == me.TenantId
                            group ur by ur.RoleId into grp
                            select new { RoleId = grp.Key, Count = grp.Count() }).ToDictionaryAsync(x => x.RoleId, x => x.Count);

        // Standard role order from the FRD, then custom roles by name
        var order = Roles.Standard.Select(s => s.Name).ToList();
        var dtos = roles
            .OrderBy(r => order.IndexOf(r.Name!) is var i && i >= 0 ? i : int.MaxValue).ThenBy(r => r.Name)
            .Select(r => new RoleDto(r.Id, r.Name!, r.Description, r.IsSystem, Editable(r, me),
                counts.GetValueOrDefault(r.Id),
                claims.Where(c => c.RoleId == r.Id).Select(c => c.ClaimValue!).OrderBy(p => p).ToList()))
            .ToList();
        return Results.Ok(new RolesResponse(dtos, Permissions.All.Select(p => new PermissionDto(p.Key, p.Module, p.Label)).ToList()));
    }

    private static async Task<IResult> SetPermissions(Guid id, SetPermissionsRequest req, AppDbContext db, CurrentUser me,
        UserManager<AppUser> users, AuditService audit)
    {
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Id == id && (r.TenantId == null || r.TenantId == me.TenantId));
        if (role is null) return Results.Problem(statusCode: 404, title: "Not found", detail: "That role does not exist.");
        if (!Editable(role, me))
            return Results.Problem(statusCode: 403, title: "Not allowed",
                detail: role.Name == Roles.SuperAdmin
                    ? "The Super Administrator role always has every permission."
                    : "Only a Super Administrator can change the standard roles.");

        var wanted = (req.Permissions ?? []).Distinct().ToList();
        var unknown = wanted.Where(p => !Permissions.IsKnown(p)).ToList();
        if (unknown.Count > 0)
            return Results.Problem(statusCode: 400, title: "Check the details", detail: $"Unknown permission: {string.Join(", ", unknown)}.");

        var current = await db.RoleClaims.Where(c => c.RoleId == role.Id && c.ClaimType == Permissions.ClaimType).ToListAsync();
        var before = current.Select(c => c.ClaimValue!).OrderBy(p => p).ToList();
        db.RoleClaims.RemoveRange(current.Where(c => !wanted.Contains(c.ClaimValue!)));
        db.RoleClaims.AddRange(wanted.Except(before).Select(p => new IdentityRoleClaim<Guid>
        {
            RoleId = role.Id, ClaimType = Permissions.ClaimType, ClaimValue = p,
        }));

        // Permissions are inside sign-in tokens: sign out this tenant's users of the role so the change applies now
        var affected = await (from ur in db.UserRoles join u in db.Users on ur.UserId equals u.Id
                              where ur.RoleId == role.Id && u.TenantId == me.TenantId select u).ToListAsync();
        foreach (var u in affected) u.SecurityStamp = Guid.NewGuid().ToString("N");

        audit.Record("role.permissions", null, "role", role.Id.ToString(),
            new { role = role.Name, before, after = wanted.OrderBy(p => p).ToList() });
        await db.SaveChangesAsync();
        return await List(db, me);
    }

    private static bool Editable(AppRole r, CurrentUser me) =>
        r.Name != Roles.SuperAdmin && (r.TenantId == me.TenantId || (r.TenantId == null && me.IsSuperAdmin));
}
