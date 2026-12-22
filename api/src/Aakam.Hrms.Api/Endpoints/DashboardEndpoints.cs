using System.Text.Json;
using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using Aakam.Hrms.Api.Services;
using Microsoft.EntityFrameworkCore;
using St = Aakam.Hrms.Api.Services.AttendanceRules.Statuses;

namespace Aakam.Hrms.Api.Endpoints;

public record NameAndFlag(string Name, bool HalfDay);
public record HeadcountDto(int Active, int OnNotice, int JoinedThisMonth, int LeftThisMonth, IReadOnlyList<DepartmentCount> ByDepartment);
public record DepartmentCount(string Department, int Count);
public record AttendanceTodayDto(bool WorkingDay, string? HolidayName, int Expected, int CheckedIn, int NotCheckedIn, int Late, int OnLeave);
public record PayrollSummaryDto(int Year, int Month, string Status, decimal NetPay, int Employees, int MissingSalaries);
public record BackupStatusDto(bool Configured, DateTime? LastRunUtc, bool Ok, string? File, decimal? SizeMb, string? Message);
public record DashboardDto(
    bool EmployeeLinked, int MyPendingLeave, int MyPendingCorrections, int ApprovalsWaiting,
    IReadOnlyList<NameAndFlag> OnLeaveToday, IReadOnlyList<HolidayDto> UpcomingHolidays,
    HeadcountDto? Headcount, AttendanceTodayDto? AttendanceToday, PayrollSummaryDto? Payroll, BackupStatusDto? Backup);

/// <summary>
/// The home dashboard (MVP Step 7). One call; each section is filled only for people allowed to see it:
/// headcount (employees.read), today's attendance (attendance.read), payroll (payroll.read), backup (users.manage).
/// </summary>
public static class DashboardEndpoints
{
    public static RouteGroupBuilder MapDashboardEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/dashboard", Get).WithTags("Dashboard").RequireAuthorization();
        return group;
    }

    private static async Task<IResult> Get(AppDbContext db, CurrentUser me, TimeProvider clock, IConfiguration config)
    {
        var settings = await AttendanceEndpoints.SettingsAsync(db, me.TenantId);
        var tz = AttendanceRules.Zone(settings);
        var today = AttendanceRules.LocalDate(clock.GetUtcNow().UtcDateTime, tz);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var mine = await AttendanceEndpoints.MyEmployeeAsync(db, me);

        // Things waiting for me, and my own open requests
        var leaveQ = db.LeaveRequests.Where(r => r.TenantId == me.TenantId && r.Status == LeaveStatuses.Pending && r.RequestedBy != me.Id);
        var corrQ = db.AttendanceCorrections.Where(c => c.TenantId == me.TenantId && c.Status == CorrectionStatuses.Pending && c.RequestedBy != me.Id);
        if (!me.Has(Permissions.LeaveManage))
            leaveQ = mine is null ? leaveQ.Where(_ => false) : leaveQ.Where(r => db.Employees.Any(e => e.Id == r.EmployeeId && e.ManagerId == mine.Id));
        if (!me.Has(Permissions.AttendanceManage))
            corrQ = mine is null ? corrQ.Where(_ => false) : corrQ.Where(c => db.Employees.Any(e => e.Id == c.EmployeeId && e.ManagerId == mine.Id));
        var approvals = await leaveQ.CountAsync() + await corrQ.CountAsync();
        var myLeave = mine is null ? 0 : await db.LeaveRequests.CountAsync(r => r.EmployeeId == mine.Id && r.Status == LeaveStatuses.Pending);
        var myCorr = mine is null ? 0 : await db.AttendanceCorrections.CountAsync(c => c.EmployeeId == mine.Id && c.Status == CorrectionStatuses.Pending);

        // Everyone sees who is away today (names only) and the next holidays
        var away = await (from r in db.LeaveRequests
                          join e in db.Employees on r.EmployeeId equals e.Id
                          where r.TenantId == me.TenantId && r.Status == LeaveStatuses.Approved && r.FromDate <= today && r.ToDate >= today
                          orderby e.FirstName
                          select new { e.FirstName, e.LastName, r.HalfDay }).ToListAsync();
        var onLeave = away.Select(a => new NameAndFlag(string.IsNullOrWhiteSpace(a.LastName) ? a.FirstName : $"{a.FirstName} {a.LastName}", a.HalfDay)).ToList();
        var holidays = await db.Holidays.Where(h => h.TenantId == me.TenantId && h.Date >= today)
            .OrderBy(h => h.Date).Take(3).Select(h => new HolidayDto(h.Id, h.Date, h.Name, h.Type)).ToListAsync();

        HeadcountDto? headcount = null;
        if (me.Has(Permissions.EmployeesRead))
        {
            var people = await db.Employees.Include(e => e.Department).Where(e => e.TenantId == me.TenantId).ToListAsync();
            var current = people.Where(e => e.Status != EmployeeStatuses.Exited).ToList();
            headcount = new HeadcountDto(
                current.Count(e => e.Status == EmployeeStatuses.Active), current.Count(e => e.Status == EmployeeStatuses.OnNotice),
                people.Count(e => e.DateOfJoining >= monthStart && e.DateOfJoining <= today),
                people.Count(e => e.Status == EmployeeStatuses.Exited && e.ExitDate >= monthStart && e.ExitDate <= today),
                current.GroupBy(e => e.Department?.Name ?? "No department").Select(g => new DepartmentCount(g.Key, g.Count()))
                    .OrderByDescending(d => d.Count).ThenBy(d => d.Department).ToList());
        }

        AttendanceTodayDto? attendance = null;
        if (me.Has(Permissions.AttendanceRead))
        {
            var people = await db.Employees.Where(e => e.TenantId == me.TenantId && e.Status != EmployeeStatuses.Exited && e.DateOfJoining <= today).ToListAsync();
            var days = (await AttendanceEndpoints.DaysForAsync(db, me.TenantId, people, monthStart, today, settings, tz, today, today))
                .Values.Select(d => d.Single()).ToList();
            var holidayName = (await AttendanceEndpoints.HolidaysAsync(db, me.TenantId, today, today)).GetValueOrDefault(today);
            var working = holidayName is null && !AttendanceRules.IsWeeklyOff(today, settings);
            var onLeaveCount = days.Count(d => d.Status is St.Leave or St.UnpaidLeave or St.HalfDayLeave);
            attendance = new AttendanceTodayDto(working, holidayName, days.Count - days.Count(d => d.Status is St.Leave or St.UnpaidLeave),
                days.Count(d => d.CheckIn is not null), days.Count(d => d.Status == St.NotCheckedIn), days.Count(d => d.Late), onLeaveCount);
        }

        PayrollSummaryDto? payroll = null;
        if (me.Has(Permissions.PayrollRead))
        {
            var last = await db.PayrollRuns.Where(r => r.TenantId == me.TenantId).OrderByDescending(r => r.Year).ThenByDescending(r => r.Month).FirstOrDefaultAsync();
            var missing = await db.Employees.CountAsync(e => e.TenantId == me.TenantId && e.Status != EmployeeStatuses.Exited
                                                             && !db.SalaryStructures.Any(s => s.EmployeeId == e.Id));
            if (last is not null)
            {
                var net = await db.Payslips.Where(p => p.RunId == last.Id).SumAsync(p => (decimal?)p.NetPay) ?? 0;
                var count = await db.Payslips.CountAsync(p => p.RunId == last.Id);
                payroll = new PayrollSummaryDto(last.Year, last.Month, last.Status, net, count, missing);
            }
            else payroll = new PayrollSummaryDto(0, 0, "None", 0, 0, missing);
        }

        var backup = me.Has(Permissions.UsersManage) ? ReadBackupStatus(config) : null;

        return Results.Ok(new DashboardDto(mine is not null, myLeave, myCorr, approvals, onLeave, holidays, headcount, attendance, payroll, backup));
    }

    /// <summary>
    /// The nightly backup task writes C:\AakamHRMS\backup-status.json (next to the app folder). Missing file = not set up,
    /// e.g. on a developer PC. The path can be changed with Backup:StatusFile.
    /// </summary>
    public static BackupStatusDto ReadBackupStatus(IConfiguration config)
    {
        var path = config["Backup:StatusFile"] ?? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "backup-status.json"));
        if (!File.Exists(path)) return new BackupStatusDto(false, null, false, null, null, "Backups are not set up on this computer.");
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var root = doc.RootElement;
            DateTime? when = root.TryGetProperty("lastRunUtc", out var w) && w.TryGetDateTime(out var t) ? t : null;
            var ok = root.TryGetProperty("ok", out var o) && o.ValueKind == JsonValueKind.True;
            string? file = root.TryGetProperty("file", out var f) ? f.GetString() : null;
            decimal? size = root.TryGetProperty("sizeMb", out var s) && s.TryGetDecimal(out var mb) ? mb : null;
            string? message = root.TryGetProperty("message", out var m) ? m.GetString() : null;
            // A backup older than two days means the nightly task is not running
            if (ok && when is { } at && DateTime.UtcNow - at > TimeSpan.FromHours(50))
            {
                ok = false;
                message = "The last backup is more than two days old. Check that the PC is on at night and the task is enabled.";
            }
            return new BackupStatusDto(true, when, ok, file, size, message);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new BackupStatusDto(true, null, false, null, null, "The backup status file could not be read.");
        }
    }
}
