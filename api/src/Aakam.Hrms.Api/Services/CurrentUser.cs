using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Aakam.Hrms.Api.Domain;

namespace Aakam.Hrms.Api.Services;

/// <summary>The signed-in caller, read from the token. Every query is scoped to <see cref="TenantId"/> (FR-RBAC-003).</summary>
public class CurrentUser(IHttpContextAccessor http)
{
    private ClaimsPrincipal Principal => http.HttpContext?.User ?? new ClaimsPrincipal();

    public Guid Id => Guid.TryParse(Principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id) ? id : Guid.Empty;
    public Guid TenantId => Guid.TryParse(Principal.FindFirstValue(TokenService.TenantClaim), out var id) ? id : Guid.Empty;
    public bool IsSuperAdmin => Principal.IsInRole(Roles.SuperAdmin);
    public bool Has(string permission) => Principal.HasClaim(Permissions.ClaimType, permission);
}

public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public static class Paging
{
    public static (int Page, int PageSize) Normalize(int? page, int? pageSize) =>
        (Math.Max(1, page ?? 1), Math.Clamp(pageSize ?? 25, 1, 100));
}
