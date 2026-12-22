using System.Text.RegularExpressions;
using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using Aakam.Hrms.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Endpoints;

public record LeaveTypeDto(Guid Id, string Code, string Name, decimal AnnualQuota, bool IsPaid, bool AllowHalfDay, bool IsActive);
public record SaveLeaveTypeRequest(string Code, string Name, decimal AnnualQuota, bool IsPaid, bool AllowHalfDay, bool IsActive = true);

public record LeaveBalanceDto(Guid LeaveTypeId, string Code, string Name, bool IsPaid, decimal? Allocated, decimal Used, decimal Pending,
    decimal? Available, bool IsOverride);
public record EmployeeBalancesDto(Guid EmployeeId, string EmployeeCode, string Name, string? Department, IReadOnlyList<LeaveBalanceDto> Balances);
public record AllocationRequest(Guid EmployeeId, Guid LeaveTypeId, int Year, decimal? Days, string? Note);

public record ApplyLeaveRequest(Guid LeaveTypeId, DateOnly FromDate, DateOnly ToDate, bool HalfDay, string Reason);
public record LeaveCancelRequest(string? Note);
public record LeaveRequestDto(Guid Id, Guid EmployeeId, string EmployeeCode, string EmployeeName, Guid LeaveTypeId, string TypeCode,
    string TypeName, bool IsPaid, DateOnly FromDate, DateOnly ToDate, bool HalfDay, decimal Days, string Reason, string Status,
    DateTime RequestedAtUtc, string? DecidedByName, DateTime? DecidedAtUtc, string? DecisionNote);
public record LeavePreviewDto(decimal Days, IReadOnlyList<HolidayDto> Holidays);
public record LeaveCalendarEntry(Guid EmployeeId, string Name, string? Department, DateOnly FromDate, DateOnly ToDate, bool HalfDay,
    string Status, string? TypeCode);

/// <summary>
/// Leave (MVP Step 5): leave types and yearly balances, requests approved by the employee's manager (or HR when there is
/// none), cancellation, and a team calendar. Approved leave feeds attendance; unpaid leave counts as loss of pay.
/// </summary>
public static partial class LeaveEndpoints
{
    public const int MaxDaysBack = 30;
    public const int MaxSpanDays = 60;

    public static RouteGroupBuilder MapLeaveEndpoints(this RouteGroupBuilder group)
    {
        var g = group.MapGroup("/leave").WithTags("Leave");
        g.MapGet("/types", Types).RequireAuthorization();
        g.MapPost("/types", (SaveLeaveTypeRequest req, AppDbContext db, CurrentUser me, AuditService audit) => SaveType(null, req, db, me, audit))
            .RequireAuthorization(Permissions.LeaveManage);
        g.MapPut("/types/{id:guid}", (Guid id, SaveLeaveTypeRequest req, AppDbContext db, CurrentUser me, AuditService audit) => SaveType(id, req, db, me, audit))
            .RequireAuthorization(Permissions.LeaveManage);

        g.MapGet("/balances/mine", MyBalances).RequireAuthorization();
        g.MapGet("/balances", AllBalances).RequireAuthorization(Permissions.LeaveRead);
        g.MapPut("/allocations", SetAllocation).RequireAuthorization(Permissions.LeaveManage);

        g.MapGet("/preview", Preview).RequireAuthorization();
        g.MapPost("/requests", Apply).RequireAuthorization();
        g.MapGet("/requests/mine", MyRequests).RequireAuthorization();
        g.MapGet("/requests/pending", PendingForMe).RequireAuthorization();
        g.MapGet("/requests", AllRequests).RequireAuthorization(Permissions.LeaveRead);
        g.MapPost("/requests/{id:guid}/decide", Decide).RequireAuthorization();
        g.MapPost("/requests/{id:guid}/cancel", Cancel).RequireAuthorization();
        g.MapGet("/calendar", Calendar).RequireAuthorization();
        return group;
    }

    // ---------- Leave types ----------

    private static async Task<IResult> Types(AppDbContext db, CurrentUser me, bool? includeInactive)
    {
        var q = db.LeaveTypes.Where(t => t.TenantId == me.TenantId);
        if (includeInactive != true) q = q.Where(t => t.IsActive);
        var list = await q.OrderBy(t => !t.IsPaid).ThenBy(t => t.Code).ToListAsync();
        return Results.Ok(list.Select(ToDto).ToList());
    }

    private static async Task<IResult> SaveType(Guid? id, SaveLeaveTypeRequest req, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var code = req.Code?.Trim().ToUpperInvariant();
        var name = req.Name?.Trim();
        if (code is null || !CodeRx().IsMatch(code)) return Bad("A leave code is 1 to 10 letters or digits, like CL.");
        if (name is null || name.Length is < 2 or > 100) return Bad("Enter the leave type's name (2 to 100 characters).");
        if (req.IsPaid && (req.AnnualQuota is < 0 or > 365 || req.AnnualQuota * 2 != Math.Floor(req.AnnualQuota * 2)))
            return Bad("Days per year must be 0 to 365, in whole or half days.");

        LeaveType? type = null;
        if (id is not null)
        {
            type = await db.LeaveTypes.FirstOrDefaultAsync(t => t.Id == id && t.TenantId == me.TenantId);
            if (type is null) return NotFound("That leave type does not exist.");
            if (type.IsPaid != req.IsPaid && await db.LeaveRequests.AnyAsync(r => r.LeaveTypeId == type.Id))
                return Bad("Leave has already been taken with this type, so it cannot switch between paid and unpaid. Add a new type instead.");
        }
        if (await db.LeaveTypes.AnyAsync(t => t.TenantId == me.TenantId && t.Id != id && t.Code == code))
            return Bad($"Another leave type already uses the code {code}.");

        var before = type is null ? null : ToDto(type);
        if (type is null)
        {
            type = new LeaveType { TenantId = me.TenantId, Code = code, Name = name, CreatedBy = me.Id };
            db.LeaveTypes.Add(type);
        }
        else
        {
            type.UpdatedAtUtc = DateTime.UtcNow;
            type.UpdatedBy = me.Id;
        }
        type.Code = code;
        type.Name = name;
        type.IsPaid = req.IsPaid;
        type.AnnualQuota = req.IsPaid ? req.AnnualQuota : 0;
        type.AllowHalfDay = req.AllowHalfDay;
        type.IsActive = id is null || req.IsActive;

        audit.Record(before is null ? "leave.type_create" : "leave.type_update", null, "leave_type", type.Id.ToString(),
            new { before, after = ToDto(type) }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.Ok(ToDto(type));
    }

    // ---------- Balances ----------

    private static async Task<IResult> MyBalances(int? year, AppDbContext db, CurrentUser me)
    {
        var emp = await AttendanceEndpoints.MyEmployeeAsync(db, me);
        if (emp is null) return NotLinked();
        var y = year ?? DateTime.Today.Year;
        return Results.Ok((await BalancesAsync(db, me.TenantId, [emp], y))[emp.Id]);
    }

    private static async Task<IResult> AllBalances(int? year, AppDbContext db, CurrentUser me)
    {
        var y = year ?? DateTime.Today.Year;
        var people = await db.Employees.Include(e => e.Department)
            .Where(e => e.TenantId == me.TenantId && e.DateOfJoining.Year <= y && (e.ExitDate == null || e.ExitDate.Value.Year >= y))
            .OrderBy(e => e.FirstName).ThenBy(e => e.LastName).ToListAsync();
        var balances = await BalancesAsync(db, me.TenantId, people, y);
        return Results.Ok(people.Select(e => new EmployeeBalancesDto(e.Id, e.EmployeeCode, e.FullName, e.Department?.Name, balances[e.Id])).ToList());
    }

    private static async Task<IResult> SetAllocation(AllocationRequest req, AppDbContext db, CurrentUser me, AuditService audit)
    {
        if (req.Year is < 2000 or > 2100) return Bad("Choose a year between 2000 and 2100.");
        var emp = await db.Employees.FirstOrDefaultAsync(e => e.Id == req.EmployeeId && e.TenantId == me.TenantId);
        if (emp is null) return NotFound("That employee does not exist.");
        var type = await db.LeaveTypes.FirstOrDefaultAsync(t => t.Id == req.LeaveTypeId && t.TenantId == me.TenantId);
        if (type is null) return NotFound("That leave type does not exist.");
        if (!type.IsPaid) return Bad("Unpaid leave has no balance to set.");
        if (req.Days is < 0 or > 365 || (req.Days is { } d && d * 2 != Math.Floor(d * 2)))
            return Bad("Days must be 0 to 365, in whole or half days.");
        var note = req.Note?.Trim();
        if (note?.Length > 300) return Bad("The note can be at most 300 characters.");

        var alloc = await db.LeaveAllocations.FirstOrDefaultAsync(a => a.EmployeeId == emp.Id && a.LeaveTypeId == type.Id && a.Year == req.Year);
        var before = alloc?.Days;
        if (req.Days is null)
        {
            if (alloc is not null) db.LeaveAllocations.Remove(alloc); // back to the type's yearly quota
        }
        else
        {
            if (alloc is null)
            {
                alloc = new LeaveAllocation { TenantId = me.TenantId, EmployeeId = emp.Id, LeaveTypeId = type.Id, Year = req.Year };
                db.LeaveAllocations.Add(alloc);
            }
            alloc.Days = req.Days.Value;
            alloc.Note = string.IsNullOrEmpty(note) ? null : note;
            alloc.UpdatedAtUtc = DateTime.UtcNow;
            alloc.UpdatedBy = me.Id;
        }
        audit.Record("leave.allocation", null, "employee", emp.Id.ToString(),
            new { type = type.Code, year = req.Year, before, after = req.Days, note }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.Ok((await BalancesAsync(db, me.TenantId, [emp], req.Year))[emp.Id]);
    }

    /// <summary>Each employee's balance of every active type for the year: allocated (override or quota), used, pending, available.</summary>
    internal static async Task<Dictionary<Guid, List<LeaveBalanceDto>>> BalancesAsync(AppDbContext db, Guid tenantId, List<Employee> people, int year)
    {
        var ids = people.Select(p => p.Id).ToList();
        var types = await db.LeaveTypes.Where(t => t.TenantId == tenantId && t.IsActive).OrderBy(t => !t.IsPaid).ThenBy(t => t.Code).ToListAsync();
        var overrides = await db.LeaveAllocations.Where(a => ids.Contains(a.EmployeeId) && a.Year == year)
            .ToDictionaryAsync(a => (a.EmployeeId, a.LeaveTypeId), a => a.Days);
        var taken = await db.LeaveRequests
            .Where(r => ids.Contains(r.EmployeeId) && r.FromDate.Year == year
                        && (r.Status == LeaveStatuses.Approved || r.Status == LeaveStatuses.Pending))
            .GroupBy(r => new { r.EmployeeId, r.LeaveTypeId, r.Status })
            .Select(g => new { g.Key.EmployeeId, g.Key.LeaveTypeId, g.Key.Status, Days = g.Sum(r => r.Days) }).ToListAsync();

        return people.ToDictionary(p => p.Id, p => types.Select(t =>
        {
            decimal Sum(string status) => taken.Where(x => x.EmployeeId == p.Id && x.LeaveTypeId == t.Id && x.Status == status).Sum(x => x.Days);
            var used = Sum(LeaveStatuses.Approved);
            var pending = Sum(LeaveStatuses.Pending);
            if (!t.IsPaid) return new LeaveBalanceDto(t.Id, t.Code, t.Name, false, null, used, pending, null, false);
            var isOverride = overrides.TryGetValue((p.Id, t.Id), out var manual);
            var allocated = isOverride ? manual : Prorated(t.AnnualQuota, p.DateOfJoining, year);
            return new LeaveBalanceDto(t.Id, t.Code, t.Name, true, allocated, used, pending, allocated - used - pending, isOverride);
        }).ToList());
    }

    /// <summary>The yearly quota, or for someone who joined during the year a share for the months left, rounded down to a half day.</summary>
    public static decimal Prorated(decimal quota, DateOnly joined, int year)
    {
        if (joined.Year < year) return quota;
        if (joined.Year > year) return 0;
        var months = 12 - (joined.Month - 1);
        return Math.Floor(quota * months / 12m * 2) / 2;
    }

    // ---------- Requests ----------

    private static async Task<IResult> Preview(DateOnly from, DateOnly to, bool? halfDay, AppDbContext db, CurrentUser me)
    {
        if (to < from || to.DayNumber - from.DayNumber > 366) return Bad("Choose a valid date range.");
        var s = await AttendanceEndpoints.SettingsAsync(db, me.TenantId);
        var holidays = await AttendanceEndpoints.HolidaysAsync(db, me.TenantId, from, to);
        var days = AttendanceRules.LeaveDays(from, to, halfDay == true && from == to, s, holidays.Keys.ToHashSet());
        var list = await db.Holidays.Where(h => h.TenantId == me.TenantId && h.Date >= from && h.Date <= to && h.Type == HolidayTypes.Public)
            .OrderBy(h => h.Date).Select(h => new HolidayDto(h.Id, h.Date, h.Name, h.Type)).ToListAsync();
        return Results.Ok(new LeavePreviewDto(days, list));
    }

    private static async Task<IResult> Apply(ApplyLeaveRequest req, AppDbContext db, CurrentUser me, TimeProvider clock,
        AuditService audit, NotificationService notify)
    {
        var emp = await AttendanceEndpoints.MyEmployeeAsync(db, me);
        if (emp is null) return NotLinked();
        if (emp.Status == EmployeeStatuses.Exited) return Bad("Your employee record is marked as left.");
        var type = await db.LeaveTypes.FirstOrDefaultAsync(t => t.Id == req.LeaveTypeId && t.TenantId == me.TenantId && t.IsActive);
        if (type is null) return Bad("Choose a leave type.");

        var s = await AttendanceEndpoints.SettingsAsync(db, me.TenantId);
        var today = AttendanceRules.LocalDate(clock.GetUtcNow().UtcDateTime, AttendanceRules.Zone(s));
        if (req.ToDate < req.FromDate) return Bad("The last day cannot be before the first day.");
        if (req.FromDate.Year != req.ToDate.Year) return Bad("Leave cannot cross into the next year. Apply for each year separately.");
        if (req.ToDate.DayNumber - req.FromDate.DayNumber >= MaxSpanDays) return Bad($"One request can cover at most {MaxSpanDays} days.");
        if (req.HalfDay && req.FromDate != req.ToDate) return Bad("A half day is for a single date.");
        if (req.HalfDay && !type.AllowHalfDay) return Bad($"{type.Name} cannot be taken as a half day.");
        if (req.FromDate < emp.DateOfJoining) return Bad("Leave cannot start before your joining date.");
        if (emp.ExitDate is { } left && req.ToDate > left) return Bad("Leave cannot go past your last working day.");
        if (req.FromDate < today.AddDays(-MaxDaysBack)) return Bad($"Leave can be applied for days up to {MaxDaysBack} days back.");
        var reason = req.Reason?.Trim();
        if (reason is null || reason.Length < 3) return Bad("Give a short reason.");
        if (reason.Length > 500) return Bad("The reason can be at most 500 characters.");

        var holidays = await AttendanceEndpoints.HolidaysAsync(db, me.TenantId, req.FromDate, req.ToDate);
        var days = AttendanceRules.LeaveDays(req.FromDate, req.ToDate, req.HalfDay, s, holidays.Keys.ToHashSet());
        if (days == 0) return Bad("Those dates are all weekly offs or holidays, so no leave is needed.");
        if (await OverlapsAsync(db, emp.Id, req.FromDate, req.ToDate, null))
            return Bad("You already have leave applied or approved on some of these dates.");
        if (await AnyLockedAsync(db, me.TenantId, req.FromDate, req.ToDate)) return Bad("Attendance for those dates is locked. Ask HR.");
        if (type.IsPaid)
        {
            var balance = (await BalancesAsync(db, me.TenantId, [emp], req.FromDate.Year))[emp.Id].First(b => b.LeaveTypeId == type.Id);
            if (balance.Available < days)
                return Bad($"Not enough {type.Name}: {balance.Available:0.#} day(s) available, {days:0.#} asked. Choose Loss of pay for the rest.");
        }

        var r = new LeaveRequest
        {
            TenantId = me.TenantId, EmployeeId = emp.Id, LeaveTypeId = type.Id, FromDate = req.FromDate, ToDate = req.ToDate,
            HalfDay = req.HalfDay, Days = days, Reason = reason, RequestedBy = me.Id,
        };
        db.LeaveRequests.Add(r);
        audit.Record("leave.apply", null, "employee", emp.Id.ToString(),
            new { request = r.Id, type = type.Code, from = r.FromDate, to = r.ToDate, r.HalfDay, days }, me.TenantId);

        var title = $"Leave request: {emp.FullName}";
        var body = $"{type.Name}, {Span(r)} ({days:0.#} day{(days == 1 ? "" : "s")})";
        if (await AttendanceEndpoints.ManagerUserIdAsync(db, emp) is { } mu) notify.Notify(me.TenantId, mu, "leave", title, body, "/approvals");
        else await notify.NotifyHoldersAsync(me.TenantId, Permissions.LeaveManage, "leave", title, body, "/approvals", except: me.Id);
        await db.SaveChangesAsync();
        return Results.Ok((await DtosAsync(db, db.LeaveRequests.Where(x => x.Id == r.Id))).Single());
    }

    private static async Task<IResult> MyRequests(AppDbContext db, CurrentUser me, int? year)
    {
        var emp = await AttendanceEndpoints.MyEmployeeAsync(db, me);
        if (emp is null) return NotLinked();
        var q = db.LeaveRequests.Where(r => r.EmployeeId == emp.Id);
        if (year is not null) q = q.Where(r => r.FromDate.Year == year);
        return Results.Ok(await DtosAsync(db, q.OrderByDescending(r => r.FromDate).Take(100)));
    }

    /// <summary>Requests the caller may decide: their direct reports', and for leave.manage holders everyone's (never their own).</summary>
    private static async Task<IResult> PendingForMe(AppDbContext db, CurrentUser me)
    {
        var mine = await AttendanceEndpoints.MyEmployeeAsync(db, me);
        var q = db.LeaveRequests.Where(r => r.TenantId == me.TenantId && r.Status == LeaveStatuses.Pending && r.RequestedBy != me.Id);
        if (!me.Has(Permissions.LeaveManage))
        {
            if (mine is null) return Results.Ok(Array.Empty<LeaveRequestDto>());
            q = q.Where(r => db.Employees.Any(e => e.Id == r.EmployeeId && e.ManagerId == mine.Id));
        }
        return Results.Ok(await DtosAsync(db, q.OrderBy(r => r.FromDate)));
    }

    private static async Task<IResult> AllRequests(AppDbContext db, CurrentUser me, int? year, string? status, Guid? employeeId)
    {
        var y = year ?? DateTime.Today.Year;
        var q = db.LeaveRequests.Where(r => r.TenantId == me.TenantId && r.FromDate.Year == y);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(r => r.Status == status);
        if (employeeId is not null) q = q.Where(r => r.EmployeeId == employeeId);
        return Results.Ok(await DtosAsync(db, q.OrderByDescending(r => r.FromDate).Take(500)));
    }

    private static async Task<IResult> Decide(Guid id, DecisionRequest req, AppDbContext db, CurrentUser me, AuditService audit, NotificationService notify)
    {
        var r = await db.LeaveRequests.Include(x => x.LeaveType).FirstOrDefaultAsync(x => x.Id == id && x.TenantId == me.TenantId);
        if (r is null) return NotFound("That request does not exist.");
        var emp = await db.Employees.FirstAsync(e => e.Id == r.EmployeeId);
        var mine = await AttendanceEndpoints.MyEmployeeAsync(db, me);
        if (r.RequestedBy == me.Id || emp.UserId == me.Id)
            return Results.Problem(statusCode: 403, title: "Not allowed", detail: "You cannot decide your own leave.");
        if (!(mine is not null && emp.ManagerId == mine.Id) && !me.Has(Permissions.LeaveManage))
            return Results.Problem(statusCode: 403, title: "Not allowed", detail: "Only their manager or HR can decide this request.");
        if (r.Status != LeaveStatuses.Pending) return Bad($"This request is already {r.Status.ToLowerInvariant()}.");
        if (await AnyLockedAsync(db, me.TenantId, r.FromDate, r.ToDate)) return Bad("Attendance for those dates is locked. Unlock it first.");
        var note = req.Note?.Trim();
        if (!req.Approve && string.IsNullOrEmpty(note)) return Bad("Give a short reason when rejecting.");
        if (note?.Length > 500) return Bad("The note can be at most 500 characters.");

        if (req.Approve && r.LeaveType!.IsPaid)
        {
            // Check again: other leave may have been approved since this was asked (its own days are in Pending)
            var b = (await BalancesAsync(db, me.TenantId, [emp], r.FromDate.Year))[emp.Id].First(x => x.LeaveTypeId == r.LeaveTypeId);
            if (b.Allocated - b.Used < r.Days)
                return Bad($"{emp.FirstName} has only {b.Allocated - b.Used:0.#} day(s) of {r.LeaveType.Name} left. Ask them to change the request.");
        }
        r.Status = req.Approve ? LeaveStatuses.Approved : LeaveStatuses.Rejected;
        r.DecidedBy = me.Id;
        r.DecidedAtUtc = DateTime.UtcNow;
        r.DecisionNote = string.IsNullOrEmpty(note) ? null : note;

        audit.Record(req.Approve ? "leave.approve" : "leave.reject", null, "employee", emp.Id.ToString(),
            new { request = r.Id, type = r.LeaveType!.Code, from = r.FromDate, to = r.ToDate, r.Days, note = r.DecisionNote }, me.TenantId);
        if (emp.UserId is { } uid)
            notify.Notify(me.TenantId, uid, "leave", req.Approve ? $"Leave approved: {Span(r)}" : $"Leave rejected: {Span(r)}", r.DecisionNote, "/leave");
        await db.SaveChangesAsync();
        return Results.Ok((await DtosAsync(db, db.LeaveRequests.Where(x => x.Id == r.Id))).Single());
    }

    /// <summary>
    /// The employee withdraws a pending request, or approved leave that has not started; HR (leave.manage) can cancel any
    /// pending or approved leave in an open month. Cancelling returns the days to the balance.
    /// </summary>
    private static async Task<IResult> Cancel(Guid id, LeaveCancelRequest? req, AppDbContext db, CurrentUser me, TimeProvider clock,
        AuditService audit, NotificationService notify)
    {
        var r = await db.LeaveRequests.Include(x => x.LeaveType).FirstOrDefaultAsync(x => x.Id == id && x.TenantId == me.TenantId);
        if (r is null) return NotFound("That request does not exist.");
        var emp = await db.Employees.FirstAsync(e => e.Id == r.EmployeeId);
        var own = emp.UserId == me.Id;
        if (!own && !me.Has(Permissions.LeaveManage)) return NotFound("That request does not exist.");
        if (r.Status is not (LeaveStatuses.Pending or LeaveStatuses.Approved)) return Bad($"This request is already {r.Status.ToLowerInvariant()}.");

        var s = await AttendanceEndpoints.SettingsAsync(db, me.TenantId);
        var today = AttendanceRules.LocalDate(clock.GetUtcNow().UtcDateTime, AttendanceRules.Zone(s));
        if (own && !me.Has(Permissions.LeaveManage) && r.Status == LeaveStatuses.Approved && r.FromDate <= today)
            return Bad("This leave has already started. Ask HR to cancel it.");
        if (await AnyLockedAsync(db, me.TenantId, r.FromDate, r.ToDate)) return Bad("Attendance for those dates is locked.");
        var note = req?.Note?.Trim();
        if (note?.Length > 500) return Bad("The note can be at most 500 characters.");

        var wasApproved = r.Status == LeaveStatuses.Approved;
        r.Status = LeaveStatuses.Cancelled;
        r.DecidedBy = me.Id;
        r.DecidedAtUtc = DateTime.UtcNow;
        if (!string.IsNullOrEmpty(note)) r.DecisionNote = note;
        audit.Record("leave.cancel", null, "employee", emp.Id.ToString(),
            new { request = r.Id, type = r.LeaveType!.Code, from = r.FromDate, to = r.ToDate, wasApproved, note }, me.TenantId);
        if (!own && emp.UserId is { } uid)
            notify.Notify(me.TenantId, uid, "leave", $"Leave cancelled by HR: {Span(r)}", note, "/leave");
        await db.SaveChangesAsync();
        return Results.Ok((await DtosAsync(db, db.LeaveRequests.Where(x => x.Id == r.Id))).Single());
    }

    /// <summary>Who is on leave in a month. Everyone sees colleagues' dates; the leave type only shows to HR, the manager and the person.</summary>
    private static async Task<IResult> Calendar(int? year, int? month, AppDbContext db, CurrentUser me)
    {
        var y = year ?? DateTime.Today.Year;
        var m = month ?? DateTime.Today.Month;
        if (y is < 2000 or > 2100 || m is < 1 or > 12) return Bad("Choose a month between 2000 and 2100.");
        var first = new DateOnly(y, m, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var mine = await AttendanceEndpoints.MyEmployeeAsync(db, me);
        var seeTypes = me.Has(Permissions.LeaveRead);

        var rows = await (from r in db.LeaveRequests
                          join e in db.Employees on r.EmployeeId equals e.Id
                          join t in db.LeaveTypes on r.LeaveTypeId equals t.Id
                          where r.TenantId == me.TenantId && r.FromDate <= last && r.ToDate >= first
                                && (r.Status == LeaveStatuses.Approved || r.Status == LeaveStatuses.Pending)
                                && e.Status != EmployeeStatuses.Exited
                          orderby r.FromDate
                          select new { r.EmployeeId, e.FirstName, e.LastName, e.ManagerId, Department = e.Department!.Name, r.FromDate, r.ToDate, r.HalfDay, r.Status, t.Code })
            .ToListAsync();
        return Results.Ok(rows.Select(x =>
        {
            var visible = seeTypes || (mine is not null && (x.EmployeeId == mine.Id || x.ManagerId == mine.Id));
            return new LeaveCalendarEntry(x.EmployeeId, string.IsNullOrWhiteSpace(x.LastName) ? x.FirstName : $"{x.FirstName} {x.LastName}",
                x.Department, x.FromDate, x.ToDate, x.HalfDay, x.Status, visible ? x.Code : null);
        }).ToList());
    }

    // ---------- For attendance ----------

    /// <summary>Approved leave on each working day of the range, per employee (used by the attendance calendar and register).</summary>
    internal static async Task<Dictionary<(Guid EmployeeId, DateOnly Date), LeaveOnDay>> ApprovedLeaveAsync(AppDbContext db,
        IReadOnlyCollection<Guid> employeeIds, DateOnly from, DateOnly to)
    {
        var rows = await db.LeaveRequests.Include(r => r.LeaveType)
            .Where(r => employeeIds.Contains(r.EmployeeId) && r.Status == LeaveStatuses.Approved && r.FromDate <= to && r.ToDate >= from)
            .ToListAsync();
        var map = new Dictionary<(Guid, DateOnly), LeaveOnDay>();
        foreach (var r in rows)
            for (var d = r.FromDate < from ? from : r.FromDate; d <= r.ToDate && d <= to; d = d.AddDays(1))
                map[(r.EmployeeId, d)] = new LeaveOnDay(r.LeaveType!.Code, r.LeaveType.IsPaid, r.HalfDay);
        return map;
    }

    // ---------- Helpers ----------

    private static Task<bool> OverlapsAsync(AppDbContext db, Guid employeeId, DateOnly from, DateOnly to, Guid? except) =>
        db.LeaveRequests.AnyAsync(r => r.EmployeeId == employeeId && r.Id != except && r.FromDate <= to && r.ToDate >= from
                                       && (r.Status == LeaveStatuses.Pending || r.Status == LeaveStatuses.Approved));

    private static async Task<bool> AnyLockedAsync(AppDbContext db, Guid tenantId, DateOnly from, DateOnly to)
    {
        for (var m = new DateOnly(from.Year, from.Month, 1); m <= to; m = m.AddMonths(1))
            if (await AttendanceEndpoints.IsLockedAsync(db, tenantId, m)) return true;
        return false;
    }

    private static async Task<List<LeaveRequestDto>> DtosAsync(AppDbContext db, IQueryable<LeaveRequest> q)
    {
        var rows = await (from r in q
                          join e in db.Employees on r.EmployeeId equals e.Id
                          join t in db.LeaveTypes on r.LeaveTypeId equals t.Id
                          join u in db.Users on r.DecidedBy equals u.Id into us
                          from u in us.DefaultIfEmpty()
                          select new { r, e.EmployeeCode, e.FirstName, e.LastName, t.Code, t.Name, t.IsPaid, Decider = u.FullName }).ToListAsync();
        return rows.Select(x => new LeaveRequestDto(x.r.Id, x.r.EmployeeId, x.EmployeeCode,
            string.IsNullOrWhiteSpace(x.LastName) ? x.FirstName : $"{x.FirstName} {x.LastName}", x.r.LeaveTypeId, x.Code, x.Name, x.IsPaid,
            x.r.FromDate, x.r.ToDate, x.r.HalfDay, x.r.Days, x.r.Reason, x.r.Status, x.r.RequestedAtUtc, x.Decider, x.r.DecidedAtUtc,
            x.r.DecisionNote)).ToList();
    }

    private static string Span(LeaveRequest r) =>
        r.HalfDay ? $"{r.FromDate:d MMM} (half day)" : r.FromDate == r.ToDate ? $"{r.FromDate:d MMM}" : $"{r.FromDate:d MMM} – {r.ToDate:d MMM}";

    private static LeaveTypeDto ToDto(LeaveType t) => new(t.Id, t.Code, t.Name, t.AnnualQuota, t.IsPaid, t.AllowHalfDay, t.IsActive);

    private static IResult NotLinked() => Results.Problem(statusCode: 404, title: "No employee record",
        detail: "Your sign-in is not linked to an employee record yet. Ask HR to link it under Employees.");
    private static IResult Bad(string detail) => Results.Problem(statusCode: 400, title: "Check the details", detail: detail);
    private static IResult NotFound(string detail) => Results.Problem(statusCode: 404, title: "Not found", detail: detail);

    [GeneratedRegex("^[A-Z0-9]{1,10}$")] private static partial Regex CodeRx();
}
