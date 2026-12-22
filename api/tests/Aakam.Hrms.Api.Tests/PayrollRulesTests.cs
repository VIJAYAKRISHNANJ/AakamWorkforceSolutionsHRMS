using Aakam.Hrms.Api.Domain;
using Aakam.Hrms.Api.Services;

namespace Aakam.Hrms.Api.Tests;

/// <summary>The pay calculation on its own: days, PF, ESI, professional tax, TDS and amount in words.</summary>
public class PayrollRulesTests
{
    private static readonly PayrollSettings Rates = new(); // PF 12% up to 15,000; ESI 0.75% / 3.25% up to 21,000; PT 200 from 25,000

    private static SalaryStructure Salary(decimal basic, decimal hra, decimal special, decimal tds = 0) =>
        new() { Basic = basic, Hra = hra, SpecialAllowance = special, MonthlyTds = tds };

    [Fact]
    public void A_full_month_pays_the_full_salary_less_pf_and_professional_tax()
    {
        var r = PayrollRules.Calculate(Salary(15000, 6000, 4000), Rates, 30, 30);
        Assert.Equal(25000m, r.Gross);
        Assert.Equal(1800m, r.PfEmployee);      // 12% of 15,000
        Assert.Equal(1800m, r.PfEmployer);
        Assert.Equal(0m, r.EsiEmployee);        // gross above 21,000: no ESI
        Assert.Equal(200m, r.ProfessionalTax);  // 25,000 and above
        Assert.Equal(23000m, r.NetPay);
    }

    [Fact]
    public void Loss_of_pay_reduces_every_component_by_the_days_not_paid()
    {
        var r = PayrollRules.Calculate(Salary(15000, 6000, 4000), Rates, 30, 15);
        Assert.Equal((7500m, 3000m, 2000m, 12500m), (r.Basic, r.Hra, r.SpecialAllowance, r.Gross));
        Assert.Equal(900m, r.PfEmployee);
        Assert.Equal(0m, r.ProfessionalTax);   // earned gross below 25,000
        Assert.Equal(11600m, r.NetPay);

        var nothing = PayrollRules.Calculate(Salary(15000, 6000, 4000, tds: 500), Rates, 30, 0);
        Assert.Equal((0m, 0m, 0m), (nothing.Gross, nothing.ProfessionalTax, nothing.PfEmployee));
        Assert.Equal(0m, nothing.NetPay); // never negative, even with TDS set
    }

    [Fact]
    public void Esi_applies_up_to_the_wage_limit_and_rounds_up()
    {
        var r = PayrollRules.Calculate(Salary(10000, 4000, 2001), Rates, 31, 31);
        Assert.Equal(16001m, r.Gross);
        Assert.Equal(121m, r.EsiEmployee);   // 0.75% = 120.0075 → 121
        Assert.Equal(521m, r.EsiEmployer);   // 3.25% = 520.03 → 521
        Assert.Equal(1200m, r.PfEmployee);
        Assert.Equal(16001m - 1200 - 121, r.NetPay);
    }

    [Fact]
    public void Pf_is_capped_at_the_ceiling_unless_paid_on_full_basic()
    {
        Assert.Equal(1800m, PayrollRules.Calculate(Salary(30000, 0, 0), Rates, 30, 30).PfEmployee);
        Assert.Equal(3600m, PayrollRules.Calculate(Salary(30000, 0, 0), new PayrollSettings { PfOnFullBasic = true }, 30, 30).PfEmployee);
        Assert.Equal(0m, PayrollRules.Calculate(new SalaryStructure { Basic = 30000, PfApplicable = false }, Rates, 30, 30).PfEmployee);
    }

    [Fact]
    public void Adjustments_and_typed_tds_change_the_net()
    {
        var r = PayrollRules.Calculate(Salary(15000, 6000, 4000, tds: 1000), Rates, 30, 30, extraEarnings: 2000, otherDeductions: 500, tds: 1500);
        Assert.Equal(27000m, r.Gross);
        Assert.Equal(1500m, r.Tds);
        Assert.Equal(27000m - 1800 - 200 - 1500 - 500, r.NetPay);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(24999, 0)]
    [InlineData(25000, 200)]
    [InlineData(90000, 200)]
    public void Professional_tax_follows_the_slabs(decimal gross, decimal expected) =>
        Assert.Equal(expected, PayrollRules.ProfessionalTax(gross, "0:0,25000:200"));

    [Fact]
    public void Bad_slabs_are_explained()
    {
        Assert.Equal(150m, PayrollRules.ProfessionalTax(12000, "15000:200, 0:0, 10000:150")); // order does not matter
        Assert.Throws<FormatException>(() => PayrollRules.ParseSlabs("25000-200"));
    }

    [Fact]
    public void A_payslip_pdf_is_produced()
    {
        var slip = new Payslip
        {
            EmployeeCode = "EMP0001", EmployeeName = "Priya Raman", Designation = "Recruiter", DateOfJoining = new DateOnly(2024, 4, 1),
            DaysInMonth = 30, PayableDays = 29.5m, LopDays = 0.5m, Basic = 14750, Hra = 5900, SpecialAllowance = 3933, Gross = 24583,
            PfEmployee = 1770, Tds = 0, TotalDeductions = 1770, NetPay = 22813, PfEmployer = 1770, BankAccountNumber = "123456789012",
        };
        var pdf = PayslipPdf.Render(slip, 2026, 11, new PayslipPdf.Company("Aakam Workforce Solution Pvt Ltd", "12 MG Road, Bengaluru", null));
        Assert.Equal("%PDF"u8.ToArray(), pdf[..4]);
        Assert.True(pdf.Length > 1000);
    }

    [Theory]
    [InlineData(23000, "Twenty-Three Thousand Rupees Only")]
    [InlineData(125000, "One Lakh Twenty-Five Thousand Rupees Only")]
    [InlineData(10000101, "One Crore One Hundred One Rupees Only")]
    [InlineData(999.5, "One Thousand Rupees Only")]
    [InlineData(0, "Zero Rupees Only")]
    public void Net_pay_is_written_in_indian_words(decimal amount, string words) =>
        Assert.Equal(words, PayrollRules.AmountInWords(amount));
}
