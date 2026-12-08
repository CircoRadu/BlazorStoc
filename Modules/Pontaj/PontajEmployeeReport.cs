using System.Globalization;
using BlazorStoc.Services;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace BlazorStoc.Modules.Pontaj;

/// <summary>The balances and the leave of one employee, as printed and exported from the page "Sold angajat": the summary, the days to recover, the days worked extra and the leave of one year (PROP, 08.12.2026).</summary>
public sealed record PontajEmployeeReport(PontajEmployee Employee, int Year, string CompanyName, DateTime Generated, decimal OpenToRecover, decimal OpenExtra,
    IReadOnlyList<PontajBalance> ToRecover, IReadOnlyList<PontajBalance> Extra, PontajLeaveSummary? Leave)
{
    public decimal Net => OpenExtra - OpenToRecover;

    public static async Task<PontajEmployeeReport?> LoadAsync(IPontajRepository repository, int employeeId, int year, string companyName, DateTime? generated = null, CancellationToken cancellationToken = default)
    {
        var employee = (await repository.GetEmployeesAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(item => item.Id == employeeId);
        if (employee is null) return null;
        var balances = (await repository.GetBalancesAsync(null, cancellationToken).ConfigureAwait(false)).Where(item => item.EmployeeId == employeeId).OrderBy(item => item.Date).ToList();
        var summary = PontajRules.Balances([employee], balances)[0];
        var leave = (await repository.GetLeaveAsync(year, employeeId, cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        return new PontajEmployeeReport(employee, year, companyName, generated ?? DateTime.Now, summary.OpenToRecover, summary.OpenExtra,
            [.. balances.Where(item => item.Kind == PontajBalanceKinds.ToRecover)], [.. balances.Where(item => item.Kind == PontajBalanceKinds.ExtraWorked)], leave);
    }

    internal string FileStem => $"sold-{Slug(Employee.FullName)}-{Year}";

    internal static string Slug(string text)
    {
        var chars = text.Normalize(System.Text.NormalizationForm.FormD).Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .Select(c => char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-').ToArray();
        return string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>One line for a balance entry: the hours, the state and the dates it was recovered / compensated on.</summary>
    internal static string StateText(PontajBalance item) =>
        item.IsOpen ? "Deschis" : $"{PontajBalanceKinds.StateLabel(item.Kind, item.State)}{(item.Settlements.Count > 0 ? ": " + string.Join(", ", item.Settlements.Select(settlement => $"{PontajRules.DisplayDate(settlement.Date)} ({Hours(settlement.Hours)} h)")) : "")}";

    internal static string Hours(decimal hours) => hours.ToString("0.##", CultureInfo.GetCultureInfo("ro-RO"));
    internal static string Days(decimal days) => PontajLeaveRules.DaysText(days);
}

/// <summary>The report of the employee as an Excel workbook: one sheet with the summary, the two lists of balances and the leave of the year, written with the same minimal OOXML writer as the monthly pontaj.</summary>
public static class PontajEmployeeExcel
{
    public static byte[] Build(PontajEmployeeReport report)
    {
        var sheet = new PontajMonthExcel.Sheet();
        var title = sheet.Style(bold: true, size: 14);
        var section = sheet.Style(bold: true, size: 12);
        var header = sheet.Style(bold: true, fill: "E6EEEB", border: true, center: true);
        var headerLeft = sheet.Style(bold: true, fill: "E6EEEB", border: true);
        var cell = sheet.Style(border: true);
        var number = sheet.Style(border: true, center: true);
        var total = sheet.Style(bold: true, border: true, center: true);
        var wrap = sheet.Style(border: true, wrap: true);
        var plain = sheet.Style();

        sheet.Width(1, 34); sheet.Width(2, 16); sheet.Width(3, 16); sheet.Width(4, 40); sheet.Width(5, 40);
        var row = 1;
        sheet.Text(row++, 1, report.Employee.FullName + (report.Employee.JobTitle.Length == 0 ? "" : " · " + report.Employee.JobTitle), title);
        if (report.CompanyName.Length > 0) sheet.Text(row++, 1, report.CompanyName, plain);
        sheet.Text(row++, 1, $"Sold și concediu · generat la {PontajRules.DisplayDate(DateOnly.FromDateTime(report.Generated))} {report.Generated:HH:mm}", plain);
        row++;

        sheet.Text(row++, 1, "Informații sold", section);
        var norm = report.Employee.NormHours;
        sheet.Text(row, 1, "De recuperat (deschis)", cell); sheet.Number(row, 2, report.OpenToRecover, number); sheet.Text(row, 3, PontajRules.HoursText(report.OpenToRecover, norm), cell); row++;
        sheet.Text(row, 1, "Lucrat în plus (deschis)", cell); sheet.Number(row, 2, report.OpenExtra, number); sheet.Text(row, 3, PontajRules.HoursText(report.OpenExtra, norm), cell); row++;
        sheet.Text(row, 1, "Sold net", cell); sheet.Number(row, 2, report.Net, total); sheet.Text(row, 3, (report.Net > 0 ? "+" : "") + PontajRules.HoursText(report.Net, norm), cell); row++;
        if (report.Leave is { } own) { sheet.Text(row, 1, $"Concediu de odihnă rămas {report.Year}", cell); sheet.Number(row, 2, own.Remaining, number); sheet.Text(row, 3, "zile", cell); row++; }
        row++;

        row = BalanceTable(sheet, row, "De recuperat", report.ToRecover, section, headerLeft, header, cell, number, wrap, norm);
        row = BalanceTable(sheet, row, "Lucrat în plus", report.Extra, section, headerLeft, header, cell, number, wrap, norm);

        sheet.Text(row++, 1, $"Concediu de odihnă {report.Year}", section);
        if (report.Leave is not { } leave) sheet.Text(row++, 1, "Nu există date de concediu pentru acest an.", plain);
        else
        {
            (string Label, decimal Value)[] lines =
            [
                ("Drept pe an", leave.Entitlement), ($"Reportate din {leave.CarriedFromYear}", leave.Carried), ("Câștigate (weekend / sărbători)", leave.Earned), ("Total disponibil", leave.Total),
                ("Efectuate (pontaj)", leave.PontajUsed), ("Efectuate (manual)", leave.ManualUsed), ("Rămase", leave.Remaining)
            ];
            foreach (var (label, value) in lines) { sheet.Text(row, 1, label, cell); sheet.Number(row, 2, value, label is "Total disponibil" or "Rămase" ? total : number); row++; }
            row++;
            sheet.Text(row, 1, "Perioade de concediu", headerLeft); sheet.Text(row, 2, "Zile", header); row++;
            foreach (var interval in leave.Intervals) { sheet.Text(row, 1, interval.Text, cell); sheet.Number(row, 2, interval.Days, number); row++; }
            if (leave.Intervals.Count == 0) { sheet.Text(row, 1, "Nu există zile de concediu pontate.", cell); sheet.Text(row, 2, "", cell); row++; }
            row++;
            sheet.Text(row, 1, "Zile lucrate în weekend / sărbători", headerLeft); sheet.Text(row, 2, "Ore", header); sheet.Text(row, 3, "Se numără", header); sheet.Text(row, 4, "Motiv", headerLeft); row++;
            foreach (var day in leave.EarnedDays)
            {
                sheet.Text(row, 1, PontajRules.DisplayDate(day.Date), cell); sheet.Number(row, 2, day.Hours, number);
                sheet.Text(row, 3, day.Counts ? "Da" : day.Excluded ? "Plătită" : "Recuperare", number); sheet.Text(row, 4, day.Reason, cell); row++;
            }
            if (leave.EarnedDays.Count == 0) { sheet.Text(row, 1, "Nu există zile lucrate în weekend sau sărbători.", cell); sheet.Text(row, 2, "", cell); sheet.Text(row, 3, "", cell); sheet.Text(row, 4, "", cell); }
        }
        return sheet.ToWorkbook("Sold");
    }

    private static int BalanceTable(PontajMonthExcel.Sheet sheet, int row, string title, IReadOnlyList<PontajBalance> items, int section, int headerLeft, int header, int cell, int number, int wrap, decimal norm)
    {
        sheet.Text(row++, 1, title, section);
        sheet.Text(row, 1, "Data", headerLeft); sheet.Text(row, 2, "Ore", header); sheet.Text(row, 3, "Stare", header); sheet.Text(row, 4, "Recuperat / compensat la", headerLeft); sheet.Text(row, 5, "Descriere", headerLeft); row++;
        foreach (var item in items)
        {
            sheet.Text(row, 1, PontajRules.DisplayDate(item.Date), cell); sheet.Number(row, 2, item.Hours, number);
            sheet.Text(row, 3, PontajBalanceKinds.StateLabel(item.Kind, item.State), number);
            sheet.Text(row, 4, item.Settlements.Count == 0 ? "" : string.Join(", ", item.Settlements.Select(settlement => $"{PontajRules.DisplayDate(settlement.Date)} ({PontajEmployeeReport.Hours(settlement.Hours)} h)")), wrap);
            sheet.Text(row, 5, item.Description, wrap); row++;
        }
        if (items.Count == 0) { sheet.Text(row, 1, "Nu există înregistrări.", cell); for (var column = 2; column <= 5; column++) sheet.Text(row, column, "", cell); row++; }
        return row + 1;
    }
}

/// <summary>The report of the employee as a PDF (A4 portrait, PT Sans): the same content as the Excel workbook, tables paged with the header repeated.</summary>
public sealed class PontajEmployeePdfWriter
{
    private static readonly bool FontResolverReady = PdfFonts.EnsureResolver();
    private static readonly XFont TitleFont = new(PdfFonts.FamilyName, 16, XFontStyleEx.Bold);
    private static readonly XFont SectionFont = new(PdfFonts.FamilyName, 12, XFontStyleEx.Bold);
    private static readonly XFont BodyFont = new(PdfFonts.FamilyName, 9.5, XFontStyleEx.Regular);
    private static readonly XFont BoldFont = new(PdfFonts.FamilyName, 9.5, XFontStyleEx.Bold);
    private static readonly XFont SmallFont = new(PdfFonts.FamilyName, 8.5, XFontStyleEx.Regular);
    private static readonly XSolidBrush Ink = new(XColors.Black);
    private static readonly XSolidBrush Muted = new(XColor.FromArgb(90, 100, 96));
    private static readonly XSolidBrush HeaderFill = new(XColor.FromArgb(230, 238, 235));
    private static readonly XPen Rule = new(XColor.FromArgb(150, 160, 156), 0.5);
    private const double Margin = 40, LineHeight = 13;

    private PdfDocument document = null!;
    private PdfPage page = null!;
    private XGraphics graphics = null!;
    private double y;
    private double Width => page.Width.Point - 2 * Margin;

    public byte[] Write(PontajEmployeeReport report)
    {
        _ = FontResolverReady;
        document = new PdfDocument();
        using (document)
        {
            NewPage();
            Text(report.Employee.FullName + (report.Employee.JobTitle.Length == 0 ? "" : " · " + report.Employee.JobTitle), TitleFont, Ink, 22);
            if (report.CompanyName.Length > 0) Text(report.CompanyName, BodyFont, Muted);
            Text($"Sold și concediu · generat la {PontajRules.DisplayDate(DateOnly.FromDateTime(report.Generated))} {report.Generated:HH:mm}", SmallFont, Muted, LineHeight + 8);

            var norm = report.Employee.NormHours;
            Text("Informații sold", SectionFont, Ink, 18);
            var summary = new List<string[]>
            {
                new[] { "De recuperat (deschis)", PontajRules.HoursText(report.OpenToRecover, norm) },
                new[] { "Lucrat în plus (deschis)", PontajRules.HoursText(report.OpenExtra, norm) },
                new[] { "Sold net", (report.Net > 0 ? "+" : "") + PontajRules.HoursText(report.Net, norm) }
            };
            if (report.Leave is { } own) summary.Add(["Concediu de odihnă rămas " + report.Year, PontajEmployeeReport.Days(own.Remaining) + " zile"]);
            Table([], [Width * 0.6, Width * 0.4], summary, boldLast: false);

            BalanceSection("De recuperat", report.ToRecover);
            BalanceSection("Lucrat în plus", report.Extra);

            Text($"Concediu de odihnă {report.Year}", SectionFont, Ink, 18);
            if (report.Leave is not { } leave) Text("Nu există date de concediu pentru acest an.", BodyFont, Muted, LineHeight + 6);
            else
            {
                Table([], [Width * 0.6, Width * 0.4],
                [
                    ["Drept pe an", PontajEmployeeReport.Days(leave.Entitlement)], [$"Reportate din {leave.CarriedFromYear}", PontajEmployeeReport.Days(leave.Carried)],
                    ["Câștigate (weekend / sărbători)", PontajEmployeeReport.Days(leave.Earned)], ["Total disponibil", PontajEmployeeReport.Days(leave.Total)],
                    ["Efectuate (pontaj)", PontajEmployeeReport.Days(leave.PontajUsed)], ["Efectuate (manual)", PontajEmployeeReport.Days(leave.ManualUsed)], ["Rămase", PontajEmployeeReport.Days(leave.Remaining)]
                ], boldLast: true);
                Table(["Perioade de concediu", "Zile"], [Width * 0.6, Width * 0.4], [.. leave.Intervals.Select(item => new[] { item.Text, item.Days.ToString(CultureInfo.InvariantCulture) })
                    .DefaultIfEmpty(["Nu există zile de concediu pontate."])]);
                Table(["Zile lucrate în weekend / sărbători", "Ore", "Se numără", "Motiv"], [Width * 0.3, Width * 0.1, Width * 0.15, Width * 0.45],
                    [.. leave.EarnedDays.Select(day => new[] { PontajRules.DisplayDate(day.Date), PontajEmployeeReport.Hours(day.Hours), day.Counts ? "Da" : day.Excluded ? "Plătită" : "Recuperare", day.Reason })
                        .DefaultIfEmpty(["Nu există zile lucrate în weekend sau sărbători."])]);
            }
            graphics.Dispose();
            using var stream = new MemoryStream();
            document.Save(stream);
            return stream.ToArray();
        }
    }

    private void BalanceSection(string title, IReadOnlyList<PontajBalance> items)
    {
        Text(title, SectionFont, Ink, 18);
        Table(["Data", "Ore", "Stare", "Descriere"], [Width * 0.14, Width * 0.09, Width * 0.37, Width * 0.40],
            [.. items.Select(item => new[] { PontajRules.DisplayDate(item.Date), PontajEmployeeReport.Hours(item.Hours), PontajEmployeeReport.StateText(item), item.Description })
                .DefaultIfEmpty(["Nu există înregistrări."])]);
    }

    private void NewPage()
    {
        graphics?.Dispose();
        page = document.AddPage();
        page.Size = PdfSharp.PageSize.A4;
        graphics = XGraphics.FromPdfPage(page);
        y = Margin;
    }

    private void Text(string text, XFont font, XBrush brush, double advance = LineHeight)
    {
        if (y + advance > page.Height.Point - Margin) NewPage();
        graphics.DrawString(text, font, brush, new XPoint(Margin, y), XStringFormats.TopLeft);
        y += advance;
    }

    // A table with a header row (may be empty), cell text wrapped to the column; a row that does not fit goes to the next page and the header is drawn again.
    private void Table(string[] headers, double[] widths, IReadOnlyList<string[]> rows, bool boldLast = false)
    {
        void Header()
        {
            if (headers.Length == 0) return;
            graphics.DrawRectangle(HeaderFill, Margin, y, Width, LineHeight + 4);
            var x = Margin;
            for (var column = 0; column < headers.Length; column++) { graphics.DrawString(headers[column], BoldFont, Ink, new XPoint(x + 3, y + 2), XStringFormats.TopLeft); x += widths[column]; }
            y += LineHeight + 4;
        }
        if (y + 3 * LineHeight > page.Height.Point - Margin) NewPage();
        Header();
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            var wrapped = row.Select((cell, column) => Wrap(cell, row.Length == 1 ? Width - 6 : column < widths.Length ? widths[column] - 6 : 60, BodyFont)).ToList();
            var height = Math.Max(1, wrapped.Max(lines => lines.Count)) * LineHeight + 4;
            if (y + height > page.Height.Point - Margin) { NewPage(); Header(); }
            var font = boldLast && index == rows.Count - 1 ? BoldFont : BodyFont;
            var x = Margin;
            for (var column = 0; column < row.Length && column < widths.Length; column++)
            {
                for (var line = 0; line < wrapped[column].Count; line++)
                    graphics.DrawString(wrapped[column][line], font, Ink, new XPoint(x + 3, y + 2 + line * LineHeight), XStringFormats.TopLeft);
                x += widths[column];
            }
            y += height;
            graphics.DrawLine(Rule, Margin, y, Margin + Width, y);
        }
        y += 10;
    }

    private List<string> Wrap(string text, double width, XFont font)
    {
        var lines = new List<string>();
        var current = "";
        foreach (var word in (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = current.Length == 0 ? word : current + " " + word;
            if (current.Length > 0 && graphics.MeasureString(candidate, font).Width > width) { lines.Add(current); current = word; }
            else current = candidate;
        }
        lines.Add(current);
        return lines;
    }
}
