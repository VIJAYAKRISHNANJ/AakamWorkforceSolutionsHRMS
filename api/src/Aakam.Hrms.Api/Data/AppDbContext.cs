using Aakam.Hrms.Api.Domain;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, AppRole, Guid>(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<LoginHistory> LoginHistory => Set<LoginHistory>();
    public DbSet<PasswordHistory> PasswordHistory => Set<PasswordHistory>();
    public DbSet<EmailLog> EmailLogs => Set<EmailLog>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<CompanyProfile> CompanyProfiles => Set<CompanyProfile>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Designation> Designations => Set<Designation>();
    public DbSet<Holiday> Holidays => Set<Holiday>();
    public DbSet<SeededPermission> SeededPermissions => Set<SeededPermission>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // Identity tables get plain names: users, roles, user_roles ...
        b.Entity<AppUser>().ToTable("users");
        b.Entity<AppRole>().ToTable("roles");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserRole<Guid>>().ToTable("user_roles");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserClaim<Guid>>().ToTable("user_claims");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserLogin<Guid>>().ToTable("user_logins");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserToken<Guid>>().ToTable("user_tokens");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityRoleClaim<Guid>>().ToTable("role_claims");

        b.Entity<Tenant>(e =>
        {
            e.Property(t => t.Code).HasMaxLength(32);
            e.Property(t => t.Name).HasMaxLength(200);
            e.HasIndex(t => t.Code).IsUnique();
        });

        b.Entity<AppUser>(e =>
        {
            e.Property(u => u.FullName).HasMaxLength(200);
            e.HasOne(u => u.Tenant).WithMany().HasForeignKey(u => u.TenantId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(u => u.TenantId);
        });

        b.Entity<AppRole>(e => e.Property(r => r.Description).HasMaxLength(300));

        b.Entity<AuditLog>(e =>
        {
            e.ToTable("audit_logs");
            e.Property(a => a.Action).HasMaxLength(100);
            e.Property(a => a.Entity).HasMaxLength(100);
            e.Property(a => a.EntityId).HasMaxLength(100);
            e.Property(a => a.UserName).HasMaxLength(256);
            e.Property(a => a.Details).HasColumnType("jsonb");
            e.Property(a => a.IpAddress).HasMaxLength(64);
            e.Property(a => a.UserAgent).HasMaxLength(512);
            e.Property(a => a.RequestId).HasMaxLength(128);
            e.HasIndex(a => new { a.TenantId, a.OccurredAtUtc });
            e.HasIndex(a => new { a.Entity, a.EntityId });
        });

        b.Entity<LoginHistory>(e =>
        {
            e.ToTable("login_history");
            e.Property(l => l.UserNameAttempted).HasMaxLength(256);
            e.Property(l => l.FailureReason).HasMaxLength(100);
            e.Property(l => l.IpAddress).HasMaxLength(64);
            e.Property(l => l.UserAgent).HasMaxLength(512);
            e.HasIndex(l => new { l.UserId, l.OccurredAtUtc });
            e.HasIndex(l => new { l.TenantId, l.OccurredAtUtc });
        });

        b.Entity<PasswordHistory>(e =>
        {
            e.ToTable("password_history");
            e.HasIndex(p => new { p.UserId, p.CreatedAtUtc });
            e.HasOne<AppUser>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<EmailLog>(e =>
        {
            e.ToTable("email_log");
            e.Property(x => x.ToAddress).HasMaxLength(256);
            e.Property(x => x.Subject).HasMaxLength(300);
            e.Property(x => x.Kind).HasMaxLength(50);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.Error).HasMaxLength(500);
            e.HasIndex(x => new { x.TenantId, x.CreatedAtUtc });
        });

        b.Entity<Notification>(e =>
        {
            e.ToTable("notifications");
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Body).HasMaxLength(1000);
            e.Property(x => x.Link).HasMaxLength(300);
            e.Property(x => x.Kind).HasMaxLength(50);
            e.HasIndex(x => new { x.UserId, x.ReadAtUtc, x.Id });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<CompanyProfile>(e =>
        {
            e.ToTable("company_profiles");
            e.HasIndex(x => x.TenantId).IsUnique();
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.LegalName).HasMaxLength(200);
            e.Property(x => x.DisplayName).HasMaxLength(100);
            e.Property(x => x.AddressLine1).HasMaxLength(200);
            e.Property(x => x.AddressLine2).HasMaxLength(200);
            e.Property(x => x.City).HasMaxLength(100);
            e.Property(x => x.State).HasMaxLength(100);
            e.Property(x => x.Pincode).HasMaxLength(10);
            e.Property(x => x.Country).HasMaxLength(100);
            e.Property(x => x.Phone).HasMaxLength(30);
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.Website).HasMaxLength(200);
            e.Property(x => x.Pan).HasMaxLength(10);
            e.Property(x => x.Tan).HasMaxLength(10);
            e.Property(x => x.Gstin).HasMaxLength(15);
            e.Property(x => x.PfRegistrationNo).HasMaxLength(30);
            e.Property(x => x.EsiRegistrationNo).HasMaxLength(30);
        });

        b.Entity<Department>(e =>
        {
            e.ToTable("departments");
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Description).HasMaxLength(500);
            e.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Designation>(e =>
        {
            e.ToTable("designations");
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Description).HasMaxLength(500);
            e.HasIndex(x => new { x.TenantId, x.Name });
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Holiday>(e =>
        {
            e.ToTable("holidays");
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Type).HasMaxLength(20);
            e.HasIndex(x => new { x.TenantId, x.Date }).IsUnique();
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SeededPermission>(e =>
        {
            e.ToTable("seeded_permissions");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(100);
        });
    }
}
