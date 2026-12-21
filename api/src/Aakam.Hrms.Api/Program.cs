using System.IdentityModel.Tokens.Jwt;
using System.Threading.RateLimiting;
using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using Aakam.Hrms.Api.Endpoints;
using Aakam.Hrms.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// Machine-specific settings (database password etc.), never committed
if (builder.Environment.IsDevelopment())
{
    builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);
}

// Standard error format (RFC 7807 problem details) for every failed request
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHttpContextAccessor();

// Database
builder.Services.AddDbContext<AppDbContext>(o => o
    .UseNpgsql(builder.Configuration.GetConnectionString("Default")
        ?? throw new InvalidOperationException("ConnectionStrings:Default is not set."))
    .UseSnakeCaseNamingConvention());

// Users, roles, password rules and lockout (FR-AUTH-002, 003, 007)
builder.Services
    .AddIdentityCore<AppUser>(o =>
    {
        o.Password.RequiredLength = 8;
        o.Password.RequireUppercase = true;
        o.Password.RequireLowercase = true;
        o.Password.RequireDigit = true;
        o.Password.RequireNonAlphanumeric = true;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.Lockout.AllowedForNewUsers = true;
        o.User.RequireUniqueEmail = true;
    })
    .AddRoles<AppRole>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders()
    .AddPasswordValidator<PasswordHistoryValidator>();

// Sign-in tokens
var jwt = builder.Configuration.GetSection(JwtOptions.Section).Get<JwtOptions>() ?? new JwtOptions();
builder.Services.AddSingleton(jwt);
builder.Services.AddSingleton<TokenService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<PermissionService>();
builder.Services.AddScoped<CurrentUser>();

JwtSecurityTokenHandler.DefaultMapInboundClaims = false;
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = jwt.GetKey(),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            RoleClaimType = System.Security.Claims.ClaimTypes.Role,
            NameClaimType = JwtRegisteredClaimNames.Name,
        };
        o.Events = new JwtBearerEvents
        {
            // Reject tokens of users who were deactivated or changed their password since the token was issued
            OnTokenValidated = async ctx =>
            {
                var users = ctx.HttpContext.RequestServices.GetRequiredService<UserManager<AppUser>>();
                var user = await users.FindByIdAsync(ctx.Principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value ?? "");
                var stamp = ctx.Principal?.FindFirst("stamp")?.Value;
                if (user is null || !user.IsActive || user.SecurityStamp != stamp)
                {
                    ctx.Fail("Session is no longer valid.");
                    return;
                }
                // Until the starting password is replaced, only the sign-in endpoints are reachable (FR-AUTH-012)
                if (user.MustChangePassword && !ctx.HttpContext.Request.Path.StartsWithSegments("/api/v1/auth"))
                    ctx.Fail("Password change required.");
            },
        };
    });
// One policy per permission, e.g. RequireAuthorization("users.manage") (FR-RBAC-001)
builder.Services.AddAuthorization(o =>
{
    foreach (var (key, _, _) in Permissions.All)
        o.AddPolicy(key, p => p.RequireAuthenticatedUser().RequireClaim(Permissions.ClaimType, key));
});

// Slow down password guessing (NFR-05)
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(AuthEndpoints.LoginRateLimit, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

// Allow the web app (dev server and deployed site) to call the API
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
    options.AddDefaultPolicy(policy => policy
        .WithOrigins(allowedOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()));

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi(); // /openapi/v1.json
}
else
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

var v1 = app.MapGroup("/api/v1");
v1.MapHealthEndpoints();
v1.MapAuthEndpoints();
v1.MapUserEndpoints();
v1.MapRoleEndpoints();
v1.MapAuditEndpoints();

// Apply database migrations and first-run data
if (app.Configuration.GetValue("Database:MigrateAndSeedOnStartup", app.Environment.IsDevelopment()))
{
    using var scope = app.Services.CreateScope();
    await Seeder.SeedAsync(scope.ServiceProvider, app.Configuration, app.Logger);
}

app.Run();
