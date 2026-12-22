using System.Text.RegularExpressions;
using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Services;

/// <summary>Everything an employee record holds except its sign-in account. Used by the form and the Excel import.</summary>
public record EmployeeInput(
    string? EmployeeCode, string? FirstName, string? LastName, string? Gender, DateOnly? DateOfBirth,
    string? MaritalStatus, string? BloodGroup,
    string? WorkEmail, string? PersonalEmail, string? Phone, string? AlternatePhone, string? CurrentAddress, string? PermanentAddress,
    Guid? DepartmentId, Guid? DesignationId, Guid? ManagerId, DateOnly? DateOfJoining, string? EmploymentType, string? Status,
    DateOnly? ExitDate, string? WorkLocation,
    string? BankName, string? BankAccountNumber, string? BankIfsc, string? Pan, string? Uan, string? EsiNumber,
    string? EmergencyContactName, string? EmergencyContactRelation, string? EmergencyContactPhone);

/// <summary>Checks and tidies employee details (Indian formats for PAN, IFSC, UAN and ESI).</summary>
public static partial class EmployeeRules
{
    public static readonly string[] Genders = ["Male", "Female", "Other"];
    public static readonly string[] MaritalStatuses = ["Single", "Married", "Divorced", "Widowed"];
    public static readonly string[] BloodGroups = ["A+", "A-", "B+", "B-", "AB+", "AB-", "O+", "O-"];

    /// <summary>Fields only HR (employees.read) and the employee themself may see.</summary>
    public static readonly string[] SensitiveFields = ["BankAccountNumber", "BankIfsc", "Pan", "Uan", "EsiNumber", "DateOfBirth"];

    /// <summary>
    /// Copies the checked values of <paramref name="input"/> onto <paramref name="e"/> and returns the problems found.
    /// Department, designation, manager and code are checked against the database separately.
    /// </summary>
    public static List<string> Apply(Employee e, EmployeeInput input, DateOnly today)
    {
        var errors = new List<string>();
        string? Text(string? value, string label, int max)
        {
            var v = Clean(value);
            if (v?.Length > max) errors.Add($"{label} can be at most {max} characters.");
            return v;
        }
        string? Pick(string? value, string[] allowed, string label)
        {
            var v = Clean(value);
            if (v is null) return null;
            var match = allowed.FirstOrDefault(a => a.Equals(v, StringComparison.OrdinalIgnoreCase)
                                                    || a.Replace(" ", "").Equals(v.Replace(" ", ""), StringComparison.OrdinalIgnoreCase));
            if (match is null) errors.Add($"{label} must be one of: {string.Join(", ", allowed)}.");
            return match;
        }
        string? Email(string? value, string label)
        {
            var v = Clean(value);
            if (v is not null && (!v.Contains('@') || v.Length > 256 || v.Contains(' '))) errors.Add($"{label} is not a valid email address.");
            return v?.ToLowerInvariant();
        }
        string? Phone(string? value, string label)
        {
            var v = Clean(value);
            if (v is null) return null;
            v = PhoneNoise().Replace(v, "");
            if (!PhoneRx().IsMatch(v)) errors.Add($"{label} should be 10 to 15 digits, optionally starting with +.");
            return v;
        }
        string? Pattern(string? value, Regex rx, string message, bool stripSpaces = true)
        {
            var v = Clean(value)?.ToUpperInvariant();
            if (v is not null && stripSpaces) v = v.Replace(" ", "");
            if (v is not null && !rx.IsMatch(v)) errors.Add(message);
            return v;
        }

        var first = Clean(input.FirstName);
        if (first is null) errors.Add("First name is required.");
        else if (first.Length > 100) errors.Add("First name can be at most 100 characters.");
        e.FirstName = first ?? "";
        e.LastName = Text(input.LastName, "Last name", 100);
        e.Gender = Pick(input.Gender, Genders, "Gender");
        e.MaritalStatus = Pick(input.MaritalStatus, MaritalStatuses, "Marital status");
        e.BloodGroup = Pick(input.BloodGroup, BloodGroups, "Blood group");

        e.DateOfBirth = input.DateOfBirth;
        if (input.DateOfBirth is { } dob && (dob.Year < 1920 || dob > today.AddYears(-14)))
            errors.Add("Date of birth looks wrong: the employee must be at least 14 years old.");

        e.WorkEmail = Email(input.WorkEmail, "Work email");
        e.PersonalEmail = Email(input.PersonalEmail, "Personal email");
        e.Phone = Phone(input.Phone, "Phone");
        e.AlternatePhone = Phone(input.AlternatePhone, "Alternate phone");
        e.CurrentAddress = Text(input.CurrentAddress, "Current address", 500);
        e.PermanentAddress = Text(input.PermanentAddress, "Permanent address", 500);

        if (input.DateOfJoining is not { } doj) errors.Add("Date of joining is required.");
        else if (doj.Year < 1950 || doj > today.AddYears(1)) errors.Add("Date of joining looks wrong.");
        else e.DateOfJoining = doj;
        if (input.DateOfBirth is { } b && input.DateOfJoining is { } j && b >= j) errors.Add("Date of birth must be before the date of joining.");

        e.EmploymentType = Pick(input.EmploymentType, EmploymentTypes.All, "Employment type") ?? EmploymentTypes.Permanent;
        var status = Pick(input.Status, EmployeeStatuses.All, "Status") ?? EmployeeStatuses.Active;
        e.Status = status;
        e.ExitDate = status == EmployeeStatuses.Active ? null : input.ExitDate;
        if (status == EmployeeStatuses.Exited && input.ExitDate is null) errors.Add("Enter the last working day for an employee who has left.");
        if (e.ExitDate is { } exit && input.DateOfJoining is { } joined && exit < joined) errors.Add("The last working day cannot be before the date of joining.");
        e.WorkLocation = Text(input.WorkLocation, "Work location", 100);

        e.BankName = Text(input.BankName, "Bank name", 100);
        e.BankAccountNumber = Pattern(input.BankAccountNumber, BankAccountRx(), "A bank account number has 9 to 18 digits.");
        e.BankIfsc = Pattern(input.BankIfsc, IfscRx(), "An IFSC has 11 characters, like SBIN0001234 (the 5th is a zero).");
        e.Pan = Pattern(input.Pan, PanRx(), "A PAN looks like ABCDE1234F (5 letters, 4 digits, 1 letter).");
        e.Uan = Pattern(input.Uan, UanRx(), "A UAN has 12 digits.");
        e.EsiNumber = Pattern(input.EsiNumber, EsiRx(), "An ESI number has 10 or 17 digits.");

        e.EmergencyContactName = Text(input.EmergencyContactName, "Emergency contact name", 100);
        e.EmergencyContactRelation = Text(input.EmergencyContactRelation, "Emergency contact relation", 50);
        e.EmergencyContactPhone = Phone(input.EmergencyContactPhone, "Emergency contact phone");
        return errors;
    }

    /// <summary>Upper-cased code, or null when blank. Adds a problem if it has the wrong shape.</summary>
    public static string? NormalizeCode(string? code, List<string> errors)
    {
        var c = Clean(code)?.ToUpperInvariant();
        if (c is not null && !CodeRx().IsMatch(c)) errors.Add("An employee code has letters, digits or hyphens (up to 20), like EMP0001.");
        return c;
    }

    /// <summary>The next free code of the form EMP0001, after both saved codes and ones already taken in this batch.</summary>
    public static async Task<Func<string>> CodeAllocatorAsync(AppDbContext db, Guid tenantId, ISet<string>? takenInBatch = null)
    {
        var codes = await db.Employees.Where(x => x.TenantId == tenantId && x.EmployeeCode.StartsWith("EMP"))
            .Select(x => x.EmployeeCode).ToListAsync();
        var next = codes.Select(c => int.TryParse(c[3..], out var n) ? n : 0).DefaultIfEmpty(0).Max() + 1;
        return () =>
        {
            string code;
            do code = $"EMP{next++:D4}";
            while (takenInBatch?.Contains(code) == true);
            return code;
        };
    }

    /// <summary>True when making <paramref name="managerId"/> the manager of <paramref name="employeeId"/> would form a loop.</summary>
    public static async Task<bool> CreatesLoopAsync(AppDbContext db, Guid employeeId, Guid managerId)
    {
        var current = (Guid?)managerId;
        for (var depth = 0; current is not null && depth < 100; depth++)
        {
            if (current == employeeId) return true;
            current = await db.Employees.Where(x => x.Id == current).Select(x => x.ManagerId).FirstOrDefaultAsync();
        }
        return false;
    }

    /// <summary>Shows only the last 4 characters, for audit entries.</summary>
    public static string? Mask(string? value) =>
        value is null ? null : value.Length <= 4 ? new string('•', value.Length) : new string('•', value.Length - 4) + value[^4..];

    public static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    [GeneratedRegex(@"[\s\-()]")] private static partial Regex PhoneNoise();
    [GeneratedRegex(@"^\+?[0-9]{10,15}$")] private static partial Regex PhoneRx();
    [GeneratedRegex("^[0-9]{9,18}$")] private static partial Regex BankAccountRx();
    [GeneratedRegex("^[A-Z]{4}0[A-Z0-9]{6}$")] private static partial Regex IfscRx();
    [GeneratedRegex("^[A-Z]{5}[0-9]{4}[A-Z]$")] private static partial Regex PanRx();
    [GeneratedRegex("^[0-9]{12}$")] private static partial Regex UanRx();
    [GeneratedRegex("^([0-9]{10}|[0-9]{17})$")] private static partial Regex EsiRx();
    [GeneratedRegex("^[A-Z0-9][A-Z0-9-]{0,19}$")] private static partial Regex CodeRx();
}
