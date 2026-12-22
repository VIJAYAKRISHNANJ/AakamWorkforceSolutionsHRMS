namespace Aakam.Hrms.Api.Domain;

/// <summary>
/// Fine-grained permissions (FR-RBAC-001). Stored as role claims of type <see cref="ClaimType"/>
/// and copied into the sign-in token. Each later module adds its own permissions here.
/// </summary>
public static class Permissions
{
    public const string ClaimType = "perm";

    public const string UsersRead = "users.read";
    public const string UsersManage = "users.manage";
    public const string RolesRead = "roles.read";
    public const string RolesManage = "roles.manage";
    public const string AuditRead = "audit.read";
    public const string CompanyRead = "company.read";
    public const string CompanyManage = "company.manage";
    public const string EmployeesRead = "employees.read";
    public const string EmployeesManage = "employees.manage";
    public const string AttendanceRead = "attendance.read";
    public const string AttendanceManage = "attendance.manage";
    public const string LeaveRead = "leave.read";
    public const string LeaveManage = "leave.manage";
    public const string PayrollRead = "payroll.read";
    public const string PayrollManage = "payroll.manage";

    public static readonly (string Key, string Module, string Label)[] All =
    [
        (UsersRead, "Users & Roles", "View users"),
        (UsersManage, "Users & Roles", "Create, edit, unlock and reset users"),
        (RolesRead, "Users & Roles", "View roles and permissions"),
        (RolesManage, "Users & Roles", "Change role permissions"),
        (AuditRead, "Audit", "View audit log and sign-in history"),
        (CompanyRead, "Company setup", "View company details and statutory numbers"),
        (CompanyManage, "Company setup", "Edit company details, departments, designations and holidays"),
        (EmployeesRead, "Employees", "View full employee records, including bank and statutory numbers and documents"),
        (EmployeesManage, "Employees", "Add, edit and import employees, manage their documents and sign-in accounts"),
        (AttendanceRead, "Attendance", "View everyone's attendance register and export it"),
        (AttendanceManage, "Attendance", "Set shift rules, approve any correction, edit punches and lock months"),
        (LeaveRead, "Leave", "View everyone's leave requests and balances"),
        (LeaveManage, "Leave", "Set leave types and balances, approve or cancel anyone's leave"),
        (PayrollRead, "Payroll", "View salaries, payroll runs, everyone's payslips and the salary register"),
        (PayrollManage, "Payroll", "Set salaries and statutory rates, run, adjust and finalize payroll"),
    ];

    public static bool IsKnown(string key) => All.Any(p => p.Key == key);

    /// <summary>Default permissions of the standard roles (FRD section 2.2).</summary>
    public static readonly Dictionary<string, string[]> Defaults = new()
    {
        [Roles.SuperAdmin] = All.Select(p => p.Key).ToArray(),
        [Roles.CompanyAdmin] = [UsersRead, UsersManage, RolesRead, AuditRead, CompanyRead, CompanyManage, EmployeesRead, EmployeesManage, AttendanceRead, AttendanceManage, LeaveRead, LeaveManage, PayrollRead, PayrollManage],
        [Roles.HRAdmin] = [UsersRead, CompanyRead, CompanyManage, EmployeesRead, EmployeesManage, AttendanceRead, AttendanceManage, LeaveRead, LeaveManage],
        [Roles.Recruiter] = [],
        [Roles.PayrollAdmin] = [CompanyRead, EmployeesRead, AttendanceRead, LeaveRead, PayrollRead, PayrollManage],
        [Roles.Manager] = [],
        [Roles.Employee] = [],
        [Roles.ClientUser] = [],
    };
}

/// <summary>Previous password hashes, so a user cannot reuse their last 5 passwords (FR-AUTH-002).</summary>
public class PasswordHistory
{
    public long Id { get; set; }
    public Guid UserId { get; set; }
    public required string PasswordHash { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
