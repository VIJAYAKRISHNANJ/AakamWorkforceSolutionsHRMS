using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Services;

public class PermissionService(AppDbContext db)
{
    /// <summary>Union of the permissions of all the user's roles (FR-RBAC-002).</summary>
    public async Task<List<string>> GetForUserAsync(Guid userId) =>
        await (from ur in db.UserRoles
               join c in db.RoleClaims on ur.RoleId equals c.RoleId
               where ur.UserId == userId && c.ClaimType == Permissions.ClaimType && c.ClaimValue != null
               select c.ClaimValue!)
            .Distinct()
            .OrderBy(p => p)
            .ToListAsync();
}
