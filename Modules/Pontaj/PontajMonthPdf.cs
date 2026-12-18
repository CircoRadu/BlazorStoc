using System.Globalization;
using BlazorStoc.Services;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace BlazorStoc.Modules.Pontaj;

/// <summary>
/// The monthly pontaj as a PDF (PROP-0075): A4 landscape, the employees on rows and the days of the month on columns, each cell painted with the colour of its type of day (a weekend or a day of the
/// calendar of the firm that nobody timed is filled in as on the page), the hours worked in the last column and, under the table, the types of day used in the month. The table continues on
/// the next page (with its header) when there are many employees. The data are read like the Excel export reads them.
/// </summary>
public static class PontajMonthPdf
{
    private static readonly bool FontResolverReady = PdfFonts.EnsureResolver();
    private static readonly XFont TitleFont = new(PdfFonts.FamilyName, 14, XFontStyleEx.Bold);
    private static readonly XFont BodyFont = new(PdfFonts.FamilyName, 8, XFontStyleEx.Regular);
    private static readonly XFont BoldFont = new(PdfFonts.FamilyName, 8, XFontStyleEx.Bold);
    private static readonly XFont SmallFont = new(PdfFonts.FamilyName, 6.5, XFontStyleEx.Regular);
    private static readonly XFont CellFont = new(PdfFonts.FamilyName, 6.5, XFontStyleEx.Bold);
    private static readonly XSolidBrush Ink = new(XColors.Black);
    private static readonly XSolidBrush Muted = new(XColor.FromArgb(90, 100, 96));
    private static readonly XSolidBrush HeaderFill = new(XColor.FromArgb(230, 238, 235));
    private static readonly XSolidBrush OffFill = new(XColor.FromArgb(245, 242, 224));
    private static readonly XPen Rule = new(XColor.FromArgb(150, 160, 156), 0.4);
    private const double Margin = 28, HeaderHeight = 26, RowHeight = 19, NumberWidth = 18, NameWidth = 118, TotalWidth = 34;

    public static async Task<byte[]> BuildAsync(IPontajRepository repository, int year, int month, string companyName = "", DateTime? generated = null, CancellationToken cancellationToken = default)
    {
        var first = new DateOnly(year, month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var types = await repository.GetDayTypesAsync(cancellationToken).ConfigureAwait(false);
        var employees = (await repository.GetEmployeesAsync(cancellationToken).ConfigureAwait(false)).Where(employee => employee.IsListedIn(year, month)).ToList();
        var days = await repository.GetDaysAsync(first, last, null, cancellationToken).ConfigureAwait(false);
        var calendar = (await repository.GetCalendarAsync(year, cancellationToken).ConfigureAwait(false)).Where(day => day.Date.Month == month).ToList();
        return Build(year, month, types, employees, days, calendar, companyName, generated);
    }

    public static byte[] Build(int year, int month, IReadOnlyList<PontajDayType> types, IReadOnlyList<PontajEmployee> employees, IReadOnlyList<PontajDay> days,
        IReadOnlyList<PontajCalendarDay> calendar, string companyName = "", DateTime? generated = null)
    {
        _ = FontResolverReady;
        var typeById = types.ToDictionary(type => type.Id);
        var lookup = days.ToDictionary(day => (day.EmployeeId, day.Date));
        var holidayTypes = calendar.GroupBy(day => day.Date).ToDictionary(group => group.Key, group => group.First().DayTypeId);
        var monthDays = Enumerable.Range(1, DateTime.DaysInMonth(year, month)).Select(day => new DateOnly(year, month, day)).ToList();
        var offDays = calendar.Select(day => day.Date).ToHashSet();
        PontajDayType? DefaultType(DateOnly day)
        {
            if (holidayTypes.TryGetValue(day, out var holidayType) && typeById.TryGetValue(holidayType, out var holiday) && holiday.Active) return holiday;
            return PontajRules.IsWeekend(day) ? types.FirstOrDefault(type => type.Code == "ZL" && type.Active) : null;
        }
        var used = new Dictionary<int, PontajDayType>();
        var when = generated ?? DateTime.Now;

        using var document = new PdfDocument();
        PdfPage? page = null;
        XGraphics? graphics = null;
        double y = 0, dayWidth = 0;

        void NewPage()
        {
            graphics?.Dispose();
            page = document.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            page.Orientation = PdfSharp.PageOrientation.Landscape;
            graphics = XGraphics.FromPdfPage(page);
            var width = page.Width.Point - 2 * Margin;
            dayWidth = (width - NumberWidth - NameWidth - TotalWidth) / monthDays.Count;
            y = Margin;
        }

        void Header()
        {
            var g = graphics!;
            var x = Margin;
            g.DrawRectangle(Rule, HeaderFill, x, y, NumberWidth + NameWidth + monthDays.Count * dayWidth + TotalWidth, HeaderHeight);
            g.DrawString("NR.", BoldFont, Ink, new XRect(x, y, NumberWidth, HeaderHeight), XStringFormats.Center);
            x += NumberWidth;
            g.DrawString("ANGAJAT", BoldFont, Ink, new XRect(x + 3, y, NameWidth - 3, HeaderHeight), XStringFormats.CenterLeft);
            x += NameWidth;
            foreach (var day in monthDays)
            {
                g.DrawString(PontajRules.WeekdayShort(day), SmallFont, Muted, new XRect(x, y + 2, dayWidth, 10), XStringFormats.TopCenter);
                g.DrawString(day.Day.ToString(CultureInfo.InvariantCulture), BoldFont, Ink, new XRect(x, y + 11, dayWidth, 14), XStringFormats.TopCenter);
                x += dayWidth;
            }
            g.DrawString("ORE", BoldFont, Ink, new XRect(x, y, TotalWidth, HeaderHeight), XStringFormats.Center);
            y += HeaderHeight;
        }

        NewPage();
        if (!string.IsNullOrWhiteSpace(companyName)) { graphics!.DrawString(companyName.Trim(), TitleFont, Ink, Margin, y + 11); y += 17; }
        graphics!.DrawString($"Pontaj {PontajRules.MonthName(month)} {year}", TitleFont, Ink, Margin, y + 11);
        graphics.DrawString($"generat la {PontajRules.DisplayDate(DateOnly.FromDateTime(when))} {when:HH:mm}", BodyFont, Muted, page!.Width.Point - Margin - 140, y + 11);
        y += 22;
        Header();

        var number = 0;
        foreach (var employee in employees)
        {
            if (y + RowHeight > page!.Height.Point - Margin - 40) { NewPage(); Header(); }
            number++;
            var g = graphics!;
            var x = Margin;
            g.DrawRectangle(Rule, XBrushes.White, x, y, NumberWidth + NameWidth, RowHeight);
            g.DrawString(number.ToString(CultureInfo.InvariantCulture), BodyFont, Muted, new XRect(x, y, NumberWidth, RowHeight), XStringFormats.Center);
            x += NumberWidth;
            g.DrawString(Fit(employee.FullName, 28), BodyFont, Ink, new XRect(x + 3, y + 1, NameWidth - 3, 9), XStringFormats.TopLeft);
            if (employee.JobTitle.Length > 0) g.DrawString(Fit(employee.JobTitle, 36), SmallFont, Muted, new XRect(x + 3, y + 10, NameWidth - 3, 8), XStringFormats.TopLeft);
            x += NameWidth;
            decimal worked = 0;
            foreach (var day in monthDays)
            {
                lookup.TryGetValue((employee.Id, day), out var entry);
                var type = entry is null ? DefaultType(day) : typeById.GetValueOrDefault(entry.DayTypeId);
                var off = PontajRules.IsWeekend(day) || offDays.Contains(day);
                if (type is not null)
                {
                    used[type.Id] = type;
                    var (background, text) = PontajColors.Tint(type.Color);
                    // A worked day shows the hours of that day (as on the page), any other day its code.
                    var label = entry is not null && type.HoursMode == PontajHoursModes.Worked ? entry.Hours.ToString("0.##", CultureInfo.InvariantCulture) : type.Code;
                    g.DrawRectangle(Rule, new XSolidBrush(Color(background)), x, y, dayWidth, RowHeight);
                    g.DrawString(label, CellFont, new XSolidBrush(Color(text)), new XRect(x, y, dayWidth, RowHeight), XStringFormats.Center);
                }
                else
                {
                    g.DrawRectangle(Rule, off ? OffFill : XBrushes.White, x, y, dayWidth, RowHeight);
                    if (!off) g.DrawString("·", CellFont, Ink, new XRect(x, y, dayWidth, RowHeight), XStringFormats.Center);   // a working day not timed, as on the page
                }
                if (entry is not null && type?.HoursMode == PontajHoursModes.Worked) worked += entry.Hours;
                x += dayWidth;
            }
            g.DrawRectangle(Rule, XBrushes.White, x, y, TotalWidth, RowHeight);
            g.DrawString(worked.ToString("0.##", CultureInfo.GetCultureInfo("ro-RO")), BoldFont, Ink, new XRect(x, y, TotalWidth, RowHeight), XStringFormats.Center);
            y += RowHeight;
        }
        if (employees.Count == 0) { graphics!.DrawString("Nu există angajați activi în această lună.", BodyFont, Muted, Margin, y + 14); y += 24; }

        // The types of day used in the month, with their symbol and name.
        y += 12;
        var legendX = Margin;
        foreach (var type in used.Values.OrderBy(item => item.SortOrder))
        {
            var text = $"{type.Code} – {type.Name}";
            var width = 24 + text.Length * 3.6;
            if (legendX + width > page!.Width.Point - Margin) { legendX = Margin; y += 14; }
            var (background, ink) = PontajColors.Tint(type.Color);
            graphics!.DrawRectangle(Rule, new XSolidBrush(Color(background)), legendX, y, 16, 11);
            graphics.DrawString(type.Code, CellFont, new XSolidBrush(Color(ink)), new XRect(legendX, y, 16, 11), XStringFormats.Center);
            graphics.DrawString(type.Name, BodyFont, Ink, legendX + 20, y + 8.5);
            legendX += width + 8;
        }
        graphics?.Dispose();
        using var stream = new MemoryStream();
        document.Save(stream, false);
        return stream.ToArray();
    }

    private static string Fit(string text, int maximum) => text.Length <= maximum ? text : text[..(maximum - 1)] + "…";

    private static XColor Color(string hex) => XColor.FromArgb(Convert.ToInt32(hex[..2], 16), Convert.ToInt32(hex.Substring(2, 2), 16), Convert.ToInt32(hex.Substring(4, 2), 16));
}
