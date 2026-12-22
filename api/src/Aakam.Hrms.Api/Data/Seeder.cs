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

        // Standard leave types for a company that has none yet (HR can rename, change quotas or switch them off)
        if (!await db.LeaveTypes.AnyAsync(t => t.TenantId == tenant.Id))
        {
            db.LeaveTypes.AddRange(LeaveType.Defaults.Select(d => new LeaveType
            {
                TenantId = tenant.Id, Code = d.Code, Name = d.Name, AnnualQuota = d.Quota, IsPaid = d.Paid, AllowHalfDay = d.HalfDay,
            }));
            await db.SaveChangesAsync();
            logger.LogInformation("Seeded {Count} leave types", LeaveType.Defaults.Length);
        }

        // Permissions whose defaults were applied on an earlier start. Admins' later edits to those are kept.
        var seeded = (await db.SeededPermissions.Select(s => s.Key).ToListAsync()).ToHashSet();

        foreach (var (name, description) in Roles.Standard)
        {
            var role = await roles.FindByNameAsync(name);
            if (role is null)
            {
                role = new AppRole { Name = name, Description = description, IsSystem = true };
                var result = await roles.CreateAsync(role);
                if (!result.Succeeded) throw new InvalidOperationException($"Could not create role {name}: {Describe(result)}");
            }

            if (!Permissions.Defaults.TryGetValue(name, out var defaults)) continue;
            var held = await db.RoleClaims.Where(c => c.RoleId == role.Id && c.ClaimType == Permissions.ClaimType)
                .Select(c => c.ClaimValue!).ToListAsync();

            // A role with no permissions yet gets all its defaults; otherwise only permissions new since the last start
            var grant = (held.Count == 0 ? defaults : defaults.Where(p => !seeded.Contains(p))).Except(held).ToList();
            if (grant.Count > 0)
            {
                db.RoleClaims.AddRange(grant.Select(p => new IdentityRoleClaim<Guid>
                {
                    RoleId = role.Id, ClaimType = Permissions.ClaimType, ClaimValue = p,
                }));
                await db.SaveChangesAsync();
            }
        }

        var newKeys = Permissions.All.Select(p => p.Key).Where(k => !seeded.Contains(k)).ToList();
        if (newKeys.Count > 0)
        {
            db.SeededPermissions.AddRange(newKeys.Select(k => new SeededPermission { Key = k }));
            await db.SaveChangesAsync();
        }

        // SuperAdmin always holds every permission, including ones added by later modules
        var super = await roles.FindByNameAsync(Roles.SuperAdmin);
        if (super is not null)
        {
            var held = await db.RoleClaims.Where(c => c.RoleId == super.Id && c.ClaimType == Permissions.ClaimType)
                .Select(c => c.ClaimValue).ToListAsync();
            var missing = Permissions.All.Select(p => p.Key).Except(held!).ToList();
            if (missing.Count > 0)
            {
                db.RoleClaims.AddRange(missing.Select(p => new IdentityRoleClaim<Guid>
                {
                    RoleId = super.Id, ClaimType = Permissions.ClaimType, ClaimValue = p,
                }));
                await db.SaveChangesAsync();
            }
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
