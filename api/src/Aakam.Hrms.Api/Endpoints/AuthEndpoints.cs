namespace Aakam.Hrms.Api.Endpoints;

public record LoginRequest(string Username, string Password);

public static class AuthEndpoints
{
    public static RouteGroupBuilder MapAuthEndpoints(this RouteGroupBuilder group)
    {
        var auth = group.MapGroup("/auth").WithTags("Auth");

        // Real sign-in (password hashing, MFA, lockout, JWT) is built in Phase 2 (FR-AUTH-001 to 014).
        auth.MapPost("/login", (LoginRequest request) =>
            Results.Problem(
                title: "Not available yet",
                detail: "Sign-in is delivered in Phase 2 of the build plan.",
                statusCode: StatusCodes.Status501NotImplemented))
        .WithName("Login");

        return group;
    }
}
