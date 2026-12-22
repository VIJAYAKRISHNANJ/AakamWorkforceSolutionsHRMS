using System.Globalization;
using System.Text;
using Aakam.Hrms.Api.Domain;

namespace Aakam.Hrms.Api.Services;

public record PayResult(
    decimal Basic, decimal Hra, decimal SpecialAllowance, decimal OtherAllowance, decimal ExtraEarnings, decimal Gross,
    decimal PfEmployee, decimal EsiEmployee, decimal ProfessionalTax, decimal Tds, decimal OtherDeductions,
    decimal TotalDeductions, decimal NetPay, decimal PfEmployer, decimal EsiEmployer);

/// <summary>
/// The pay calculation (MVP Step 6). Pure functions, so every rule has a test.
/// <list type="bullet">
/// <item>Each component is paid for the payable days: full amount × payable days ÷ days in the month, to the rupee.</item>
/// <item>PF: rate × earned basic (capped at the wage ceiling unless PF is on full basic), for employee and employer.</item>
/// <item>ESI: only when the full monthly gross is within the limit; rate × earned gross, rounded up to the rupee.</item>
/// <item>Professional tax: the slab for the earned gross; nothing when nothing is earned.</item>
/// <item>Net pay = gross − PF − ESI − PT − TDS − other deductions, never below zero.</item>
/// </list>
/// </summary>
public static class PayrollRules
{
    public static decimal Rupees(decimal x) => Math.Round(x, 0, MidpointRounding.AwayFromZero);

    public static PayResult Calculate(SalaryStructure s, PayrollSettings ps, int daysInMonth, decimal payableDays,
        decimal extraEarnings = 0, decimal otherDeductions = 0, decimal? tds = null)
    {
        var ratio = daysInMonth <= 0 ? 0 : Math.Clamp(payableDays / daysInMonth, 0, 1);
        decimal Earn(decimal full) => Rupees(full * ratio);

        var basic = Earn(s.Basic);
        var hra = Earn(s.Hra);
        var special = Earn(s.SpecialAllowance);
        var other = Earn(s.OtherAllowance);
        var extra = Rupees(Math.Max(0, extraEarnings));
        var gross = basic + hra + special + other + extra;

        decimal pfEmp = 0, pfEr = 0;
        if (s.PfApplicable && basic > 0)
        {
            var pfWage = ps.PfOnFullBasic ? basic : Math.Min(basic, ps.PfWageCeiling);
            pfEmp = Rupees(pfWage * ps.PfEmployeeRate / 100);
            pfEr = Rupees(pfWage * ps.PfEmployerRate / 100);
        }

        decimal esiEmp = 0, esiEr = 0;
        if (s.EsiApplicable && s.MonthlyGross <= ps.EsiWageLimit && gross > 0)
        {
            esiEmp = Math.Ceiling(gross * ps.EsiEmployeeRate / 100);
            esiEr = Math.Ceiling(gross * ps.EsiEmployerRate / 100);
        }

        var pt = s.PtApplicable && gross > 0 ? ProfessionalTax(gross, ps.ProfessionalTaxSlabs) : 0;
        var tdsAmount = Rupees(Math.Max(0, tds ?? s.MonthlyTds));
        var otherDed = Rupees(Math.Max(0, otherDeductions));

        var deductions = pfEmp + esiEmp + pt + tdsAmount + otherDed;
        var net = Math.Max(0, gross - deductions);
        return new PayResult(basic, hra, special, other, extra, gross, pfEmp, esiEmp, pt, tdsAmount, otherDed,
            deductions, net, pfEr, esiEr);
    }

    /// <summary>"0:0,25000:200" → the amount of the highest slab whose start is at most the gross.</summary>
    public static decimal ProfessionalTax(decimal gross, string slabs) =>
        ParseSlabs(slabs).Where(x => x.From <= gross).Select(x => x.Amount).LastOrDefault();

    /// <summary>Slabs sorted by start; null if the text is not valid.</summary>
    public static List<(decimal From, decimal Amount)> ParseSlabs(string? slabs)
    {
        var list = new List<(decimal, decimal)>();
        foreach (var part in (slabs ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var bits = part.Split(':');
            if (bits.Length != 2
                || !decimal.TryParse(bits[0], NumberStyles.Number, CultureInfo.InvariantCulture, out var from)
                || !decimal.TryParse(bits[1], NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)
                || from < 0 || amount < 0)
                throw new FormatException($"\"{part}\" is not a slab. Write each slab as from:amount, e.g. 25000:200.");
            list.Add((from, amount));
        }
        return list.OrderBy(x => x.Item1).ToList();
    }

    /// <summary>Indian number words: 125000 → "One Lakh Twenty-Five Thousand Rupees Only".</summary>
    public static string AmountInWords(decimal amount)
    {
        var n = (long)Rupees(amount);
        if (n == 0) return "Zero Rupees Only";
        string[] ones = ["", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve",
            "Thirteen", "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen"];
        string[] tens = ["", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety"];
        string Two(long x) => x < 20 ? ones[x] : tens[x / 10] + (x % 10 > 0 ? "-" + ones[x % 10] : "");
        string Three(long x) => x >= 100 ? ones[x / 100] + " Hundred" + (x % 100 > 0 ? " " + Two(x % 100) : "") : Two(x);

        var parts = new List<string>();
        void Add(long value, string unit)
        {
            if (value > 0) parts.Add(Three(value) + (unit.Length > 0 ? " " + unit : ""));
        }
        Add(n / 10000000, "Crore");
        Add(n / 100000 % 100, "Lakh");
        Add(n / 1000 % 100, "Thousand");
        Add(n % 1000, "");
        var sb = new StringBuilder(string.Join(" ", parts));
        return sb.Append(" Rupees Only").ToString();
    }
}
