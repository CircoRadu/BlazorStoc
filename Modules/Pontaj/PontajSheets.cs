using System.Globalization;
using BlazorStoc.Services;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace BlazorStoc.Modules.Pontaj;

// The timesheet of one employee for one month: the same data feeds the page (print) and the PDF.
public sealed record PontajSheetDay(DateOnly Date, string TypeCode, string TypeName, string HoursText, bool IsOff, string Notes);

public sealed record PontajSheetTotal(string Label, int Days, decimal Hours);

public sealed record PontajSheet(PontajEmployee Employee, int Year, int Month, IReadOnlyList<PontajSheetDay> Days, decimal WorkedHours,
    IReadOnlyList<PontajSheetTotal> Totals, decimal OpenToRecover, decimal OpenExtra)
{
    public decimal Net => OpenExtra - OpenToRecover;
    public string Title => $"Foaie de pontaj · {PontajRules.MonthName(Month)} {Year}";
}

public static class PontajSheets
{
    /// <summary>Loads and builds the sheets of a month; ids = the employees wanted (null or empty = every employee listed on the month).</summary>
    public static async Task<IReadOnlyList<PontajSheet>> LoadAsync(IPontajRepository repository, int year, int month, IReadOnlyCollection<int>? ids, CancellationToken cancellationToken = default)
    {
        var first = new DateOnly(year, month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var employees = (await repository.GetEmployeesAsync(cancellationToken)).Where(employee => employee.IsListedIn(year, month) && (ids is null || ids.Count == 0 || ids.Contains(employee.Id))).ToList();
        var types = await repository.GetDayTypesAsync(cancellationToken);
        var days = await repository.GetDaysAsync(first, last, null, cancellationToken);
        var calendar = await repository.GetCalendarAsync(year, cancellationToken);
        var balances = await repository.GetBalancesAsync(null, cancellationToken);
        return Build(year, month, employees, days, types, calendar, balances);
    }

    public static IReadOnlyList<PontajSheet> Build(int year, int month, IEnumerable<PontajEmployee> employees, IReadOnlyList<PontajDay> days,
        IReadOnlyList<PontajDayType> types, IReadOnlyList<PontajCalendarDay> calendar, IReadOnlyList<PontajBalance> balances)
    {
        var typeById = types.ToDictionary(type => type.Id);
        var offDays = calendar.Where(day => day.Date.Year == year && day.Date.Month == month).Select(day => day.Date).ToHashSet();
        var monthDays = Enumerable.Range(1, DateTime.DaysInMonth(year, month)).Select(day => new DateOnly(year, month, day)).ToList();
        var result = new List<PontajSheet>();
        foreach (var employee in employees)
        {
            var own = days.Where(day => day.EmployeeId == employee.Id).ToDictionary(day => day.Date);
            var rows = monthDays.Select(day =>
            {
                var off = PontajRules.IsWeekend(day) || offDays.Contains(day);
                if (!own.TryGetValue(day, out var entry) || !typeById.TryGetValue(entry.DayTypeId, out var type)) return new PontajSheetDay(day, "", off ? "" : "nepontat", "", off, "");
                var hoursText = type.HoursMode == PontajHoursModes.Worked ? entry.Hours.ToString("0.##", CultureInfo.GetCultureInfo("ro-RO")) : "";
                return new PontajSheetDay(day, type.Code, type.Name, hoursText, off, entry.Notes);
            }).ToList();
            var totals = PontajRules.Totals(own.Values, typeById);
            var lines = totals.ByType.OrderBy(pair => typeById[pair.Key].SortOrder)
                .Select(pair => new PontajSheetTotal($"{typeById[pair.Key].Name} ({typeById[pair.Key].Code})", pair.Value.Days, pair.Value.Hours)).ToList();
            var open = balances.Where(balance => balance.EmployeeId == employee.Id && balance.IsOpen).ToList();
            result.Add(new PontajSheet(employee, year, month, rows, totals.WorkedHours, lines,
                open.Where(balance => balance.Kind == PontajBalanceKinds.ToRecover).Sum(balance => balance.Hours),
                open.Where(balance => balance.Kind == PontajBalanceKinds.ExtraWorked).Sum(balance => balance.Hours)));
        }
        return result;
    }
}

public interface IPontajSheetPdfWriter
{
    byte[] Write(IReadOnlyList<PontajSheet> sheets, DateTime generatedLocal);
}

// One A4 page per employee: header, the days of the month, the totals per day type, the global balance at the time of the export and room for the signatures.
public sealed class PontajSheetPdfWriter : IPontajSheetPdfWriter
{
    private const double Margin = 40;
    private const double Line = 14;
    private static readonly bool FontResolverReady = PdfFonts.EnsureResolver();
    private static readonly XFont Normal = new(PdfFonts.FamilyName, 9.5, XFontStyleEx.Regular);
    private static readonly XFont Bold = new(PdfFonts.FamilyName, 9.5, XFontStyleEx.Bold);
    private static readonly XFont Title = new(PdfFonts.FamilyName, 15, XFontStyleEx.Bold);
    private static readonly XSolidBrush Black = new(XColors.Black);
    private static readonly XSolidBrush OffBrush = new(XColor.FromArgb(235, 238, 236));
    private static readonly XPen Rule = new(XColors.Black, 0.5);

    public byte[] Write(IReadOnlyList<PontajSheet> sheets, DateTime generatedLocal)
    {
        _ = FontResolverReady;
        using var document = new PdfDocument();
        foreach (var sheet in sheets) DrawSheet(document, sheet, generatedLocal);
        if (document.PageCount == 0) document.AddPage();
        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    private static void DrawSheet(PdfDocument document, PontajSheet sheet, DateTime generatedLocal)
    {
        var page = document.AddPage();
        page.Size = PdfSharp.PageSize.A4;
        using var gfx = XGraphics.FromPdfPage(page);
        var width = page.Width.Point - 2 * Margin;
        var y = Margin;
        void Text(string text, XFont font, double x, double w, XStringFormat? format = null) =>
            gfx.DrawString(text, font, Black, new XRect(x, y, w, Line), format ?? XStringFormats.TopLeft);

        Text(sheet.Title, Title, Margin, width);
        y += 24;
        Text($"Angajat: {sheet.Employee.FullName}", Bold, Margin, width);
        y += Line;
        Text($"Funcție: {(sheet.Employee.JobTitle.Length == 0 ? "–" : sheet.Employee.JobTitle)} · Norma: {sheet.Employee.NormHours.ToString("0.##", CultureInfo.GetCultureInfo("ro-RO"))} ore/zi", Normal, Margin, width);
        y += Line + 6;

        double[] columns = [70, 70, 220, 60, width - 420];
        string[] heads = ["Data", "Ziua", "Tip de zi", "Ore", "Observații"];
        void Row(string[] cells, XFont font, bool shade)
        {
            if (shade) gfx.DrawRectangle(OffBrush, Margin, y, width, Line);
            var x = Margin;
            for (var index = 0; index < cells.Length; index++)
            {
                Text(cells[index], font, x + 3, columns[index] - 6, index == 3 ? XStringFormats.TopRight : XStringFormats.TopLeft);
                x += columns[index];
            }
            gfx.DrawLine(Rule, Margin, y + Line, Margin + width, y + Line);
            y += Line;
        }
        gfx.DrawLine(Rule, Margin, y, Margin + width, y);
        Row(heads, Bold, false);
        foreach (var day in sheet.Days)
            Row([PontajRules.DisplayDate(day.Date), PontajRules.WeekdayName(day.Date), day.TypeCode.Length == 0 ? day.TypeName : $"{day.TypeName} ({day.TypeCode})", day.HoursText, day.Notes], Normal, day.IsOff);
        y += 8;

        Text($"Total ore lucrate: {sheet.WorkedHours.ToString("0.##", CultureInfo.GetCultureInfo("ro-RO"))}", Bold, Margin, width);
        y += Line;
        foreach (var total in sheet.Totals)
        {
            Text($"{total.Label}: {total.Days} {(total.Days == 1 ? "zi" : "zile")}{(total.Hours > 0 ? $", {total.Hours.ToString("0.##", CultureInfo.GetCultureInfo("ro-RO"))} ore" : "")}", Normal, Margin, width);
            y += Line;
        }
        y += 4;
        var norm = sheet.Employee.NormHours;
        Text($"Sold global la {PontajRules.DisplayDate(DateOnly.FromDateTime(generatedLocal))}: {PontajRules.HoursText(sheet.Net, norm)} " +
             $"(lucrat în plus {PontajRules.HoursText(sheet.OpenExtra, norm)}, de recuperat {PontajRules.HoursText(sheet.OpenToRecover, norm)})", Normal, Margin, width);
        y = Math.Max(y + 30, page.Height.Point - Margin - 50);
        Text("Angajat (semnătura): ____________________", Normal, Margin, width / 2);
        Text("Operator pontaj (semnătura): ____________________", Normal, Margin + width / 2, width / 2);
    }
}
