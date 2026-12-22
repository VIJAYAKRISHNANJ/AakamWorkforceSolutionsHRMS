using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using Aakam.Hrms.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Endpoints;

/// <summary>One line of the staff directory: what every signed-in person may see.</summary>
public record EmployeeListItem(Guid Id, string EmployeeCode, string FullName, string? Department, string? Designation,
    string? WorkEmail, string? Phone, string Status, bool HasAccount);

public record EmployeeDto(
    Guid Id, string EmployeeCode, string FirstName, string? LastName, string FullName,
    string? Gender, DateOnly? DateOfBirth, string? MaritalStatus, string? BloodGroup,
    string? WorkEmail, string? PersonalEmail, string? Phone, string? AlternatePhone, string? CurrentAddress, string? PermanentAddress,
    Guid? DepartmentId, string? DepartmentName, Guid? DesignationId, string? DesignationName, Guid? ManagerId, string? ManagerName,
    DateOnly DateOfJoining, string EmploymentType, string Status, DateOnly? ExitDate, string? WorkLocation,
    string? BankName, string? BankAccountNumber, string? BankIfsc, string? Pan, string? Uan, string? EsiNumber,
    string? EmergencyContactName, string? EmergencyContactRelation, string? EmergencyContactPhone,
    Guid? UserId, string? AccountEmail, bool? AccountActive, DateTime CreatedAtUtc, DateTime? UpdatedAtUtc);

/// <summary>What an employee may change on their own record. Job, bank and statutory details stay with HR.</summary>
public record MyProfileUpdate(string? Phone, string? AlternatePhone, string? PersonalEmail, string? CurrentAddress, string? PermanentAddress,
    string? MaritalStatus, string? BloodGroup, string? EmergencyContactName, string? EmergencyContactRelation, string? EmergencyContactPhone);

public record EmployeeAccountRequest(bool SendEmail = false, Guid? LinkUserId = null);
public record LinkableUser(Guid Id, string FullName, string Email);

/// <summary>Employee records (MVP Step 3, FR-EMP-001..005). Scoped to the caller's tenant.</summary>
public static class EmployeeEndpoints
{
    public static RouteGroupBuilder MapEmployeeEndpoints(this RouteGroupBuilder group)
    {
        var g = group.MapGroup("/employees").WithTags("Employees");
        g.MapGet("/", List).RequireAuthorization();
        g.MapGet("/me", GetMine).RequireAuthorization();
        g.MapPut("/me", UpdateMine).RequireAuthorization();
        g.MapGet("/linkable-users", LinkableUsers).RequireAuthorization(Permissions.EmployeesManage);
        g.MapGet("/{id:guid}", Get).RequireAuthorization();
        g.MapPost("/", Create).RequireAuthorization(Permissions.EmployeesManage);
        g.MapPut("/{id:guid}", Update).RequireAuthorization(Permissions.EmployeesManage);
        g.MapPost("/{id:guid}/account", CreateOrLinkAccount).RequireAuthorization(Permissions.EmployeesManage);
        g.MapDelete("/{id:guid}/account", UnlinkAccount).RequireAuthorization(Permissions.EmployeesManage);
        return group;
    }

    // ---------- Directory and profiles ----------

    private static async Task<IResult> List(AppDbContext db, CurrentUser me,
        string? search, Guid? departmentId, string? status, int? page, int? pageSize)
    {
        var (p, size) = Paging.Normalize(page, pageSize ?? 50);
        var q = db.Employees.Where(e => e.TenantId == me.TenantId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = $"%{search.Trim()}%";
            q = q.Where(e => EF.Functions.ILike(e.FirstName + " " + (e.LastName ?? ""), s)
                             || EF.Functions.ILike(e.EmployeeCode, s) || EF.Functions.ILike(e.WorkEmail ?? "", s));
        }
        if (departmentId is not null) q = q.Where(e => e.DepartmentId == departmentId);

        // Staff without employees.read see current colleagues only
        if (!me.Has(Permissions.EmployeesRead)) q = q.Where(e => e.Status != EmployeeStatuses.Exited);
        else if (status == "current") q = q.Where(e => e.Status != EmployeeStatuses.Exited);
        else if (!string.IsNullOrWhiteSpace(status) && status != "all") q = q.Where(e => e.Status == status);

        var total = await q.CountAsync();
        var items = await q.OrderBy(e => e.FirstName).ThenBy(e => e.LastName).Skip((p - 1) * size).Take(size)
            .Select(e => new EmployeeListItem(e.Id, e.EmployeeCode, e.FirstName + (e.LastName == null ? "" : " " + e.LastName),
                e.Department == null ? null : e.Department.Name, e.Designation == null ? null : e.Designation.Name,
                e.WorkEmail, e.Phone, e.Status, e.UserId != null))
            .ToListAsync();
        return Results.Ok(new PagedResult<EmployeeListItem>(items, total, p, size));
    }

    private static async Task<IResult> Get(Guid id, AppDbContext db, CurrentUser me)
    {
        var e = await Load(db, me, id);
        if (e is null || !CanView(e, me)) return NotFound();
        return Results.Ok(await ToDtoAsync(db, e));
    }

    private static async Task<IResult> GetMine(AppDbContext db, CurrentUser me)
    {
        var e = await LoadQuery(db, me).FirstOrDefaultAsync(x => x.UserId == me.Id);
        return e is null
            ? Results.Problem(statusCode: 404, title: "No employee record",
                detail: "Your sign-in is not linked to an employee record yet. Ask HR to link it.")
            : Results.Ok(await ToDtoAsync(db, e));
    }

    private static async Task<IResult> UpdateMine(MyProfileUpdate req, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var e = await LoadQuery(db, me).FirstOrDefaultAsync(x => x.UserId == me.Id);
        if (e is null) return Results.Problem(statusCode: 404, title: "No employee record", detail: "Your sign-in is not linked to an employee record yet.");

        var input = ToInput(e) with
        {
            Phone = req.Phone, AlternatePhone = req.AlternatePhone, PersonalEmail = req.PersonalEmail,
            CurrentAddress = req.CurrentAddress, PermanentAddress = req.PermanentAddress,
            MaritalStatus = req.MaritalStatus, BloodGroup = req.BloodGroup,
            EmergencyContactName = req.EmergencyContactName, EmergencyContactRelation = req.EmergencyContactRelation,
            EmergencyContactPhone = req.EmergencyContactPhone,
        };
        var before = Snapshot(e);
        var errors = EmployeeRules.Apply(e, input, Today());
        if (errors.Count > 0) return Bad(errors);
        e.UpdatedAtUtc = DateTime.UtcNow;
        e.UpdatedBy = me.Id;

        audit.Record("employee.self_update", null, "employee", e.Id.ToString(), new { changes = Diff(before, Snapshot(e)) }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.Ok(await ToDtoAsync(db, e));
    }

    // ---------- Add and edit (HR) ----------

    private static async Task<IResult> Create(EmployeeInput req, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var e = new Employee { TenantId = me.TenantId, EmployeeCode = "", FirstName = "", CreatedBy = me.Id };
        var errors = await ApplyAllAsync(db, me, e, req);
        if (errors.Count > 0) return Bad(errors);
        if (string.IsNullOrEmpty(e.EmployeeCode)) e.EmployeeCode = (await EmployeeRules.CodeAllocatorAsync(db, me.TenantId))();

        db.Employees.Add(e);
        audit.Record("employee.create", null, "employee", e.Id.ToString(), new { code = e.EmployeeCode, name = e.FullName }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.Ok(await ToDtoAsync(db, (await Load(db, me, e.Id))!));
    }

    private static async Task<IResult> Update(Guid id, EmployeeInput req, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var e = await Load(db, me, id);
        if (e is null) return NotFound();
        var before = Snapshot(e);
        var wasExited = e.Status == EmployeeStatuses.Exited;

        var errors = await ApplyAllAsync(db, me, e, req);
        if (errors.Count > 0) return Bad(errors);
        e.UpdatedAtUtc = DateTime.UtcNow;
        e.UpdatedBy = me.Id;

        // Someone who has left can no longer sign in (FR-EXIT)
        var accountClosed = false;
        if (!wasExited && e.Status == EmployeeStatuses.Exited && e.UserId is { } uid)
        {
            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == uid);
            if (user is not null && user.IsActive)
            {
                user.IsActive = false;
                user.SecurityStamp = Guid.NewGuid().ToString("N");
                accountClosed = true;
            }
        }

        audit.Record("employee.update", null, "employee", e.Id.ToString(),
            new { changes = Diff(before, Snapshot(e)), accountClosed }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.Ok(await ToDtoAsync(db, (await Load(db, me, e.Id))!));
    }

    /// <summary>Field checks plus the checks that need the database: code, department, designation and manager.</summary>
    private static async Task<List<string>> ApplyAllAsync(AppDbContext db, CurrentUser me, Employee e, EmployeeInput req)
    {
        var errors = EmployeeRules.Apply(e, req, Today());
        var code = EmployeeRules.NormalizeCode(req.EmployeeCode, errors);
        if (code is not null)
        {
            if (await db.Employees.AnyAsync(x => x.TenantId == me.TenantId && x.Id != e.Id && x.EmployeeCode == code))
                errors.Add($"Another employee already has the code {code}.");
            e.EmployeeCode = code;
        }
        // A blank code keeps the current one; a new employee then gets the next EMP code

        if (e.WorkEmail is not null && await db.Employees.AnyAsync(x => x.TenantId == me.TenantId && x.Id != e.Id && x.WorkEmail == e.WorkEmail))
            errors.Add($"Another employee already has the work email {e.WorkEmail}.");

        e.DepartmentId = req.DepartmentId;
        if (req.DepartmentId is { } dep && !await db.Departments.AnyAsync(d => d.Id == dep && d.TenantId == me.TenantId))
            errors.Add("That department does not exist.");
        e.DesignationId = req.DesignationId;
        if (req.DesignationId is { } des && !await db.Designations.AnyAsync(d => d.Id == des && d.TenantId == me.TenantId))
            errors.Add("That designation does not exist.");

        e.ManagerId = req.ManagerId;
        if (req.ManagerId is { } mgr)
        {
            if (mgr == e.Id) errors.Add("An employee cannot be their own manager.");
            else if (!await db.Employees.AnyAsync(x => x.Id == mgr && x.TenantId == me.TenantId)) errors.Add("That manager does not exist.");
            else if (await EmployeeRules.CreatesLoopAsync(db, e.Id, mgr)) errors.Add("That manager reports to this employee, which would make a loop.");
        }
        return errors;
    }

    // ---------- Sign-in account ----------

    private static async Task<IResult> LinkableUsers(AppDbContext db, CurrentUser me)
    {
        var linked = db.Employees.Where(e => e.UserId != null).Select(e => e.UserId);
        var users = await db.Users.Where(u => u.TenantId == me.TenantId && !linked.Contains(u.Id))
            .OrderBy(u => u.FullName).Select(u => new LinkableUser(u.Id, u.FullName, u.Email!)).ToListAsync();
        return Results.Ok(users);
    }

    /// <summary>Links an existing sign-in, or creates one with the Employee role from the work email.</summary>
    private static async Task<IResult> CreateOrLinkAccount(Guid id, EmployeeAccountRequest req, AppDbContext db, CurrentUser me,
        UserManager<AppUser> users, AuditService audit, NotificationService notify, EmailQueue emails, AppOptions app)
    {
        var e = await Load(db, me, id);
        if (e is null) return NotFound();
        if (e.UserId is not null) return Bad(["This employee already has a sign-in account."]);

        if (req.LinkUserId is { } linkId)
        {
            var existing = await db.Users.FirstOrDefaultAsync(u => u.Id == linkId && u.TenantId == me.TenantId);
            if (existing is null) return Bad(["That user does not exist."]);
            if (await db.Employees.AnyAsync(x => x.UserId == linkId)) return Bad(["That user is already linked to another employee."]);
            e.UserId = existing.Id;
            audit.Record("employee.account_link", null, "employee", e.Id.ToString(), new { user = existing.Email }, me.TenantId);
            await db.SaveChangesAsync();
            return Results.Ok(await ToDtoAsync(db, e));
        }

        if (e.WorkEmail is null) return Bad(["Add a work email to this employee first; it becomes their sign-in."]);
        if (e.Status == EmployeeStatuses.Exited) return Bad(["This employee has left, so they cannot get a sign-in account."]);
        if (await users.FindByEmailAsync(e.WorkEmail) is not null)
            return Bad([$"A sign-in with {e.WorkEmail} already exists. Link that user instead."]);

        var temp = UserEndpoints.TemporaryPassword();
        var user = new AppUser
        {
            UserName = e.WorkEmail, Email = e.WorkEmail, FullName = e.FullName, TenantId = me.TenantId, MustChangePassword = true,
        };
        var created = await users.CreateAsync(user, temp);
        if (!created.Succeeded) return Bad(created.Errors.Select(x => x.Description).ToList());
        await users.AddToRoleAsync(user, Roles.Employee);
        e.UserId = user.Id;

        audit.Record("employee.account_create", null, "employee", e.Id.ToString(),
            new { user = user.Email, emailed = req.SendEmail }, me.TenantId);
        notify.Notify(me.TenantId, user.Id, "account", "Welcome to Aakam HRMS",
            "Your account is ready. Open My profile to check your details.", "/profile");
        await db.SaveChangesAsync();
        if (req.SendEmail)
            await emails.EnqueueAsync(user.Email!, EmailTemplates.Welcome(user.FullName, user.Email!, temp, UserEndpoints.SignInUrl(app)), "welcome", me.TenantId);

        var roles = await UserEndpoints.RolesOf(db, [user.Id]);
        return Results.Ok(new TempPasswordResponse(UserEndpoints.ToItem(user, roles), temp, req.SendEmail));
    }

    /// <summary>Removes the link only; the sign-in itself stays and is managed under Users &amp; Roles.</summary>
    private static async Task<IResult> UnlinkAccount(Guid id, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var e = await Load(db, me, id);
        if (e is null) return NotFound();
        if (e.UserId is null) return Bad(["This employee has no linked sign-in account."]);
        var email = await db.Users.Where(u => u.Id == e.UserId).Select(u => u.Email).FirstOrDefaultAsync();
        e.UserId = null;
        audit.Record("employee.account_unlink", null, "employee", e.Id.ToString(), new { user = email }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.Ok(await ToDtoAsync(db, e));
    }

    // ---------- Helpers ----------

    internal static IQueryable<Employee> LoadQuery(AppDbContext db, CurrentUser me) =>
        db.Employees.Include(e => e.Department).Include(e => e.Designation).Include(e => e.Manager)
            .Where(e => e.TenantId == me.TenantId);

    internal static Task<Employee?> Load(AppDbContext db, CurrentUser me, Guid id) =>
        LoadQuery(db, me).FirstOrDefaultAsync(e => e.Id == id);

    /// <summary>HR (employees.read) sees every record; everyone else only their own.</summary>
    internal static bool CanView(Employee e, CurrentUser me) => me.Has(Permissions.EmployeesRead) || (e.UserId is not null && e.UserId == me.Id);

    internal static DateOnly Today() => DateOnly.FromDateTime(DateTime.Today);

    private static async Task<EmployeeDto> ToDtoAsync(AppDbContext db, Employee e)
    {
        var account = e.UserId is null ? null
            : await db.Users.Where(u => u.Id == e.UserId).Select(u => new { u.Email, u.IsActive }).FirstOrDefaultAsync();
        return new EmployeeDto(
            e.Id, e.EmployeeCode, e.FirstName, e.LastName, e.FullName,
            e.Gender, e.DateOfBirth, e.MaritalStatus, e.BloodGroup,
            e.WorkEmail, e.PersonalEmail, e.Phone, e.AlternatePhone, e.CurrentAddress, e.PermanentAddress,
            e.DepartmentId, e.Department?.Name, e.DesignationId, e.Designation?.Name, e.ManagerId, e.Manager?.FullName,
            e.DateOfJoining, e.EmploymentType, e.Status, e.ExitDate, e.WorkLocation,
            e.BankName, e.BankAccountNumber, e.BankIfsc, e.Pan, e.Uan, e.EsiNumber,
            e.EmergencyContactName, e.EmergencyContactRelation, e.EmergencyContactPhone,
            e.UserId, account?.Email, account?.IsActive, e.CreatedAtUtc, e.UpdatedAtUtc);
    }

    private static EmployeeInput ToInput(Employee e) => new(
        e.EmployeeCode, e.FirstName, e.LastName, e.Gender, e.DateOfBirth, e.MaritalStatus, e.BloodGroup,
        e.WorkEmail, e.PersonalEmail, e.Phone, e.AlternatePhone, e.CurrentAddress, e.PermanentAddress,
        e.DepartmentId, e.DesignationId, e.ManagerId, e.DateOfJoining, e.EmploymentType, e.Status, e.ExitDate, e.WorkLocation,
        e.BankName, e.BankAccountNumber, e.BankIfsc, e.Pan, e.Uan, e.EsiNumber,
        e.EmergencyContactName, e.EmergencyContactRelation, e.EmergencyContactPhone);

    /// <summary>Field values for the audit trail, with bank and statutory numbers masked.</summary>
    private static Dictionary<string, string?> Snapshot(Employee e)
    {
        var input = ToInput(e);
        return typeof(EmployeeInput).GetProperties().ToDictionary(p => p.Name, p =>
        {
            var value = p.GetValue(input) switch
            {
                null => null,
                DateOnly d => d.ToString("yyyy-MM-dd"),
                var v => v.ToString(),
            };
            return EmployeeRules.SensitiveFields.Contains(p.Name) ? EmployeeRules.Mask(value) : value;
        });
    }

    private static Dictionary<string, object?> Diff(Dictionary<string, string?> before, Dictionary<string, string?> after) =>
        after.Where(kv => before.GetValueOrDefault(kv.Key) != kv.Value)
            .ToDictionary(kv => kv.Key, kv => (object?)new { before = before.GetValueOrDefault(kv.Key), after = kv.Value });

    private static IResult Bad(List<string> errors) =>
        Results.Problem(statusCode: 400, title: "Check the details", detail: string.Join(" ", errors));

    private static IResult NotFound() => Results.Problem(statusCode: 404, title: "Not found", detail: "That employee does not exist.");
}
