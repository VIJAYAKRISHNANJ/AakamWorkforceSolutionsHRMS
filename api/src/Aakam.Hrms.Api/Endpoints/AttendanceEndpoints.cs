using System.Globalization;
using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using Aakam.Hrms.Api.Services;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Endpoints;

public record AttendanceSettingsDto(string ShiftStart, string ShiftEnd, int GraceMinutes, int FullDayMinutes, int HalfDayMinutes,
    IReadOnlyList<string> WeeklyOffDays, IReadOnlyList<int> OffSaturdays, string TimeZoneId);

public record PunchRequest(double? Latitude = null, double? Longitude = null, double? AccuracyMeters = null);

public record TodayDto(DateOnly Date, DateTime ServerTimeUtc, Guid EmployeeId, string EmployeeName, DayResult Day,
    bool LocationAtCheckIn, bool LocationAtCheckOut, AttendanceSettingsDto Settings);

public record MonthDto(int Year, int Month, bool Locked, IReadOnlyList<DayResult> Days, MonthSummary Summary);

public record TeamMemberToday(Guid EmployeeId, string EmployeeCode, string Name, string? Department, DayResult Day);

public record CorrectionRequest(DateOnly Date, string? CheckIn, string? CheckOut, string Reason);
public record DecisionRequest(bool Approve, string? Note);
public record CorrectionDto(Guid Id, Guid EmployeeId, string EmployeeCode, string EmployeeName, DateOnly Date,
    TimeOnly? CheckIn, TimeOnly? CheckOut, TimeOnly? CurrentCheckIn, TimeOnly? CurrentCheckOut, string Reason, string Status,
    DateTime RequestedAtUtc, string? DecidedByName, DateTime? DecidedAtUtc, string? DecisionNote);

public record RecordEditRequest(Guid EmployeeId, DateOnly Date, string? CheckIn, string? CheckOut);

public record RegisterDay(DateOnly Date, string Weekday, string? HolidayName, bool WeeklyOff);
public record RegisterCell(string Code, bool Late);
public record RegisterRow(Guid EmployeeId, string EmployeeCode, string Name, string? Department, IReadOnlyList<RegisterCell> Days, MonthSummary Summary);
public record RegisterDto(int Year, int Month, bool Locked, IReadOnlyList<RegisterDay> Days, IReadOnlyList<RegisterRow> Rows);

public record MonthLockDto(int Year, int Month, DateTime LockedAtUtc, string? LockedByName);
public record LockRequest(int Year, int Month);

/// <summary>
/// Attendance (MVP Step 4): check-in and check-out, day statuses from the shift rules, correction requests approved by
/// the employee's manager (or HR when there is none), the monthly register with Excel export, and month locks.
/// </summary>
public static class AttendanceEndpoints
{
    public static RouteGroupBuilder MapAttendanceEndpoints(this RouteGroupBuilder group)
    {
        var g = group.MapGroup("/attendance").WithTags("Attendance");
        g.MapGet("/settings", GetSettings).RequireAuthorization();
        g.MapPut("/settings", UpdateSettings).RequireAuthorization(Permissions.AttendanceManage);

        g.MapGet("/today", Today).RequireAuthorization();
        g.MapPost("/check-in", CheckIn).RequireAuthorization();
        g.MapPost("/check-out", CheckOut).RequireAuthorization();
        g.MapGet("/my", MyMonth).RequireAuthorization();
        g.MapGet("/team", Team).RequireAuthorization();

        g.MapPost("/corrections", RequestCorrection).RequireAuthorization();
        g.MapGet("/corrections/mine", MyCorrections).RequireAuthorization();
        g.MapGet("/corrections/pending", PendingForMe).RequireAuthorization();
        g.MapPost("/corrections/{id:guid}/decide", Decide).RequireAuthorization();
        g.MapDelete("/corrections/{id:guid}", Cancel).RequireAuthorization();

        g.MapPut("/records", EditRecord).RequireAuthorization(Permissions.AttendanceManage);
        g.MapGet("/register", Register).RequireAuthorization(Permissions.AttendanceRead);
        g.MapGet("/register/export", Export).RequireAuthorization(Permissions.AttendanceRead);

        g.MapGet("/locks", Locks).RequireAuthorization(Permissions.AttendanceRead);
        g.MapPost("/locks", Lock).RequireAuthorization(Permissions.AttendanceManage);
        g.MapDelete("/locks/{year:int}/{month:int}", Unlock).RequireAuthorization(Permissions.AttendanceManage);
        return group;
    }

    // ---------- Shift rules ----------

    private static async Task<IResult> GetSettings(AppDbContext db, CurrentUser me) =>
        Results.Ok(ToDto(await SettingsAsync(db, me.TenantId)));

    private static async Task<IResult> UpdateSettings(AttendanceSettingsDto req, AppDbContext db, CurrentUser me, AuditService audit)
    {
        if (!TimeOnly.TryParse(req.ShiftStart, CultureInfo.InvariantCulture, out var start)
            || !TimeOnly.TryParse(req.ShiftEnd, CultureInfo.InvariantCulture, out var end))
            return Bad("Enter the shift start and end as HH:MM, for example 09:30.");
        if (end <= start) return Bad("The shift must end after it starts (night shifts are not supported yet).");
        if (req.GraceMinutes is < 0 or > 120) return Bad("Grace time can be 0 to 120 minutes.");
        if (req.FullDayMinutes is < 60 or > 960) return Bad("A full day can be 1 to 16 hours.");
        if (req.HalfDayMinutes < 30 || req.HalfDayMinutes >= req.FullDayMinutes) return Bad("A half day must be shorter than a full day.");
        var days = new List<string>();
        foreach (var d in req.WeeklyOffDays ?? [])
        {
            if (!Enum.TryParse<DayOfWeek>(d, true, out var day)) return Bad($"\"{d}\" is not a day of the week.");
            days.Add(day.ToString());
        }
        if (days.Distinct().Count() >= 7) return Bad("At least one day of the week must be a working day.");
        var saturdays = (req.OffSaturdays ?? []).Distinct().Order().ToList();
        if (saturdays.Any(w => w is < 1 or > 5)) return Bad("Off Saturdays are numbered 1 to 5 (for example 2 and 4).");
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(req.TimeZoneId ?? "", out _)) return Bad("That time zone is not known.");

        var s = await db.AttendanceSettings.FirstOrDefaultAsync(x => x.TenantId == me.TenantId);
        var before = s is null ? null : ToDto(s);
        if (s is null)
        {
            s = new AttendanceSettings { TenantId = me.TenantId };
            db.AttendanceSettings.Add(s);
        }
        s.ShiftStart = start;
        s.ShiftEnd = end;
        s.GraceMinutes = req.GraceMinutes;
        s.FullDayMinutes = req.FullDayMinutes;
        s.HalfDayMinutes = req.HalfDayMinutes;
        s.WeeklyOffDays = string.Join(",", days.Distinct());
        s.OffSaturdays = saturdays.Count == 0 || days.Contains(nameof(DayOfWeek.Saturday)) ? null : string.Join(",", saturdays);
        s.TimeZoneId = req.TimeZoneId!;
        s.UpdatedAtUtc = DateTime.UtcNow;
        s.UpdatedBy = me.Id;

        audit.Record("attendance.settings", null, "attendance_settings", me.TenantId.ToString(), new { before, after = ToDto(s) }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.Ok(ToDto(s));
    }

    // ---------- Own punches ----------

    private static async Task<IResult> Today(AppDbContext db, CurrentUser me, TimeProvider clock)
    {
        var emp = await MyEmployeeAsync(db, me);
        if (emp is null) return NotLinked();
        var s = await SettingsAsync(db, me.TenantId);
        var tz = AttendanceRules.Zone(s);
        var now = clock.GetUtcNow().UtcDateTime;
        var today = AttendanceRules.LocalDate(now, tz);
        var rec = await db.AttendanceRecords.FirstOrDefaultAsync(r => r.EmployeeId == emp.Id && r.Date == today);
        var holiday = (await HolidaysAsync(db, me.TenantId, today, today)).GetValueOrDefault(today); // public holidays only
        var leave = (await LeaveEndpoints.ApprovedLeaveAsync(db, [emp.Id], today, today)).GetValueOrDefault((emp.Id, today));
        var day = AttendanceRules.Evaluate(today, today, rec, s, tz, holiday, emp.DateOfJoining, emp.ExitDate, leave);
        return Results.Ok(new TodayDto(today, now, emp.Id, emp.FullName, day,
            rec?.CheckInLatitude is not null, rec?.CheckOutLatitude is not null, ToDto(s)));
    }

    private static async Task<IResult> CheckIn(PunchRequest req, AppDbContext db, CurrentUser me, TimeProvider clock, AuditService audit)
    {
        var (emp, s, tz, now, today, problem) = await PunchContextAsync(req, db, me, clock);
        if (problem is not null) return problem;

        var existing = await db.AttendanceRecords.FirstOrDefaultAsync(r => r.EmployeeId == emp!.Id && r.Date == today);
        if (existing is not null)
            return Bad($"You already checked in today at {AttendanceRules.LocalTime(existing.CheckInUtc, tz).ToString("HH:mm", CultureInfo.InvariantCulture)}.");

        var rec = new AttendanceRecord
        {
            TenantId = me.TenantId, EmployeeId = emp!.Id, Date = today, CheckInUtc = now,
            CheckInLatitude = req.Latitude, CheckInLongitude = req.Longitude, CheckInAccuracyMeters = req.AccuracyMeters,
        };
        db.AttendanceRecords.Add(rec);
        audit.Record("attendance.check_in", null, "employee", emp.Id.ToString(),
            new { date = today, time = AttendanceRules.LocalTime(now, tz).ToString("HH:mm", CultureInfo.InvariantCulture), location = req.Latitude is not null }, me.TenantId);
        await db.SaveChangesAsync();
        return await Today(db, me, clock);
    }

    private static async Task<IResult> CheckOut(PunchRequest req, AppDbContext db, CurrentUser me, TimeProvider clock, AuditService audit)
    {
        var (emp, _, tz, now, today, problem) = await PunchContextAsync(req, db, me, clock);
        if (problem is not null) return problem;

        var rec = await db.AttendanceRecords.FirstOrDefaultAsync(r => r.EmployeeId == emp!.Id && r.Date == today);
        if (rec is null)
            return Bad("You have not checked in today. If you forgot to check out yesterday, request a correction for that day.");

        // Checking out again simply moves the check-out time (e.g. stayed back after checking out)
        rec.CheckOutUtc = now;
        rec.CheckOutLatitude = req.Latitude;
        rec.CheckOutLongitude = req.Longitude;
        rec.CheckOutAccuracyMeters = req.AccuracyMeters;
        rec.UpdatedAtUtc = now;
        audit.Record("attendance.check_out", null, "employee", emp!.Id.ToString(),
            new { date = today, time = AttendanceRules.LocalTime(now, tz).ToString("HH:mm", CultureInfo.InvariantCulture), location = req.Latitude is not null }, me.TenantId);
        await db.SaveChangesAsync();
        return await Today(db, me, clock);
    }

    /// <summary>Checks shared by check-in and check-out: a linked, current employee, a sane location and an open month.</summary>
    private static async Task<(Employee? Emp, AttendanceSettings S, TimeZoneInfo Tz, DateTime Now, DateOnly Today, IResult? Problem)>
        PunchContextAsync(PunchRequest req, AppDbContext db, CurrentUser me, TimeProvider clock)
    {
        var s = await SettingsAsync(db, me.TenantId);
        var tz = AttendanceRules.Zone(s);
        var now = clock.GetUtcNow().UtcDateTime;
        var today = AttendanceRules.LocalDate(now, tz);
        var emp = await MyEmployeeAsync(db, me);
        IResult? problem = null;
        if (emp is null) problem = NotLinked();
        else if (emp.Status == EmployeeStatuses.Exited) problem = Bad("Your employee record is marked as left.");
        else if (today < emp.DateOfJoining) problem = Bad($"Attendance starts on your joining date, {emp.DateOfJoining:d MMM yyyy}.");
        else if (req.Latitude is < -90 or > 90 || req.Longitude is < -180 or > 180 || req.AccuracyMeters < 0
                 || (req.Latitude is null) != (req.Longitude is null))
            problem = Bad("The location sent by the device is not valid. Try again, or turn location off.");
        else if (await IsLockedAsync(db, me.TenantId, today)) problem = Bad("This month's attendance is locked. Ask HR.");
        return (emp, s, tz, now, today, problem);
    }

    private static async Task<IResult> MyMonth(int? year, int? month, AppDbContext db, CurrentUser me, TimeProvider clock)
    {
        var emp = await MyEmployeeAsync(db, me);
        if (emp is null) return NotLinked();
        var s = await SettingsAsync(db, me.TenantId);
        var tz = AttendanceRules.Zone(s);
        var today = AttendanceRules.LocalDate(clock.GetUtcNow().UtcDateTime, tz);
        if (!TryMonth(year ?? today.Year, month ?? today.Month, out var first, out var error)) return Bad(error);

        var days = await DaysForAsync(db, me.TenantId, [emp], first, today, s, tz);
        var list = days[emp.Id];
        return Results.Ok(new MonthDto(first.Year, first.Month, await IsLockedAsync(db, me.TenantId, first), list, AttendanceRules.Summarize(list)));
    }

    /// <summary>Today's status of the caller's direct reports; for attendance.read holders, of every current employee.</summary>
    private static async Task<IResult> Team(AppDbContext db, CurrentUser me, TimeProvider clock)
    {
        var s = await SettingsAsync(db, me.TenantId);
        var tz = AttendanceRules.Zone(s);
        var today = AttendanceRules.LocalDate(clock.GetUtcNow().UtcDateTime, tz);
        var q = db.Employees.Include(e => e.Department)
            .Where(e => e.TenantId == me.TenantId && e.Status != EmployeeStatuses.Exited && e.DateOfJoining <= today);
        if (!me.Has(Permissions.AttendanceRead))
        {
            var mine = await MyEmployeeAsync(db, me);
            if (mine is null) return Results.Ok(Array.Empty<TeamMemberToday>());
            q = q.Where(e => e.ManagerId == mine.Id);
        }
        var people = await q.OrderBy(e => e.FirstName).ThenBy(e => e.LastName).ToListAsync();
        var days = await DaysForAsync(db, me.TenantId, people, new DateOnly(today.Year, today.Month, 1), today, s, tz, today, today);
        return Results.Ok(people.Select(e => new TeamMemberToday(e.Id, e.EmployeeCode, e.FullName, e.Department?.Name, days[e.Id].Single())).ToList());
    }

    // ---------- Corrections ----------

    private static async Task<IResult> RequestCorrection(CorrectionRequest req, AppDbContext db, CurrentUser me, TimeProvider clock,
        AuditService audit, NotificationService notify)
    {
        var emp = await MyEmployeeAsync(db, me);
        if (emp is null) return NotLinked();
        var s = await SettingsAsync(db, me.TenantId);
        var tz = AttendanceRules.Zone(s);
        var today = AttendanceRules.LocalDate(clock.GetUtcNow().UtcDateTime, tz);

        if (req.Date > today) return Bad("You can only correct today or earlier days.");
        if (req.Date < emp.DateOfJoining) return Bad("That day is before your joining date.");
        if (req.Date < today.AddDays(-62)) return Bad("Corrections can go back at most two months.");
        if (await IsLockedAsync(db, me.TenantId, req.Date)) return Bad("That month's attendance is locked. Ask HR.");
        var reason = req.Reason?.Trim();
        if (reason is null || reason.Length < 5) return Bad("Say briefly why the punch needs correcting.");
        if (reason.Length > 500) return Bad("The reason can be at most 500 characters.");
        if (!TryTime(req.CheckIn, out var inT) || !TryTime(req.CheckOut, out var outT)) return Bad("Enter times as HH:MM, for example 09:30.");
        if (inT is null && outT is null) return Bad("Enter the correct check-in time, check-out time, or both.");

        var rec = await db.AttendanceRecords.FirstOrDefaultAsync(r => r.EmployeeId == emp.Id && r.Date == req.Date);
        var finalIn = inT ?? (rec is null ? null : AttendanceRules.LocalTime(rec.CheckInUtc, tz));
        var finalOut = outT ?? (rec?.CheckOutUtc is { } o ? AttendanceRules.LocalTime(o, tz) : null);
        if (finalIn is null) return Bad("There is no check-in for that day, so enter the check-in time too.");
        if (finalOut is not null && finalOut <= finalIn) return Bad("Check-out must be after check-in.");
        if (await db.AttendanceCorrections.AnyAsync(c => c.EmployeeId == emp.Id && c.Date == req.Date && c.Status == CorrectionStatuses.Pending))
            return Bad("You already have a pending correction for that day.");

        var c = new AttendanceCorrection
        {
            TenantId = me.TenantId, EmployeeId = emp.Id, Date = req.Date, CheckIn = inT, CheckOut = outT, Reason = reason, RequestedBy = me.Id,
        };
        db.AttendanceCorrections.Add(c);
        audit.Record("attendance.correction_request", null, "employee", emp.Id.ToString(),
            new { correction = c.Id, date = req.Date, checkIn = inT?.ToString("HH:mm", CultureInfo.InvariantCulture), checkOut = outT?.ToString("HH:mm", CultureInfo.InvariantCulture) }, me.TenantId);

        var title = $"Attendance correction: {emp.FullName}";
        var body = $"{req.Date:d MMM yyyy}: {reason}";
        var managerUser = await ManagerUserIdAsync(db, emp);
        if (managerUser is { } mu) notify.Notify(me.TenantId, mu, "attendance", title, body, "/approvals");
        else await notify.NotifyHoldersAsync(me.TenantId, Permissions.AttendanceManage, "attendance", title, body, "/approvals", except: me.Id);
        await db.SaveChangesAsync();
        return Results.Ok((await CorrectionDtosAsync(db, tz, db.AttendanceCorrections.Where(x => x.Id == c.Id))).Single());
    }

    private static async Task<IResult> MyCorrections(AppDbContext db, CurrentUser me)
    {
        var emp = await MyEmployeeAsync(db, me);
        if (emp is null) return NotLinked();
        var tz = AttendanceRules.Zone(await SettingsAsync(db, me.TenantId));
        var q = db.AttendanceCorrections.Where(c => c.EmployeeId == emp.Id).OrderByDescending(c => c.RequestedAtUtc).Take(50);
        return Results.Ok(await CorrectionDtosAsync(db, tz, q));
    }

    /// <summary>Requests the caller may decide: their direct reports', and for attendance.manage holders everyone's (never their own).</summary>
    private static async Task<IResult> PendingForMe(AppDbContext db, CurrentUser me)
    {
        var tz = AttendanceRules.Zone(await SettingsAsync(db, me.TenantId));
        var mine = await MyEmployeeAsync(db, me);
        var q = db.AttendanceCorrections.Where(c => c.TenantId == me.TenantId && c.Status == CorrectionStatuses.Pending && c.RequestedBy != me.Id);
        if (!me.Has(Permissions.AttendanceManage))
        {
            if (mine is null) return Results.Ok(Array.Empty<CorrectionDto>());
            q = q.Where(c => db.Employees.Any(e => e.Id == c.EmployeeId && e.ManagerId == mine.Id));
        }
        return Results.Ok(await CorrectionDtosAsync(db, tz, q.OrderBy(c => c.RequestedAtUtc)));
    }

    private static async Task<IResult> Decide(Guid id, DecisionRequest req, AppDbContext db, CurrentUser me, AuditService audit,
        NotificationService notify)
    {
        var c = await db.AttendanceCorrections.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == me.TenantId);
        if (c is null) return NotFound("That request does not exist.");
        var emp = await db.Employees.FirstAsync(e => e.Id == c.EmployeeId);
        var mine = await MyEmployeeAsync(db, me);
        var isManager = mine is not null && emp.ManagerId == mine.Id;
        if (c.RequestedBy == me.Id || emp.UserId == me.Id)
            return Results.Problem(statusCode: 403, title: "Not allowed", detail: "You cannot decide your own request.");
        if (!isManager && !me.Has(Permissions.AttendanceManage))
            return Results.Problem(statusCode: 403, title: "Not allowed", detail: "Only their manager or HR can decide this request.");
        if (c.Status != CorrectionStatuses.Pending) return Bad($"This request is already {c.Status.ToLowerInvariant()}.");
        if (await IsLockedAsync(db, me.TenantId, c.Date)) return Bad("That month's attendance is locked. Unlock it first.");
        var note = req.Note?.Trim();
        if (!req.Approve && string.IsNullOrEmpty(note)) return Bad("Give a short reason when rejecting.");
        if (note?.Length > 500) return Bad("The note can be at most 500 characters.");

        var s = await SettingsAsync(db, me.TenantId);
        var tz = AttendanceRules.Zone(s);
        if (req.Approve)
        {
            var problem = await ApplyTimesAsync(db, me, emp, c.Date, c.CheckIn, c.CheckOut, tz, keepMissing: true);
            if (problem is not null) return problem;
        }
        c.Status = req.Approve ? CorrectionStatuses.Approved : CorrectionStatuses.Rejected;
        c.DecidedBy = me.Id;
        c.DecidedAtUtc = DateTime.UtcNow;
        c.DecisionNote = string.IsNullOrEmpty(note) ? null : note;

        audit.Record(req.Approve ? "attendance.correction_approve" : "attendance.correction_reject", null, "employee", emp.Id.ToString(),
            new { correction = c.Id, date = c.Date, note = c.DecisionNote }, me.TenantId);
        if (emp.UserId is { } uid)
            notify.Notify(me.TenantId, uid, "attendance",
                req.Approve ? $"Correction approved for {c.Date:d MMM}" : $"Correction rejected for {c.Date:d MMM}",
                c.DecisionNote, "/attendance");
        await db.SaveChangesAsync();
        return Results.Ok((await CorrectionDtosAsync(db, tz, db.AttendanceCorrections.Where(x => x.Id == c.Id))).Single());
    }

    private static async Task<IResult> Cancel(Guid id, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var c = await db.AttendanceCorrections.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == me.TenantId && x.RequestedBy == me.Id);
        if (c is null) return NotFound("That request does not exist.");
        if (c.Status != CorrectionStatuses.Pending) return Bad("Only a pending request can be cancelled.");
        c.Status = CorrectionStatuses.Cancelled;
        c.DecidedAtUtc = DateTime.UtcNow;
        audit.Record("attendance.correction_cancel", null, "employee", c.EmployeeId.ToString(), new { correction = c.Id }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    /// <summary>HR sets a day's times directly; both times empty removes the day's punches.</summary>
    private static async Task<IResult> EditRecord(RecordEditRequest req, AppDbContext db, CurrentUser me, TimeProvider clock, AuditService audit)
    {
        var emp = await db.Employees.FirstOrDefaultAsync(e => e.Id == req.EmployeeId && e.TenantId == me.TenantId);
        if (emp is null) return NotFound("That employee does not exist.");
        var s = await SettingsAsync(db, me.TenantId);
        var tz = AttendanceRules.Zone(s);
        var today = AttendanceRules.LocalDate(clock.GetUtcNow().UtcDateTime, tz);
        if (req.Date > today) return Bad("Future days cannot be filled in.");
        if (req.Date < emp.DateOfJoining || (emp.ExitDate is { } left && req.Date > left)) return Bad("That day is outside their employment.");
        if (await IsLockedAsync(db, me.TenantId, req.Date)) return Bad("That month's attendance is locked. Unlock it first.");
        if (!TryTime(req.CheckIn, out var inT) || !TryTime(req.CheckOut, out var outT)) return Bad("Enter times as HH:MM, for example 09:30.");

        var rec = await db.AttendanceRecords.FirstOrDefaultAsync(r => r.EmployeeId == emp.Id && r.Date == req.Date);
        if (inT is null && outT is null)
        {
            if (rec is not null) db.AttendanceRecords.Remove(rec);
        }
        else
        {
            if (inT is null) return Bad("Enter a check-in time.");
            var problem = await ApplyTimesAsync(db, me, emp, req.Date, inT, outT, tz, keepMissing: false);
            if (problem is not null) return problem;
        }
        audit.Record("attendance.record_edit", null, "employee", emp.Id.ToString(),
            new { date = req.Date, checkIn = inT?.ToString("HH:mm", CultureInfo.InvariantCulture), checkOut = outT?.ToString("HH:mm", CultureInfo.InvariantCulture) }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    /// <summary>Writes corrected times. With keepMissing, a time left empty keeps the punch already recorded.</summary>
    private static async Task<IResult?> ApplyTimesAsync(AppDbContext db, CurrentUser me, Employee emp, DateOnly date,
        TimeOnly? inT, TimeOnly? outT, TimeZoneInfo tz, bool keepMissing)
    {
        var rec = await db.AttendanceRecords.FirstOrDefaultAsync(r => r.EmployeeId == emp.Id && r.Date == date);
        var inUtc = inT is { } i ? AttendanceRules.ToUtc(date, i, tz) : keepMissing ? rec?.CheckInUtc : null;
        var outUtc = outT is { } o ? AttendanceRules.ToUtc(date, o, tz) : keepMissing ? rec?.CheckOutUtc : null;
        if (inUtc is null) return Bad("There is no check-in for that day; a check-in time is needed.");
        if (outUtc is not null && outUtc <= inUtc) return Bad("Check-out must be after check-in.");
        if (rec is null)
        {
            rec = new AttendanceRecord { TenantId = me.TenantId, EmployeeId = emp.Id, Date = date };
            db.AttendanceRecords.Add(rec);
        }
        rec.CheckInUtc = inUtc.Value;
        rec.CheckOutUtc = outUtc;
        rec.IsCorrected = true;
        rec.UpdatedAtUtc = DateTime.UtcNow;
        rec.UpdatedBy = me.Id;
        return null;
    }

    // ---------- Register, export and locks ----------

    private static async Task<IResult> Register(int? year, int? month, AppDbContext db, CurrentUser me, TimeProvider clock)
    {
        var (dto, error) = await BuildRegisterAsync(year, month, db, me, clock);
        return dto is null ? Bad(error!) : Results.Ok(dto);
    }

    private static async Task<IResult> Export(int? year, int? month, AppDbContext db, CurrentUser me, TimeProvider clock, AuditService audit)
    {
        var (r, error) = await BuildRegisterAsync(year, month, db, me, clock);
        if (r is null) return Bad(error!);

        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet($"{CultureInfo.InvariantCulture.DateTimeFormat.GetAbbreviatedMonthName(r.Month)} {r.Year}");
        var title = ws.Cell(1, 1);
        title.Value = $"Attendance register — {new DateTime(r.Year, r.Month, 1):MMMM yyyy}{(r.Locked ? " (locked)" : "")}";
        title.Style.Font.Bold = true;
        title.Style.Font.FontSize = 14;

        string[] lead = ["Code", "Name", "Department"];
        string[] totals = ["Present", "Half days", "Absent", "Missed punch", "Late", "Holidays", "Weekly off", "Paid leave", "Unpaid leave (LOP)", "Payable days", "Hours worked"];
        const int head = 3;
        for (var i = 0; i < lead.Length; i++) ws.Cell(head, i + 1).Value = lead[i];
        for (var d = 0; d < r.Days.Count; d++)
        {
            var cell = ws.Cell(head, lead.Length + d + 1);
            cell.Value = $"{r.Days[d].Date.Day}\n{r.Days[d].Weekday[..2]}";
            cell.Style.Alignment.WrapText = true;
            if (r.Days[d].HolidayName is not null || r.Days[d].WeeklyOff) cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");
            if (r.Days[d].HolidayName is { } hn) cell.CreateComment().AddText(hn);
            ws.Column(lead.Length + d + 1).Width = 4.5;
        }
        var totalCol = lead.Length + r.Days.Count + 1;
        for (var i = 0; i < totals.Length; i++) ws.Cell(head, totalCol + i).Value = totals[i];
        var header = ws.Range(head, 1, head, totalCol + totals.Length - 1);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF2FF");
        header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        for (var row = 0; row < r.Rows.Count; row++)
        {
            var p = r.Rows[row];
            var y = head + 1 + row;
            ws.Cell(y, 1).Value = p.EmployeeCode;
            ws.Cell(y, 2).Value = p.Name;
            ws.Cell(y, 3).Value = p.Department ?? "";
            for (var d = 0; d < p.Days.Count; d++)
            {
                var cell = ws.Cell(y, lead.Length + d + 1);
                cell.Value = p.Days[d].Code + (p.Days[d].Late ? "*" : "");
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                var colour = p.Days[d].Code switch
                {
                    "A" or "LOP" or "½LOP" => "#FEE2E2", "MP" => "#FEF3C7", "HD" => "#FFEDD5", "H" or "WO" => "#F1F5F9", "P" or "IN" or "-" or "" => null, _ => "#E0F2FE",
                };
                if (colour is not null) cell.Style.Fill.BackgroundColor = XLColor.FromHtml(colour);
            }
            var sm = p.Summary;
            object[] values = [sm.Present, sm.HalfDays, sm.Absent, sm.MissedPunches, sm.Late, sm.Holidays, sm.WeeklyOffs, sm.PaidLeave, sm.UnpaidLeave, sm.PayableDays,
                Math.Round(sm.WorkedMinutes / 60m, 1)];
            for (var i = 0; i < values.Length; i++) ws.Cell(y, totalCol + i).Value = XLCellValue.FromObject(values[i]);
        }
        ws.Column(1).Width = 10;
        ws.Column(2).Width = 24;
        ws.Column(3).Width = 18;
        for (var i = 0; i < totals.Length; i++) ws.Column(totalCol + i).Width = 11;
        ws.SheetView.FreezeRows(head);
        ws.SheetView.FreezeColumns(2);

        var legendRow = head + r.Rows.Count + 2;
        ws.Cell(legendRow, 1).Value = "P present · HD half day · A absent · MP missed punch · H holiday · WO weekly off · CL/SL/EL… paid leave · LOP unpaid leave · ½ half-day leave · - not employed · * late";
        ws.Cell(legendRow, 1).Style.Font.Italic = true;

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        audit.Record("attendance.export", null, "attendance_register", $"{r.Year}-{r.Month:D2}", null, me.TenantId);
        await db.SaveChangesAsync();
        return Results.File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"attendance-{r.Year}-{r.Month:D2}.xlsx");
    }

    private static async Task<(RegisterDto? Dto, string? Error)> BuildRegisterAsync(int? year, int? month, AppDbContext db, CurrentUser me, TimeProvider clock)
    {
        var s = await SettingsAsync(db, me.TenantId);
        var tz = AttendanceRules.Zone(s);
        var today = AttendanceRules.LocalDate(clock.GetUtcNow().UtcDateTime, tz);
        if (!TryMonth(year ?? today.Year, month ?? today.Month, out var first, out var error)) return (null, error);
        var last = first.AddMonths(1).AddDays(-1);

        var people = await db.Employees.Include(e => e.Department)
            .Where(e => e.TenantId == me.TenantId && e.DateOfJoining <= last && (e.ExitDate == null || e.ExitDate >= first))
            .OrderBy(e => e.FirstName).ThenBy(e => e.LastName).ToListAsync();
        var holidays = await HolidaysAsync(db, me.TenantId, first, last);
        var days = await DaysForAsync(db, me.TenantId, people, first, today, s, tz);

        var header = Enumerable.Range(0, last.Day).Select(i => first.AddDays(i))
            .Select(d => new RegisterDay(d, d.DayOfWeek.ToString(), holidays.GetValueOrDefault(d), AttendanceRules.IsWeeklyOff(d, s))).ToList();
        var rows = people.Select(e => new RegisterRow(e.Id, e.EmployeeCode, e.FullName, e.Department?.Name,
            days[e.Id].Select(d => new RegisterCell(d.Code, d.Late)).ToList(), AttendanceRules.Summarize(days[e.Id]))).ToList();
        return (new RegisterDto(first.Year, first.Month, await IsLockedAsync(db, me.TenantId, first), header, rows), null);
    }

    private static async Task<IResult> Locks(AppDbContext db, CurrentUser me) =>
        Results.Ok(await (from l in db.AttendanceMonthLocks
                          where l.TenantId == me.TenantId
                          join u in db.Users on l.LockedBy equals u.Id into us
                          from u in us.DefaultIfEmpty()
                          orderby l.Year descending, l.Month descending
                          select new MonthLockDto(l.Year, l.Month, l.LockedAtUtc, u == null ? null : u.FullName)).ToListAsync());

    private static async Task<IResult> Lock(LockRequest req, AppDbContext db, CurrentUser me, TimeProvider clock, AuditService audit)
    {
        if (!TryMonth(req.Year, req.Month, out var first, out var error)) return Bad(error);
        var tz = AttendanceRules.Zone(await SettingsAsync(db, me.TenantId));
        var today = AttendanceRules.LocalDate(clock.GetUtcNow().UtcDateTime, tz);
        if (first.AddMonths(1) > today) return Bad("A month can be locked only after it has ended.");
        if (await IsLockedAsync(db, me.TenantId, first)) return Bad("That month is already locked.");
        var last = first.AddMonths(1).AddDays(-1);
        var pending = await db.AttendanceCorrections.CountAsync(c => c.TenantId == me.TenantId && c.Status == CorrectionStatuses.Pending
                                                                    && c.Date >= first && c.Date <= last);
        if (pending > 0) return Bad($"{pending} correction request(s) for that month are still waiting. Decide them first.");

        db.AttendanceMonthLocks.Add(new AttendanceMonthLock { TenantId = me.TenantId, Year = req.Year, Month = req.Month, LockedBy = me.Id });
        audit.Record("attendance.month_lock", null, "attendance_register", $"{req.Year}-{req.Month:D2}", null, me.TenantId);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> Unlock(int year, int month, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var l = await db.AttendanceMonthLocks.FirstOrDefaultAsync(x => x.TenantId == me.TenantId && x.Year == year && x.Month == month);
        if (l is null) return NotFound("That month is not locked.");
        if (await db.PayrollRuns.AnyAsync(r => r.TenantId == me.TenantId && r.Year == year && r.Month == month))
            return Bad("Payroll has been run for this month, so its attendance stays locked. Delete the draft payroll first; a finalized payroll cannot be undone.");
        db.AttendanceMonthLocks.Remove(l);
        audit.Record("attendance.month_unlock", null, "attendance_register", $"{year}-{month:D2}", null, me.TenantId);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    // ---------- Helpers ----------

    /// <summary>Day results for each employee for the days of the month of <paramref name="first"/> (or from..to within it).</summary>
    internal static async Task<Dictionary<Guid, List<DayResult>>> DaysForAsync(AppDbContext db, Guid tenantId, List<Employee> people,
        DateOnly first, DateOnly today, AttendanceSettings s, TimeZoneInfo tz, DateOnly? from = null, DateOnly? to = null)
    {
        var start = from ?? first;
        var end = to ?? first.AddMonths(1).AddDays(-1);
        var ids = people.Select(p => p.Id).ToList();
        var records = (await db.AttendanceRecords.Where(r => ids.Contains(r.EmployeeId) && r.Date >= start && r.Date <= end).ToListAsync())
            .ToDictionary(r => (r.EmployeeId, r.Date));
        var holidays = await HolidaysAsync(db, tenantId, start, end);
        var leave = await LeaveEndpoints.ApprovedLeaveAsync(db, ids, start, end);
        var dates = Enumerable.Range(0, end.DayNumber - start.DayNumber + 1).Select(start.AddDays).ToList();
        return people.ToDictionary(p => p.Id, p => dates.Select(d => AttendanceRules.Evaluate(d, today, records.GetValueOrDefault((p.Id, d)),
            s, tz, holidays.GetValueOrDefault(d), p.DateOfJoining, p.ExitDate, leave.GetValueOrDefault((p.Id, d)))).ToList());
    }

    internal static async Task<Dictionary<DateOnly, string>> HolidaysAsync(AppDbContext db, Guid tenantId, DateOnly from, DateOnly to) =>
        await db.Holidays.Where(h => h.TenantId == tenantId && h.Date >= from && h.Date <= to && h.Type == HolidayTypes.Public)
            .ToDictionaryAsync(h => h.Date, h => h.Name);

    internal static async Task<AttendanceSettings> SettingsAsync(AppDbContext db, Guid tenantId) =>
        await db.AttendanceSettings.AsNoTracking().FirstOrDefaultAsync(x => x.TenantId == tenantId) ?? new AttendanceSettings { TenantId = tenantId };

    internal static Task<Employee?> MyEmployeeAsync(AppDbContext db, CurrentUser me) =>
        db.Employees.FirstOrDefaultAsync(e => e.TenantId == me.TenantId && e.UserId == me.Id);

    /// <summary>The sign-in of the employee's manager, if they have one that can sign in.</summary>
    internal static async Task<Guid?> ManagerUserIdAsync(AppDbContext db, Employee emp)
    {
        if (emp.ManagerId is null) return null;
        return await (from m in db.Employees
                      join u in db.Users on m.UserId equals u.Id
                      where m.Id == emp.ManagerId && u.IsActive && m.Status != EmployeeStatuses.Exited
                      select (Guid?)u.Id).FirstOrDefaultAsync();
    }

    internal static Task<bool> IsLockedAsync(AppDbContext db, Guid tenantId, DateOnly date) =>
        db.AttendanceMonthLocks.AnyAsync(l => l.TenantId == tenantId && l.Year == date.Year && l.Month == date.Month);

    private static async Task<List<CorrectionDto>> CorrectionDtosAsync(AppDbContext db, TimeZoneInfo tz, IQueryable<AttendanceCorrection> q)
    {
        var rows = await (from c in q
                          join e in db.Employees on c.EmployeeId equals e.Id
                          join r in db.AttendanceRecords on new { c.EmployeeId, c.Date } equals new { r.EmployeeId, r.Date } into rs
                          from r in rs.DefaultIfEmpty()
                          join u in db.Users on c.DecidedBy equals u.Id into us
                          from u in us.DefaultIfEmpty()
                          select new { c, e.EmployeeCode, e.FirstName, e.LastName, InUtc = (DateTime?)r.CheckInUtc, OutUtc = r.CheckOutUtc, Decider = u.FullName })
            .ToListAsync();
        return rows.Select(x => new CorrectionDto(x.c.Id, x.c.EmployeeId, x.EmployeeCode,
            string.IsNullOrWhiteSpace(x.LastName) ? x.FirstName : $"{x.FirstName} {x.LastName}", x.c.Date, x.c.CheckIn, x.c.CheckOut,
            x.InUtc is { } i ? AttendanceRules.LocalTime(i, tz) : null, x.OutUtc is { } o ? AttendanceRules.LocalTime(o, tz) : null,
            x.c.Reason, x.c.Status, x.c.RequestedAtUtc, x.Decider, x.c.DecidedAtUtc, x.c.DecisionNote)).ToList();
    }

    private static AttendanceSettingsDto ToDto(AttendanceSettings s) => new(
        s.ShiftStart.ToString("HH:mm", CultureInfo.InvariantCulture), s.ShiftEnd.ToString("HH:mm", CultureInfo.InvariantCulture), s.GraceMinutes, s.FullDayMinutes, s.HalfDayMinutes,
        AttendanceRules.OffDays(s).OrderBy(d => ((int)d + 6) % 7).Select(d => d.ToString()).ToList(),
        AttendanceRules.OffSaturdayWeeks(s).Order().ToList(), s.TimeZoneId);

    private static bool TryTime(string? text, out TimeOnly? time)
    {
        time = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!TimeOnly.TryParseExact(text.Trim(), ["HH:mm", "H:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) return false;
        time = t;
        return true;
    }

    private static bool TryMonth(int year, int month, out DateOnly first, out string error)
    {
        first = default;
        error = "Choose a month between 2000 and 2100.";
        if (year is < 2000 or > 2100 || month is < 1 or > 12) return false;
        first = new DateOnly(year, month, 1);
        return true;
    }

    private static IResult NotLinked() => Results.Problem(statusCode: 404, title: "No employee record",
        detail: "Your sign-in is not linked to an employee record yet. Ask HR to link it under Employees.");

    private static IResult Bad(string detail) => Results.Problem(statusCode: 400, title: "Check the details", detail: detail);
    private static IResult NotFound(string detail) => Results.Problem(statusCode: 404, title: "Not found", detail: detail);
}
