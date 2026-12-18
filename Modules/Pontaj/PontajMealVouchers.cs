using System.Globalization;
using BlazorStoc.Services;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace BlazorStoc.Modules.Pontaj;

/// <summary>A day of the month that the timesheet does not show as worked, with the reason (weekend, public holiday, leave, a day not timed...).</summary>
public sealed record PontajMealVoucherOtherDay(DateOnly Date, string Code, string Explanation, string Group, string Detail);

/// <summary>The meal vouchers of one position for one month (PROP: a day timed as worked = one voucher).</summary>
public sealed record PontajMealVoucherMonth(int Year, int Month, int WorkingDays, int WorkedDays, IReadOnlyList<PontajMealVoucherOtherDay> OtherDays)
{
    public int Vouchers => WorkedDays;
    public int OtherCount => OtherDays.Count;
    /// <summary>The days timed otherwise than worked, one group per type of day (the order of their first day in the month).</summary>
    public IReadOnlyList<IGrouping<string, PontajMealVoucherOtherDay>> Groups => [.. OtherDays.GroupBy(day => day.Group)];
}

public sealed record PontajMealVoucherReport(PontajEmployee Employee, string CompanyName, DateTime Generated, PontajMealVoucherMonth Month)
{
    /// <summary>The suggested name of a saved file: "Name-Function-Situatie bonuri de masa-MM-YYYY" (no diacritics, no characters a file name cannot hold).</summary>
    public string FileStem => PontajMealVouchers.FileStem(Employee, Month.Year, Month.Month);
}

public static class PontajMealVouchers
{
    public static PontajMealVoucherMonth Compute(PontajEmployee employee, int year, int month, IReadOnlyList<PontajDayType> types, IReadOnlyList<PontajDay> days, IReadOnlyList<PontajCalendarDay> calendar)
    {
        var typeById = types.ToDictionary(type => type.Id);
        var entries = days.Where(day => day.EmployeeId == employee.Id).ToDictionary(day => day.Date);
        var holidays = calendar.GroupBy(day => day.Date).ToDictionary(group => group.Key, group => group.First());
        var first = new DateOnly(year, month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        int working = 0, worked = 0;
        var other = new List<PontajMealVoucherOtherDay>();
        foreach (var date in PontajRules.Days(first, last))
        {
            if (!employee.IsEmployedOn(date)) continue;
            var weekend = PontajRules.IsWeekend(date);
            var holiday = holidays.GetValueOrDefault(date);
            if (!weekend && holiday is null) working++;
            entries.TryGetValue(date, out var entry);
            var type = entry is null ? null : typeById.GetValueOrDefault(entry.DayTypeId);
            if (entry is not null && type is not null && type.HoursMode == PontajHoursModes.Worked) { worked++; continue; }
            if (type is not null)
            {
                var detail = holiday is not null ? $"liber legal – {holiday.Name}" : weekend ? "weekend" : "";
                other.Add(new(date, type.Code, detail.Length == 0 ? type.Name : $"{type.Name} ({detail})", type.Name, detail));
            }
            else if (holiday is not null) other.Add(new(date, "LL", $"Liber legal – {holiday.Name}", "Liber legal", holiday.Name));
            else if (weekend) other.Add(new(date, "ZL", "Zi liberă (weekend)", "Zi liberă (weekend)", ""));
            else other.Add(new(date, "–", "Zi lucrătoare nepontată", "Zi lucrătoare nepontată", ""));
        }
        return new(year, month, working, worked, other);
    }

    public static async Task<IReadOnlyList<PontajMealVoucherMonth>> LoadYearAsync(IPontajRepository repository, PontajEmployee employee, int year, CancellationToken cancellationToken = default)
    {
        var types = await repository.GetDayTypesAsync(cancellationToken).ConfigureAwait(false);
        var days = await repository.GetDaysAsync(new DateOnly(year, 1, 1), new DateOnly(year, 12, 31), employee.Id, cancellationToken).ConfigureAwait(false);
        var calendar = await repository.GetCalendarAsync(year, cancellationToken).ConfigureAwait(false);
        return [.. Enumerable.Range(1, 12).Select(month => Compute(employee, year, month, types, days, calendar))];
    }

    public static async Task<PontajMealVoucherReport?> LoadAsync(IPontajRepository repository, int employeeId, int year, int month, string companyName, DateTime? generated = null, CancellationToken cancellationToken = default)
    {
        var employee = (await repository.GetEmployeesAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(item => item.Id == employeeId);
        if (employee is null || month is < 1 or > 12) return null;
        var types = await repository.GetDayTypesAsync(cancellationToken).ConfigureAwait(false);
        var first = new DateOnly(year, month, 1);
        var days = await repository.GetDaysAsync(first, first.AddMonths(1).AddDays(-1), employee.Id, cancellationToken).ConfigureAwait(false);
        var calendar = await repository.GetCalendarAsync(year, cancellationToken).ConfigureAwait(false);
        return new(employee, companyName, generated ?? DateTime.Now, Compute(employee, year, month, types, days, calendar));
    }

    internal static string FileStem(PontajEmployee employee, int year, int month)
    {
        static string Clean(string text)
        {
            var plain = new string(text.Normalize(System.Text.NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
            return string.Concat(plain.Where(c => !Path.GetInvalidFileNameChars().Contains(c) && c != '-')).Trim();
        }
        var job = Clean(employee.JobTitle);
        return $"{Clean(employee.FullName)}-{(job.Length == 0 ? "Angajat" : job)}-Situatie bonuri de masa-{month:00}-{year:0000}";
    }

    public static byte[] BuildExcel(PontajMealVoucherReport report)
    {
        var sheet = new PontajMonthExcel.Sheet();
        var title = sheet.Style(bold: true, size: 14);
        var label = sheet.Style(bold: true, border: true);
        var number = sheet.Style(border: true, center: true);
        var strong = sheet.Style(bold: true, fill: "E3F1EC", border: true, center: true);
        var header = sheet.Style(bold: true, fill: "E6EEEB", border: true);
        var cell = sheet.Style(border: true);
        sheet.Width(1, 34); sheet.Width(2, 14); sheet.Width(3, 12); sheet.Width(4, 50);
        var month = report.Month;
        sheet.Text(1, 1, $"Situație bonuri de masă – {PontajRules.MonthName(month.Month)} {month.Year}", title);
        sheet.Text(2, 1, $"{report.Employee.FullName}{(report.Employee.JobTitle.Length == 0 ? "" : " · " + report.Employee.JobTitle)}", cell);
        sheet.Text(4, 1, "Zile lucrătoare în lună", label); sheet.Number(4, 2, month.WorkingDays, number);
        sheet.Text(5, 1, "Zile lucrate", label); sheet.Number(5, 2, month.WorkedDays, number);
        sheet.Text(6, 1, "Zile cu alt pontaj decât lucrat", label); sheet.Number(6, 2, month.OtherCount, number);
        sheet.Text(7, 1, "Bonuri de masă cuvenite", label); sheet.Number(7, 2, month.Vouchers, strong);
        sheet.Text(9, 1, "Data", header); sheet.Text(9, 2, "Ziua", header); sheet.Text(9, 3, "Pontaj", header); sheet.Text(9, 4, "Explicație", header);
        var row = 10;
        foreach (var day in month.OtherDays)
        {
            sheet.Text(row, 1, PontajRules.DisplayDate(day.Date), cell); sheet.Text(row, 2, PontajRules.WeekdayName(day.Date), cell);
            sheet.Text(row, 3, day.Code, cell); sheet.Text(row, 4, day.Explanation, cell); row++;
        }
        return sheet.ToWorkbook("Bonuri de masă");
    }

    private static readonly bool FontResolverReady = PdfFonts.EnsureResolver();

    public static byte[] BuildPdf(PontajMealVoucherReport report)
    {
        _ = FontResolverReady;
        var titleFont = new XFont(PdfFonts.FamilyName, 15, XFontStyleEx.Bold);
        var bold = new XFont(PdfFonts.FamilyName, 10, XFontStyleEx.Bold);
        var body = new XFont(PdfFonts.FamilyName, 10, XFontStyleEx.Regular);
        var big = new XFont(PdfFonts.FamilyName, 18, XFontStyleEx.Bold);
        var small = new XFont(PdfFonts.FamilyName, 8, XFontStyleEx.Regular);
        var ink = new XSolidBrush(XColors.Black);
        var muted = new XSolidBrush(XColor.FromArgb(90, 100, 96));
        var rule = new XPen(XColor.FromArgb(150, 160, 156), 0.5);
        var month = report.Month;
        using var document = new PdfDocument();
        PdfPage page = null!; XGraphics g = null!; double y = 0;
        const double margin = 40, rowHeight = 18;
        void NewPage() { g?.Dispose(); page = document.AddPage(); page.Size = PdfSharp.PageSize.A4; g = XGraphics.FromPdfPage(page); y = margin; }
        double width() => page.Width.Point - 2 * margin;
        void TableHeader()
        {
            g.DrawRectangle(rule, new XSolidBrush(XColor.FromArgb(230, 238, 235)), margin, y, width(), rowHeight);
            g.DrawString("DATA", bold, ink, margin + 6, y + 12.5); g.DrawString("ZIUA", bold, ink, margin + 90, y + 12.5); g.DrawString("PONTAJ", bold, ink, margin + 180, y + 12.5); g.DrawString("EXPLICAȚIE", bold, ink, margin + 240, y + 12.5);
            y += rowHeight;
        }
        NewPage();
        if (!string.IsNullOrWhiteSpace(report.CompanyName)) { g.DrawString(report.CompanyName.Trim(), bold, ink, margin, y + 10); y += 18; }
        g.DrawString($"Situație bonuri de masă – {PontajRules.MonthName(month.Month)} {month.Year}", titleFont, ink, margin, y + 14); y += 26;
        g.DrawString($"{report.Employee.FullName}{(report.Employee.JobTitle.Length == 0 ? "" : " · " + report.Employee.JobTitle)}", body, muted, margin, y + 10);
        g.DrawString($"generat la {PontajRules.DisplayDate(DateOnly.FromDateTime(report.Generated))} {report.Generated:HH:mm}", small, muted, page.Width.Point - margin - 110, y + 10); y += 26;
        var boxWidth = (width() - 3 * 8) / 4;
        (string, int, bool)[] stats = [("ZILE LUCRĂTOARE ÎN LUNĂ", month.WorkingDays, false), ("ZILE LUCRATE", month.WorkedDays, false), ("ZILE CU ALT PONTAJ", month.OtherCount, false), ("BONURI CUVENITE", month.Vouchers, true)];
        for (var index = 0; index < stats.Length; index++)
        {
            var x = margin + index * (boxWidth + 8);
            g.DrawRectangle(rule, stats[index].Item3 ? new XSolidBrush(XColor.FromArgb(227, 241, 236)) : XBrushes.White, x, y, boxWidth, 52);
            g.DrawString(stats[index].Item1, small, muted, x + 8, y + 14);
            g.DrawString(stats[index].Item2.ToString(CultureInfo.InvariantCulture), big, ink, x + 8, y + 40);
        }
        y += 70;
        g.DrawString("Zilele pontate altfel decât „lucrat”", bold, ink, margin, y + 10); y += 18;
        TableHeader();
        foreach (var day in month.OtherDays)
        {
            if (y + rowHeight > page.Height.Point - margin) { NewPage(); TableHeader(); }
            g.DrawRectangle(rule, XBrushes.White, margin, y, width(), rowHeight);
            g.DrawString(PontajRules.DisplayDate(day.Date), body, ink, margin + 6, y + 12.5); g.DrawString(PontajRules.WeekdayName(day.Date), body, ink, margin + 90, y + 12.5);
            g.DrawString(day.Code, bold, ink, margin + 180, y + 12.5); g.DrawString(day.Explanation, body, ink, margin + 240, y + 12.5);
            y += rowHeight;
        }
        if (month.OtherDays.Count == 0) g.DrawString("Toate zilele lunii sunt pontate ca lucrate.", body, muted, margin, y + 14);
        g.Dispose();
        using var stream = new MemoryStream();
        document.Save(stream, false);
        return stream.ToArray();
    }
}
