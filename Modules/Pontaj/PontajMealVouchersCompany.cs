using System.Globalization;
using BlazorStoc.Services;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace BlazorStoc.Modules.Pontaj;

/// <summary>One position that generates meal vouchers, with its worked days and vouchers of a month.</summary>
public sealed record PontajMealVoucherRow(PontajEmployee Employee, int WorkedDays)
{
    public int Vouchers => WorkedDays;
}

/// <summary>The meal vouchers of the whole firm for one month (PROP-0079): the positions that generate vouchers and are listed in the month, in the order of the timesheet.</summary>
public sealed record PontajMealVoucherCompanyMonth(int Year, int Month, int WorkingDays, IReadOnlyList<PontajMealVoucherRow> Rows)
{
    public int EmployeeCount => Rows.Count;
    public int Vouchers => Rows.Sum(row => row.Vouchers);
    public int WorkedDays => Rows.Sum(row => row.WorkedDays);
}

public sealed record PontajMealVoucherCompanyReport(string CompanyName, DateTime Generated, PontajMealVoucherCompanyMonth Month)
{
    /// <summary>"Company-Situatie bonuri de masa-MM-YYYY".</summary>
    public string FileStem => PontajMealVouchersCompany.FileStem(CompanyName, Month.Year, Month.Month);
}

public static class PontajMealVouchersCompany
{
    public static async Task<IReadOnlyList<PontajMealVoucherCompanyMonth>> LoadYearAsync(IPontajRepository repository, int year, CancellationToken cancellationToken = default)
    {
        var employees = (await repository.GetEmployeesAsync(cancellationToken).ConfigureAwait(false)).Where(employee => employee.MealVouchers).ToList();
        var types = await repository.GetDayTypesAsync(cancellationToken).ConfigureAwait(false);
        var days = await repository.GetDaysAsync(new DateOnly(year, 1, 1), new DateOnly(year, 12, 31), null, cancellationToken).ConfigureAwait(false);
        var calendar = await repository.GetCalendarAsync(year, cancellationToken).ConfigureAwait(false);
        var holidays = calendar.Select(day => day.Date).ToHashSet();
        return [.. Enumerable.Range(1, 12).Select(month =>
        {
            var first = new DateOnly(year, month, 1);
            var working = PontajRules.Days(first, first.AddMonths(1).AddDays(-1)).Count(day => !PontajRules.IsWeekend(day) && !holidays.Contains(day));
            var rows = employees.Where(employee => employee.IsListedIn(year, month))
                .Select(employee => new PontajMealVoucherRow(employee, PontajMealVouchers.Compute(employee, year, month, types, days, calendar).WorkedDays)).ToList();
            return new PontajMealVoucherCompanyMonth(year, month, working, rows);
        })];
    }

    public static async Task<PontajMealVoucherCompanyReport?> LoadAsync(IPontajRepository repository, int year, int month, string companyName, DateTime? generated = null, CancellationToken cancellationToken = default)
    {
        if (month is < 1 or > 12) return null;
        var months = await LoadYearAsync(repository, year, cancellationToken).ConfigureAwait(false);
        return new(companyName, generated ?? DateTime.Now, months[month - 1]);
    }

    internal static string FileStem(string companyName, int year, int month)
    {
        var plain = new string((companyName ?? "").Normalize(System.Text.NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        var clean = string.Concat(plain.Where(c => !Path.GetInvalidFileNameChars().Contains(c) && c != '-')).Trim();
        return $"{(clean.Length == 0 ? "Firma" : clean)}-Situatie bonuri de masa-{month:00}-{year:0000}";
    }

    private static string Who(PontajEmployee employee) => employee.JobTitle.Length == 0 ? employee.FullName : $"{employee.FullName} · {employee.JobTitle}";

    public static byte[] BuildExcel(PontajMealVoucherCompanyReport report)
    {
        var sheet = new PontajMonthExcel.Sheet();
        var title = sheet.Style(bold: true, size: 14);
        var header = sheet.Style(bold: true, fill: "E6EEEB", border: true);
        var headerCenter = sheet.Style(bold: true, fill: "E6EEEB", border: true, center: true);
        var cell = sheet.Style(border: true);
        var number = sheet.Style(border: true, center: true);
        var total = sheet.Style(bold: true, fill: "E3F1EC", border: true, center: true);
        var totalLabel = sheet.Style(bold: true, fill: "E3F1EC", border: true);
        sheet.Width(1, 8); sheet.Width(2, 34); sheet.Width(3, 26); sheet.Width(4, 14); sheet.Width(5, 16);
        var month = report.Month;
        sheet.Text(1, 1, $"Situație bonuri de masă – {PontajRules.MonthName(month.Month)} {month.Year}", title);
        sheet.Text(2, 1, report.CompanyName, cell);
        sheet.Text(3, 1, $"Zile lucrătoare în lună: {month.WorkingDays}", cell);
        sheet.Text(5, 1, "Nr.", headerCenter); sheet.Text(5, 2, "Angajat", header); sheet.Text(5, 3, "Funcție", header); sheet.Text(5, 4, "Zile lucrate", headerCenter); sheet.Text(5, 5, "Bonuri de masă", headerCenter);
        var row = 6; var index = 0;
        foreach (var item in month.Rows)
        {
            sheet.Number(row, 1, ++index, number); sheet.Text(row, 2, item.Employee.FullName, cell); sheet.Text(row, 3, item.Employee.JobTitle, cell);
            sheet.Number(row, 4, item.WorkedDays, number); sheet.Number(row, 5, item.Vouchers, number); row++;
        }
        sheet.Text(row, 1, "", totalLabel); sheet.Text(row, 2, "Total", totalLabel); sheet.Text(row, 3, "", totalLabel); sheet.Number(row, 4, month.WorkedDays, total); sheet.Number(row, 5, month.Vouchers, total);
        return sheet.ToWorkbook("Bonuri de masă");
    }

    private static readonly bool FontResolverReady = PdfFonts.EnsureResolver();

    public static byte[] BuildPdf(PontajMealVoucherCompanyReport report)
    {
        _ = FontResolverReady;
        var titleFont = new XFont(PdfFonts.FamilyName, 15, XFontStyleEx.Bold);
        var bold = new XFont(PdfFonts.FamilyName, 10, XFontStyleEx.Bold);
        var body = new XFont(PdfFonts.FamilyName, 10, XFontStyleEx.Regular);
        var small = new XFont(PdfFonts.FamilyName, 8, XFontStyleEx.Regular);
        var ink = new XSolidBrush(XColors.Black);
        var muted = new XSolidBrush(XColor.FromArgb(90, 100, 96));
        var rule = new XPen(XColor.FromArgb(150, 160, 156), 0.5);
        var head = new XSolidBrush(XColor.FromArgb(230, 238, 235));
        var month = report.Month;
        using var document = new PdfDocument();
        PdfPage page = null!; XGraphics g = null!; double y = 0;
        const double margin = 40, rowHeight = 20;
        double[] cols = [0, 30, 240, 320, 420];
        void NewPage() { g?.Dispose(); page = document.AddPage(); page.Size = PdfSharp.PageSize.A4; g = XGraphics.FromPdfPage(page); y = margin; }
        double width() => page.Width.Point - 2 * margin;
        void Cells(string[] texts, XFont font, XBrush? fill)
        {
            g.DrawRectangle(rule, fill ?? XBrushes.White, margin, y, width(), rowHeight);
            for (var index = 0; index < texts.Length; index++) g.DrawString(texts[index], font, ink, margin + cols[index] + 6, y + 13.5);
            y += rowHeight;
        }
        NewPage();
        if (!string.IsNullOrWhiteSpace(report.CompanyName)) { g.DrawString(report.CompanyName.Trim(), bold, ink, margin, y + 10); y += 18; }
        g.DrawString($"Situație bonuri de masă – {PontajRules.MonthName(month.Month)} {month.Year}", titleFont, ink, margin, y + 14); y += 26;
        g.DrawString($"Zile lucrătoare în lună: {month.WorkingDays} · angajați cu bon de masă: {month.EmployeeCount} · total bonuri: {month.Vouchers}", body, muted, margin, y + 10);
        g.DrawString($"generat la {PontajRules.DisplayDate(DateOnly.FromDateTime(report.Generated))} {report.Generated:HH:mm}", small, muted, page.Width.Point - margin - 110, y - 12); y += 22;
        string[] heads = ["NR.", "ANGAJAT", "FUNCȚIE", "ZILE LUCRATE", "BONURI DE MASĂ"];
        Cells(heads, bold, head);
        var index2 = 0;
        foreach (var item in month.Rows)
        {
            if (y + rowHeight > page.Height.Point - margin - rowHeight) { NewPage(); Cells(heads, bold, head); }
            Cells([(++index2).ToString(CultureInfo.InvariantCulture), item.Employee.FullName, item.Employee.JobTitle, item.WorkedDays.ToString(CultureInfo.InvariantCulture), item.Vouchers.ToString(CultureInfo.InvariantCulture)], body, null);
        }
        if (month.Rows.Count == 0) g.DrawString("Nu există angajați cu bon de masă în această lună.", body, muted, margin, y + 14);
        else Cells(["", "Total", "", month.WorkedDays.ToString(CultureInfo.InvariantCulture), month.Vouchers.ToString(CultureInfo.InvariantCulture)], bold, new XSolidBrush(XColor.FromArgb(227, 241, 236)));
        g.Dispose();
        using var stream = new MemoryStream();
        document.Save(stream, false);
        return stream.ToArray();
    }
}
