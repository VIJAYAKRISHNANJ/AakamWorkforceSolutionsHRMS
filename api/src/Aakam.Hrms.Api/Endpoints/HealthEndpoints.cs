namespace Aakam.Hrms.Api.Endpoints;

public static class HealthEndpoints
{
    public static RouteGroupBuilder MapHealthEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/health", () => Results.Ok(new
        {
            status = "ok",
            service = "Aakam HRMS API",
            version = typeof(HealthEndpoints).Assembly.GetName().Version?.ToString() ?? "0.0.0",
            timeUtc = DateTime.UtcNow,
        }))
        .WithName("Health")
        .WithTags("System");

        return group;
    }
}
