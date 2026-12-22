using System.Globalization;
using Aakam.Hrms.Api.Domain;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;

namespace Aakam.Hrms.Api.Services;

/// <summary>Builds a one-page payslip PDF (MVP Step 6) with PDFsharp/MigraDoc (MIT licence).</summary>
public static class PayslipPdf
{
    private const string Font = "PayslipFont";
    private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");
    private static readonly Color Brand = new(0x4F, 0x46, 0xE5);
    private static readonly Color Shade = new(0xEE, 0xF2, 0xFF);
    private static readonly Lock Gate = new();
    private static bool _fontsReady;

    public record Company(string LegalName, string? Address, string? LogoDataUrl);

    public static byte[] Render(Payslip p, int year, int month, Company company)
    {
        EnsureFonts();
        var doc = new Document();
        doc.Info.Title = $"Payslip {p.EmployeeCode} {year}-{month:D2}";
        var normal = doc.Styles[StyleNames.Normal]!;
        normal.Font.Name = Font;
        normal.Font.Size = 9;

        var section = doc.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.TopMargin = Unit.FromCentimeter(1.5);
        section.PageSetup.BottomMargin = Unit.FromCentimeter(1.5);
        section.PageSetup.LeftMargin = Unit.FromCentimeter(1.8);
        section.PageSetup.RightMargin = Unit.FromCentimeter(1.8);

        // Header: logo, company, title
        // Header: logo (if any), company, title. Without a logo the text starts at the left margin.
        var logo = LogoSource(company.LogoDataUrl);
        var head = section.AddTable();
        if (logo is not null) head.AddColumn(Unit.FromCentimeter(3));
        head.AddColumn(Unit.FromCentimeter(logo is null ? 17.4 : 14.4));
        var hr = head.AddRow();
        if (logo is not null)
        {
            var img = hr.Cells[0].AddImage(logo);
            img.LockAspectRatio = true;
            img.Height = Unit.FromCentimeter(1.6);
        }
        var text = hr.Cells[logo is null ? 0 : 1];
        var name = text.AddParagraph(company.LegalName);
        name.Format.Font.Size = 14;
        name.Format.Font.Bold = true;
        if (!string.IsNullOrWhiteSpace(company.Address)) text.AddParagraph(company.Address).Format.Font.Color = Colors.DimGray;
        var title = text.AddParagraph($"Payslip for {new DateTime(year, month, 1).ToString("MMMM yyyy", CultureInfo.InvariantCulture)}");
        title.Format.Font.Size = 11;
        title.Format.Font.Bold = true;
        title.Format.Font.Color = Brand;
        title.Format.SpaceBefore = Unit.FromPoint(4);
        section.AddParagraph().Format.SpaceAfter = Unit.FromPoint(8);

        // Employee details: two label/value pairs per row
        var details = section.AddTable();
        details.Borders.Color = Colors.LightGray;
        details.Borders.Width = 0.5;
        foreach (var w in new[] { 3.2, 5.5, 3.2, 5.5 }) details.AddColumn(Unit.FromCentimeter(w));
        (string, string?)[] facts =
        [
            ("Employee", p.EmployeeName), ("Employee code", p.EmployeeCode),
            ("Designation", p.Designation), ("Department", p.Department),
            ("Date of joining", p.DateOfJoining.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)), ("PAN", p.Pan),
            ("UAN", p.Uan), ("ESI number", p.EsiNumber),
            ("Bank", p.BankName), ("Account", Mask(p.BankAccountNumber)),
            ("Days in month", p.DaysInMonth.ToString(CultureInfo.InvariantCulture)), ("Paid days", Days(p.PayableDays)),
            ("Loss of pay days", Days(p.LopDays)), ("", ""),
        ];
        for (var i = 0; i < facts.Length; i += 2)
        {
            var row = details.AddRow();
            row.TopPadding = row.BottomPadding = Unit.FromPoint(3);
            Label(row.Cells[0], facts[i].Item1);
            row.Cells[1].AddParagraph(facts[i].Item2 ?? "—");
            Label(row.Cells[2], facts[i + 1].Item1);
            row.Cells[3].AddParagraph(facts[i + 1].Item2 ?? (facts[i + 1].Item1.Length > 0 ? "—" : ""));
        }
        section.AddParagraph().Format.SpaceAfter = Unit.FromPoint(10);

        // Earnings and deductions side by side
        var money = section.AddTable();
        money.Borders.Color = Colors.LightGray;
        money.Borders.Width = 0.5;
        foreach (var w in new[] { 5.2, 3.5, 5.2, 3.5 }) money.AddColumn(Unit.FromCentimeter(w));
        var mh = money.AddRow();
        mh.Shading.Color = Shade;
        mh.Format.Font.Bold = true;
        mh.TopPadding = mh.BottomPadding = Unit.FromPoint(4);
        mh.Cells[0].AddParagraph("Earnings");
        Right(mh.Cells[1], "Amount (Rs.)");
        mh.Cells[2].AddParagraph("Deductions");
        Right(mh.Cells[3], "Amount (Rs.)");

        var earnings = new List<(string, decimal)> { ("Basic", p.Basic), ("House rent allowance", p.Hra), ("Special allowance", p.SpecialAllowance) };
        if (p.OtherAllowance != 0 || p.FullOther != 0) earnings.Add(("Other allowance", p.OtherAllowance));
        if (p.ExtraEarnings != 0) earnings.Add(("Additional earnings", p.ExtraEarnings));
        var deductions = new List<(string, decimal)> { ("Provident fund", p.PfEmployee), ("ESI", p.EsiEmployee), ("Professional tax", p.ProfessionalTax), ("Income tax (TDS)", p.Tds) };
        if (p.OtherDeductions != 0) deductions.Add(("Other deductions", p.OtherDeductions));

        for (var i = 0; i < Math.Max(earnings.Count, deductions.Count); i++)
        {
            var row = money.AddRow();
            row.TopPadding = row.BottomPadding = Unit.FromPoint(3);
            if (i < earnings.Count) { row.Cells[0].AddParagraph(earnings[i].Item1); Right(row.Cells[1], Amount(earnings[i].Item2)); }
            if (i < deductions.Count) { row.Cells[2].AddParagraph(deductions[i].Item1); Right(row.Cells[3], Amount(deductions[i].Item2)); }
        }
        var tot = money.AddRow();
        tot.Format.Font.Bold = true;
        tot.TopPadding = tot.BottomPadding = Unit.FromPoint(4);
        tot.Cells[0].AddParagraph("Gross earnings");
        Right(tot.Cells[1], Amount(p.Gross));
        tot.Cells[2].AddParagraph("Total deductions");
        Right(tot.Cells[3], Amount(p.TotalDeductions));

        // Net pay
        section.AddParagraph().Format.SpaceAfter = Unit.FromPoint(8);
        var net = section.AddTable();
        net.AddColumn(Unit.FromCentimeter(8.7));
        net.AddColumn(Unit.FromCentimeter(8.7));
        var nr = net.AddRow();
        nr.Shading.Color = Shade;
        nr.TopPadding = nr.BottomPadding = Unit.FromPoint(6);
        var np = nr.Cells[0].AddParagraph("Net pay");
        np.Format.Font.Bold = true;
        np.Format.Font.Size = 11;
        np.Format.LeftIndent = Unit.FromPoint(4);
        var nv = Right(nr.Cells[1], "Rs. " + Amount(p.NetPay));
        nv.Format.Font.Bold = true;
        nv.Format.Font.Size = 11;
        nv.Format.RightIndent = Unit.FromPoint(4);
        var words = section.AddParagraph(PayrollRules.AmountInWords(p.NetPay));
        words.Format.SpaceBefore = Unit.FromPoint(4);
        words.Format.Font.Italic = false;

        if (!string.IsNullOrWhiteSpace(p.Note))
        {
            var note = section.AddParagraph("Note: " + p.Note);
            note.Format.SpaceBefore = Unit.FromPoint(8);
        }
        if (p.PfEmployer + p.EsiEmployer > 0)
        {
            var er = section.AddParagraph($"Employer contributions (not deducted from pay): PF Rs. {Amount(p.PfEmployer)}, ESI Rs. {Amount(p.EsiEmployer)}.");
            er.Format.SpaceBefore = Unit.FromPoint(8);
            er.Format.Font.Color = Colors.DimGray;
        }
        var foot = section.AddParagraph("This is a computer-generated payslip and does not need a signature.");
        foot.Format.SpaceBefore = Unit.FromPoint(16);
        foot.Format.Font.Size = 8;
        foot.Format.Font.Color = Colors.Gray;

        var renderer = new PdfDocumentRenderer { Document = doc };
        renderer.RenderDocument();
        using var ms = new MemoryStream();
        renderer.PdfDocument.Save(ms, false);
        return ms.ToArray();
    }

    public static string Amount(decimal x) => x.ToString("#,##0.00", India);
    private static string Days(decimal d) => d.ToString("0.#", CultureInfo.InvariantCulture);
    private static string? Mask(string? acct) => acct is null ? null : acct.Length <= 4 ? acct : new string('X', acct.Length - 4) + acct[^4..];

    private static void Label(Cell cell, string text)
    {
        var para = cell.AddParagraph(text);
        para.Format.Font.Color = Colors.DimGray;
    }

    private static Paragraph Right(Cell cell, string text)
    {
        var para = cell.AddParagraph(text);
        para.Format.Alignment = ParagraphAlignment.Right;
        return para;
    }

    /// <summary>MigraDoc accepts PNG and JPEG as "base64:..." sources; other formats are left out.</summary>
    private static string? LogoSource(string? dataUrl)
    {
        if (string.IsNullOrEmpty(dataUrl)) return null;
        foreach (var prefix in new[] { "data:image/png;base64,", "data:image/jpeg;base64," })
            if (dataUrl.StartsWith(prefix, StringComparison.Ordinal)) return "base64:" + dataUrl[prefix.Length..];
        return null;
    }

    private static void EnsureFonts()
    {
        if (_fontsReady) return;
        lock (Gate)
        {
            if (_fontsReady) return;
            GlobalFontSettings.FontResolver ??= new SystemFontResolver();
            _fontsReady = true;
        }
    }

    /// <summary>Uses a regular and a bold sans-serif font that ships with Windows or common Linux images (no download needed).</summary>
    private sealed class SystemFontResolver : IFontResolver
    {
        private static readonly (string Regular, string Bold)[] Candidates =
        [
            (@"C:\Windows\Fonts\arial.ttf", @"C:\Windows\Fonts\arialbd.ttf"),
            (@"C:\Windows\Fonts\segoeui.ttf", @"C:\Windows\Fonts\segoeuib.ttf"),
            ("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"),
            ("/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf", "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf"),
            ("/usr/share/fonts/liberation-sans/LiberationSans-Regular.ttf", "/usr/share/fonts/liberation-sans/LiberationSans-Bold.ttf"),
        ];

        private readonly (string Regular, string Bold) _files = Candidates.FirstOrDefault(c => File.Exists(c.Regular) && File.Exists(c.Bold)) is { Regular: not null } found
            ? found
            : throw new InvalidOperationException("No usable font for payslips was found (looked for Arial, Segoe UI, DejaVu Sans and Liberation Sans).");

        public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic) =>
            new(bold ? "payslip-bold" : "payslip-regular", false, italic);

        public byte[]? GetFont(string faceName) => File.ReadAllBytes(faceName == "payslip-bold" ? _files.Bold : _files.Regular);
    }
}
