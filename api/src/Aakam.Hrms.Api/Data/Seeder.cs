using Aakam.Hrms.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Data;

/// <summary>
/// First-run data: the Aakam tenant, the 8 standard roles and one Super Administrator.
/// The admin's email and starting password come from configuration (Seed:AdminEmail, Seed:AdminPassword),
/// and the account must change its password at first sign-in.
/// </summary>
public static class Seeder
{
    public static async Task SeedAsync(IServiceProvider services, IConfiguration config, ILogger logger)
    {
        var db = services.GetRequiredService<AppDbContext>();
        var roles = services.GetRequiredService<RoleManager<AppRole>>();
        var users = services.GetRequiredService<UserManager<AppUser>>();

        await db.Database.MigrateAsync();

        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Code == "AAKAM");
        if (tenant is null)
        {
            tenant = new Tenant { Code = "AAKAM", Name = "Aakam Workforce Solution" };
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            logger.LogInformation("Seeded tenant {Tenant}", tenant.Name);
        }

        foreach (var (name, description) in Roles.Standard)
        {
            if (await roles.RoleExistsAsync(name)) continue;
            var result = await roles.CreateAsync(new AppRole { Name = name, Description = description, IsSystem = true });
            if (!result.Succeeded) throw new InvalidOperationException($"Could not create role {name}: {Describe(result)}");
        }

        var email = config["Seed:AdminEmail"];
        var password = config["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("Seed:AdminEmail / Seed:AdminPassword not set; no admin account seeded.");
            return;
        }

        if (await users.FindByEmailAsync(email) is null)
        {
            var admin = new AppUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = config["Seed:AdminName"] ?? "Super Administrator",
                TenantId = tenant.Id,
                MustChangePassword = true,
            };
            var created = await users.CreateAsync(admin, password);
            if (!created.Succeeded) throw new InvalidOperationException($"Could not create admin: {Describe(created)}");
            await users.AddToRoleAsync(admin, Roles.SuperAdmin);
            logger.LogInformation("Seeded Super Administrator {Email}", email);
        }
    }

    private static string Describe(IdentityResult r) => string.Join("; ", r.Errors.Select(e => e.Description));
}
