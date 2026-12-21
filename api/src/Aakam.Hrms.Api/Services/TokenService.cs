using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Aakam.Hrms.Api.Domain;
using Microsoft.IdentityModel.Tokens;

namespace Aakam.Hrms.Api.Services;

public class JwtOptions
{
    public const string Section = "Jwt";
    public string Issuer { get; set; } = "aakam-hrms";
    public string Audience { get; set; } = "aakam-hrms-clients";
    /// <summary>At least 32 bytes. Supplied by local settings or a secret store, never committed.</summary>
    public string SigningKey { get; set; } = "";
    public int AccessTokenMinutes { get; set; } = 30;

    public SymmetricSecurityKey GetKey()
    {
        var bytes = Encoding.UTF8.GetBytes(SigningKey);
        if (bytes.Length < 32)
            throw new InvalidOperationException("Jwt:SigningKey must be at least 32 bytes. Set it in appsettings.Local.json or an environment variable.");
        return new SymmetricSecurityKey(bytes);
    }
}

public record IssuedToken(string AccessToken, DateTime ExpiresAtUtc);

public class TokenService(JwtOptions options)
{
    public const string TenantClaim = "tenant_id";

    public IssuedToken Issue(AppUser user, IEnumerable<string> roles, IEnumerable<string> permissions)
    {
        var expires = DateTime.UtcNow.AddMinutes(options.AccessTokenMinutes);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email ?? ""),
            new(JwtRegisteredClaimNames.Name, user.FullName),
            new(TenantClaim, user.TenantId.ToString()),
            // Changes when the password changes, so old tokens can be rejected
            new("stamp", user.SecurityStamp ?? ""),
        };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        claims.AddRange(permissions.Select(p => new Claim(Permissions.ClaimType, p)));

        var token = new JwtSecurityToken(
            issuer: options.Issuer,
            audience: options.Audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expires,
            signingCredentials: new SigningCredentials(options.GetKey(), SecurityAlgorithms.HmacSha256));

        return new IssuedToken(new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}
