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
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<EmployeeDocument> EmployeeDocuments => Set<EmployeeDocument>();
    public DbSet<EmployeeDocumentContent> EmployeeDocumentContents => Set<EmployeeDocumentContent>();
    public DbSet<AttendanceSettings> AttendanceSettings => Set<AttendanceSettings>();
    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();
    public DbSet<AttendanceCorrection> AttendanceCorrections => Set<AttendanceCorrection>();
    public DbSet<AttendanceMonthLock> AttendanceMonthLocks => Set<AttendanceMonthLock>();
    public DbSet<LeaveType> LeaveTypes => Set<LeaveType>();
    public DbSet<LeaveAllocation> LeaveAllocations => Set<LeaveAllocation>();
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();
    public DbSet<PayrollSettings> PayrollSettings => Set<PayrollSettings>();
    public DbSet<SalaryStructure> SalaryStructures => Set<SalaryStructure>();
    public DbSet<PayrollRun> PayrollRuns => Set<PayrollRun>();
    public DbSet<Payslip> Payslips => Set<Payslip>();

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

        b.Entity<Employee>(e =>
        {
            e.ToTable("employees");
            e.Ignore(x => x.FullName);
            e.Property(x => x.EmployeeCode).HasMaxLength(20);
            e.Property(x => x.FirstName).HasMaxLength(100);
            e.Property(x => x.LastName).HasMaxLength(100);
            e.Property(x => x.Gender).HasMaxLength(20);
            e.Property(x => x.MaritalStatus).HasMaxLength(20);
            e.Property(x => x.BloodGroup).HasMaxLength(5);
            e.Property(x => x.WorkEmail).HasMaxLength(256);
            e.Property(x => x.PersonalEmail).HasMaxLength(256);
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.AlternatePhone).HasMaxLength(20);
            e.Property(x => x.CurrentAddress).HasMaxLength(500);
            e.Property(x => x.PermanentAddress).HasMaxLength(500);
            e.Property(x => x.EmploymentType).HasMaxLength(20);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.WorkLocation).HasMaxLength(100);
            e.Property(x => x.BankName).HasMaxLength(100);
            e.Property(x => x.BankAccountNumber).HasMaxLength(20);
            e.Property(x => x.BankIfsc).HasMaxLength(11);
            e.Property(x => x.Pan).HasMaxLength(10);
            e.Property(x => x.Uan).HasMaxLength(12);
            e.Property(x => x.EsiNumber).HasMaxLength(17);
            e.Property(x => x.EmergencyContactName).HasMaxLength(100);
            e.Property(x => x.EmergencyContactRelation).HasMaxLength(50);
            e.Property(x => x.EmergencyContactPhone).HasMaxLength(20);
            e.HasIndex(x => new { x.TenantId, x.EmployeeCode }).IsUnique();
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Designation).WithMany().HasForeignKey(x => x.DesignationId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Manager).WithMany().HasForeignKey(x => x.ManagerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<EmployeeDocument>(e =>
        {
            e.ToTable("employee_documents");
            e.Property(x => x.Category).HasMaxLength(50);
            e.Property(x => x.FileName).HasMaxLength(200);
            e.Property(x => x.ContentType).HasMaxLength(100);
            e.Property(x => x.Note).HasMaxLength(300);
            e.HasIndex(x => new { x.EmployeeId, x.UploadedAtUtc });
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<EmployeeDocumentContent>(e =>
        {
            e.ToTable("employee_document_contents");
            e.HasKey(x => x.DocumentId);
            e.HasOne<EmployeeDocument>().WithOne().HasForeignKey<EmployeeDocumentContent>(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AttendanceSettings>(e =>
        {
            e.ToTable("attendance_settings");
            e.HasKey(x => x.TenantId);
            e.Property(x => x.WeeklyOffDays).HasMaxLength(100);
            e.Property(x => x.OffSaturdays).HasMaxLength(20);
            e.Property(x => x.TimeZoneId).HasMaxLength(64);
            e.HasOne<Tenant>().WithOne().HasForeignKey<AttendanceSettings>(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AttendanceRecord>(e =>
        {
            e.ToTable("attendance_records");
            e.HasIndex(x => new { x.EmployeeId, x.Date }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.Date });
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AttendanceCorrection>(e =>
        {
            e.ToTable("attendance_corrections");
            e.Property(x => x.Reason).HasMaxLength(500);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.DecisionNote).HasMaxLength(500);
            e.HasIndex(x => new { x.TenantId, x.Status });
            e.HasIndex(x => new { x.EmployeeId, x.Date });
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AttendanceMonthLock>(e =>
        {
            e.ToTable("attendance_month_locks");
            e.HasKey(x => new { x.TenantId, x.Year, x.Month });
        });

        b.Entity<LeaveType>(e =>
        {
            e.ToTable("leave_types");
            e.Property(x => x.Code).HasMaxLength(10);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.AnnualQuota).HasPrecision(5, 1);
            e.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<LeaveAllocation>(e =>
        {
            e.ToTable("leave_allocations");
            e.Property(x => x.Days).HasPrecision(5, 1);
            e.Property(x => x.Note).HasMaxLength(300);
            e.HasIndex(x => new { x.EmployeeId, x.LeaveTypeId, x.Year }).IsUnique();
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<LeaveType>().WithMany().HasForeignKey(x => x.LeaveTypeId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<LeaveRequest>(e =>
        {
            e.ToTable("leave_requests");
            e.Property(x => x.Days).HasPrecision(5, 1);
            e.Property(x => x.Reason).HasMaxLength(500);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.DecisionNote).HasMaxLength(500);
            e.HasIndex(x => new { x.TenantId, x.Status });
            e.HasIndex(x => new { x.EmployeeId, x.FromDate });
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.LeaveType).WithMany().HasForeignKey(x => x.LeaveTypeId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<PayrollSettings>(e =>
        {
            e.ToTable("payroll_settings");
            e.HasKey(x => x.TenantId);
            e.Property(x => x.PfEmployeeRate).HasPrecision(5, 2);
            e.Property(x => x.PfEmployerRate).HasPrecision(5, 2);
            e.Property(x => x.EsiEmployeeRate).HasPrecision(5, 2);
            e.Property(x => x.EsiEmployerRate).HasPrecision(5, 2);
            e.Property(x => x.PfWageCeiling).HasPrecision(12, 2);
            e.Property(x => x.EsiWageLimit).HasPrecision(12, 2);
            e.Property(x => x.ProfessionalTaxSlabs).HasMaxLength(300);
            e.HasOne<Tenant>().WithOne().HasForeignKey<PayrollSettings>(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<SalaryStructure>(e =>
        {
            e.ToTable("salary_structures");
            e.Ignore(x => x.MonthlyGross);
            foreach (var p in new[] { nameof(SalaryStructure.Basic), nameof(SalaryStructure.Hra), nameof(SalaryStructure.SpecialAllowance),
                         nameof(SalaryStructure.OtherAllowance), nameof(SalaryStructure.MonthlyTds) })
                e.Property(p).HasPrecision(12, 2);
            e.Property(x => x.Note).HasMaxLength(300);
            e.HasIndex(x => new { x.EmployeeId, x.EffectiveFrom }).IsUnique();
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PayrollRun>(e =>
        {
            e.ToTable("payroll_runs");
            e.Property(x => x.Status).HasMaxLength(20);
            e.HasIndex(x => new { x.TenantId, x.Year, x.Month }).IsUnique();
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Payslip>(e =>
        {
            e.ToTable("payslips");
            foreach (var p in typeof(Payslip).GetProperties().Where(p => p.PropertyType == typeof(decimal)))
                e.Property(p.Name).HasPrecision(12, 2);
            e.Property(x => x.EmployeeCode).HasMaxLength(20);
            e.Property(x => x.EmployeeName).HasMaxLength(200);
            e.Property(x => x.Designation).HasMaxLength(100);
            e.Property(x => x.Department).HasMaxLength(100);
            e.Property(x => x.Pan).HasMaxLength(10);
            e.Property(x => x.Uan).HasMaxLength(12);
            e.Property(x => x.EsiNumber).HasMaxLength(17);
            e.Property(x => x.BankName).HasMaxLength(100);
            e.Property(x => x.BankAccountNumber).HasMaxLength(20);
            e.Property(x => x.Note).HasMaxLength(300);
            e.HasIndex(x => new { x.RunId, x.EmployeeId }).IsUnique();
            e.HasIndex(x => x.EmployeeId);
            e.HasOne<PayrollRun>().WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
