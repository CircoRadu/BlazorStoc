using System.Globalization;

namespace BlazorStoc.Modules.Pontaj;

/// <summary>The leave of rest of the year as an Excel workbook (.xlsx): one row per employee with the entitlement, the days carried over, the days earned, the days taken and the days left,
/// and the periods of leave taken. Written with the same minimal OOXML writer as the monthly pontaj.</summary>
public static class PontajLeaveExcel
{
    public static async Task<byte[]> BuildAsync(IPontajRepository repository, int year, CancellationToken cancellationToken = default) =>
        Build(year, await repository.GetLeaveAsync(year, null, cancellationToken).ConfigureAwait(false));

    public static byte[] Build(int year, IReadOnlyList<PontajLeaveSummary> summaries)
    {
        var sheet = new PontajMonthExcel.Sheet();
        var title = sheet.Style(bold: true, size: 14);
        var header = sheet.Style(bold: true, fill: "E6EEEB", border: true, center: true);
        var headerLeft = sheet.Style(bold: true, fill: "E6EEEB", border: true);
        var name = sheet.Style(border: true);
        var number = sheet.Style(border: true, center: true);
        var total = sheet.Style(bold: true, border: true, center: true);
        var wrap = sheet.Style(border: true, wrap: true);

        sheet.Width(1, 30); sheet.Width(2, 22);
        for (var column = 3; column <= 9; column++) sheet.Width(column, 14);
        sheet.Width(10, 60);
        sheet.Text(1, 1, $"Concediu de odihnă {year}", title);
        const int headerRow = 3;
        string[] heads = ["Angajat", "Funcție", "Drept pe an", "Reportate din anul anterior", "Câștigate (weekend / sărbători)", "Total disponibil", "Efectuate (pontaj)", "Efectuate (manual)", "Rămase", "Perioade de concediu"];
        for (var index = 0; index < heads.Length; index++) sheet.Text(headerRow, index + 1, heads[index], index < 2 || index == 9 ? headerLeft : header);
        var row = headerRow + 1;
        foreach (var item in summaries.OrderBy(summary => summary.Employee.FullName, StringComparer.CurrentCultureIgnoreCase))
        {
            sheet.Text(row, 1, item.Employee.FullName, name);
            sheet.Text(row, 2, item.Employee.JobTitle, name);
            sheet.Number(row, 3, item.Entitlement, number);
            sheet.Number(row, 4, item.Carried, number);
            sheet.Number(row, 5, item.Earned, number);
            sheet.Number(row, 6, item.Total, total);
            sheet.Number(row, 7, item.PontajUsed, number);
            sheet.Number(row, 8, item.ManualUsed, number);
            sheet.Number(row, 9, item.Remaining, total);
            sheet.Text(row, 10, string.Join("; ", item.Intervals.Select(interval => $"{interval.Text} ({interval.Days.ToString(CultureInfo.InvariantCulture)})")), wrap);
            row++;
        }
        sheet.FreezeAt(headerRow, 1);
        return sheet.ToWorkbook("Concedii");
    }
}
