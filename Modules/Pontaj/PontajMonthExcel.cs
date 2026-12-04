using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace BlazorStoc.Modules.Pontaj;

/// <summary>
/// The monthly pontaj as an Excel workbook (.xlsx, written here as plain OOXML: no library). The table has the employees on rows and the days of the month on columns, each day
/// painted with the colour of its type of day (a weekend or a day of the calendar that nobody timed is filled in as on the page); under it are the types
/// of day used in that month with their symbol and explanation; the file starts with the name of the company and the date of the export. A4 landscape, header of the table repeated on every page.
/// </summary>
public static class PontajMonthExcel
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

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

    public static byte[] Build(int year, int month, IReadOnlyList<PontajDayType> types, IReadOnlyList<PontajEmployee> employees, IReadOnlyList<PontajDay> days, IReadOnlyList<PontajCalendarDay> calendar, string companyName = "", DateTime? generated = null)
    {
        var typeById = types.ToDictionary(type => type.Id);
        var lookup = days.ToDictionary(day => (day.EmployeeId, day.Date));
        var holidayTypes = calendar.GroupBy(day => day.Date).ToDictionary(group => group.Key, group => group.First().DayTypeId);
        var monthDays = Enumerable.Range(1, DateTime.DaysInMonth(year, month)).Select(day => new DateOnly(year, month, day)).ToList();
        PontajDayType? DefaultType(DateOnly day)
        {
            if (holidayTypes.TryGetValue(day, out var holidayType) && typeById.TryGetValue(holidayType, out var holiday) && holiday.Active) return holiday;
            return PontajRules.IsWeekend(day) ? types.FirstOrDefault(type => type.Code == "ZL" && type.Active) : null;
        }

        // Fonts: 14 bold for the name of the company, 13 bold for the header of the table, 12 for the table and the legend, 11 for the job title under the name.
        var sheet = new Sheet();
        var company = sheet.Style(bold: true, size: 14);
        var monthTitle = sheet.Style(bold: true, size: 13);
        var generatedStyle = sheet.Style(size: 12);
        var header = sheet.Style(bold: true, size: 13, fill: "E6EEEB", border: true, center: true);
        var headerLeft = sheet.Style(bold: true, size: 13, fill: "E6EEEB", border: true);
        var name = sheet.Style(size: 12, border: true);
        var nameWrap = sheet.Style(size: 12, border: true, wrap: true);
        var plain = sheet.Style(size: 12, border: true, center: true);
        var total = sheet.Style(bold: true, size: 12, border: true, center: true);

        // Columns: A the number of the row, B employee (the job title under the name), C.. the days, then the total. The legend of the types of day used in the month goes under the table.
        const int dayColumn = 3;
        var totalColumn = dayColumn + monthDays.Count;
        sheet.Width(1, 6); sheet.Width(2, 34);
        for (var index = 0; index < monthDays.Count; index++) sheet.Width(dayColumn + index, 6);
        sheet.Width(totalColumn, 13);

        var when = generated ?? DateTime.Now;
        if (!string.IsNullOrWhiteSpace(companyName)) sheet.Text(1, 1, companyName.Trim(), company);
        sheet.Text(2, 1, $"Generat la {when:dd.MM.yyyy HH:mm}", generatedStyle);
        sheet.Text(3, 1, $"Pontaj {PontajRules.MonthName(month)} {year}", monthTitle);
        const int headerRow = 5;
        sheet.Text(headerRow, 1, "Nr.", header);
        sheet.Text(headerRow, 2, "Angajat", headerLeft);
        for (var index = 0; index < monthDays.Count; index++) sheet.Number(headerRow, dayColumn + index, monthDays[index].Day, header);
        sheet.Text(headerRow, totalColumn, "Ore lucrate", header);

        var usedTypes = new HashSet<int>();
        var row = headerRow + 1;
        var number = 0;
        foreach (var employee in employees)
        {
            sheet.Number(row, 1, ++number, plain);
            if (employee.JobTitle.Trim().Length > 0) { sheet.NameWithJob(row, 2, employee.FullName, employee.JobTitle.Trim(), nameWrap, 12, 11); sheet.RowHeight(row, 34); }
            else sheet.Text(row, 2, employee.FullName, name);
            var worked = 0m;
            for (var index = 0; index < monthDays.Count; index++)
            {
                var day = monthDays[index];
                PontajDayType? type = null; PontajDay? entry = null;
                if (lookup.TryGetValue((employee.Id, day), out entry) && typeById.TryGetValue(entry.DayTypeId, out var typed)) type = typed;
                else type = DefaultType(day);
                if (type is null) { sheet.Text(row, dayColumn + index, "", plain); continue; }
                usedTypes.Add(type.Id);
                var (background, text) = PontajColors.Tint(type.Color);
                var style = sheet.Style(bold: true, size: 12, fill: background, color: text, border: true, center: true);
                var shown = entry is not null && type.HoursMode == PontajHoursModes.Worked && entry.Hours != employee.NormHours ? $"{type.Code} {Hours(entry.Hours)}" : type.Code;
                sheet.Text(row, dayColumn + index, shown, style);
                if (entry is not null && type.HoursMode == PontajHoursModes.Worked) worked += entry.Hours;
            }
            sheet.Number(row, totalColumn, worked, total, Hours(worked));
            row++;
        }
        if (employees.Count == 0) sheet.Text(row++, 2, "Nu există angajați activi în această lună.", name);
        // When the table runs over more pages, the header of the table is repeated at the top of each one.
        sheet.PrintTitleRow(headerRow);

        // The legend under the table has two columns: the symbol (column B, centred, in the colour of the type) and the explanation, one merged cell over the columns of the days and the total
        // (aligned left, the text wraps inside the merged cell and the row gets the height that holds it whole).
        var legendRow = row + 1;
        var explanationWrap = sheet.Style(size: 12, border: true, wrap: true);
        var explanationWidth = 6.0 * monthDays.Count + 13;
        void Explanation(int at, string text, int style, bool wrapped)
        {
            sheet.Text(at, dayColumn, text, style);
            for (var column = dayColumn + 1; column <= totalColumn; column++) sheet.Text(at, column, "", style);
            sheet.Merge(at, dayColumn, at, totalColumn);
            if (!wrapped) return;
            var lines = (int)Math.Ceiling(text.Length / (explanationWidth * 0.85));
            if (lines > 1) sheet.RowHeight(at, 16 * lines + 2);
        }
        sheet.Text(legendRow, 2, "Simbol", header);
        Explanation(legendRow, "Explicație", headerLeft, false);
        legendRow++;
        foreach (var type in types.Where(item => usedTypes.Contains(item.Id)))
        {
            var (background, text) = PontajColors.Tint(type.Color);
            sheet.Text(legendRow, 2, type.Code, sheet.Style(bold: true, size: 12, fill: background, color: text, border: true, center: true));
            var mode = PontajHoursModes.All.FirstOrDefault(item => item.Value == type.HoursMode).Label ?? "";
            Explanation(legendRow, mode.Length == 0 ? type.Name : $"{type.Name} — {mode}", explanationWrap, true);
            legendRow++;
        }
        sheet.FreezeAt(headerRow, 2);
        return sheet.ToWorkbook("Pontaj");
    }

    private static string Hours(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);


    /// <summary>A minimal worksheet: cells with inline text or numbers, styles, column widths and a frozen header; written as OOXML.</summary>
    internal sealed class Sheet
    {
        private readonly SortedDictionary<int, SortedDictionary<int, string>> rows = [];
        private readonly Dictionary<int, double> widths = [];
        private readonly List<string> fonts = ["<font><sz val=\"11\"/><name val=\"Calibri\"/></font>"];
        private readonly List<string> fills = ["<fill><patternFill patternType=\"none\"/></fill>", "<fill><patternFill patternType=\"gray125\"/></fill>"];
        private readonly List<string> formats = ["<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>"];
        private readonly Dictionary<string, int> styleIds = [];
        private int freezeRow, freezeColumn, printTitleRow;
        private readonly Dictionary<int, double> rowHeights = [];

        public int Style(bool bold = false, double size = 11, string? fill = null, string? color = null, bool border = false, bool center = false, bool wrap = false)
        {
            var key = $"{bold}|{size}|{fill}|{color}|{border}|{center}|{wrap}";
            if (styleIds.TryGetValue(key, out var existing)) return existing;
            var font = $"<font>{(bold ? "<b/>" : "")}<sz val=\"{size.ToString(CultureInfo.InvariantCulture)}\"/>{(color is null ? "" : $"<color rgb=\"FF{color}\"/>")}<name val=\"Calibri\"/></font>";
            var fontId = fonts.IndexOf(font); if (fontId < 0) { fonts.Add(font); fontId = fonts.Count - 1; }
            var fillXml = fill is null ? "" : $"<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF{fill}\"/><bgColor indexed=\"64\"/></patternFill></fill>";
            var fillId = 0;
            if (fill is not null) { fillId = fills.IndexOf(fillXml); if (fillId < 0) { fills.Add(fillXml); fillId = fills.Count - 1; } }
            var alignment = center || wrap ? $"<alignment{(center ? " horizontal=\"center\"" : "")} vertical=\"center\"{(wrap ? " wrapText=\"1\"" : "")}/>" : "";
            formats.Add($"<xf numFmtId=\"0\" fontId=\"{fontId}\" fillId=\"{fillId}\" borderId=\"{(border ? 1 : 0)}\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\"{(alignment.Length > 0 ? " applyAlignment=\"1\">" + alignment + "</xf>" : "/>")}");
            return styleIds[key] = formats.Count - 1;
        }

        public void Width(int column, double width) => widths[column] = width;
        public void FreezeAt(int row, int column) { freezeRow = row; freezeColumn = column; }
        public void PrintTitleRow(int row) => printTitleRow = row;
        public void RowHeight(int row, double points) => rowHeights[row] = points;
        private readonly List<string> merges = [];
        public void Merge(int row, int column, int lastRow, int lastColumn) => merges.Add($"{Ref(row, column)}:{Ref(lastRow, lastColumn)}");

        /// <summary>One cell with the name of the employee and, on a second line of the same cell, the job title in a smaller font.</summary>
        public void NameWithJob(int row, int column, string name, string job, int style, double nameSize, double jobSize)
        {
            string Run(string text, double size) => $"<r><rPr><sz val=\"{size.ToString(CultureInfo.InvariantCulture)}\"/><rFont val=\"Calibri\"/></rPr><t xml:space=\"preserve\">{SecurityElement.Escape(text)}</t></r>";
            Put(row, column, $"<c r=\"{Ref(row, column)}\" s=\"{style}\" t=\"inlineStr\"><is>{Run(name, nameSize)}{Run("\n" + job, jobSize)}</is></c>");
        }

        private void Put(int row, int column, string xml)
        {
            if (!rows.TryGetValue(row, out var cells)) rows[row] = cells = [];
            cells[column] = xml;
        }

        public void Text(int row, int column, string text, int style) =>
            Put(row, column, text.Length == 0 ? $"<c r=\"{Ref(row, column)}\" s=\"{style}\"/>" : $"<c r=\"{Ref(row, column)}\" s=\"{style}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{SecurityElement.Escape(text)}</t></is></c>");

        public void Number(int row, int column, decimal value, int style, string? text = null) =>
            Put(row, column, $"<c r=\"{Ref(row, column)}\" s=\"{style}\"><v>{(text ?? value.ToString(CultureInfo.InvariantCulture))}</v></c>");

        private static string Ref(int row, int column)
        {
            var letters = "";
            for (var number = column; number > 0; number = (number - 1) / 26) letters = (char)('A' + (number - 1) % 26) + letters;
            return letters + row.ToString(CultureInfo.InvariantCulture);
        }

        public byte[] ToWorkbook(string sheetName)
        {
            var xml = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
            xml.Append("<sheetPr><pageSetUpPr fitToPage=\"1\"/></sheetPr>");
            xml.Append("<sheetViews><sheetView workbookViewId=\"0\">");
            if (freezeRow > 0) xml.Append($"<pane xSplit=\"{freezeColumn}\" ySplit=\"{freezeRow}\" topLeftCell=\"{Ref(freezeRow + 1, freezeColumn + 1)}\" activePane=\"bottomRight\" state=\"frozen\"/>");
            xml.Append("</sheetView></sheetViews><sheetFormatPr defaultRowHeight=\"15\"/><cols>");
            foreach (var (column, width) in widths.OrderBy(item => item.Key)) xml.Append($"<col min=\"{column}\" max=\"{column}\" width=\"{width.ToString(CultureInfo.InvariantCulture)}\" customWidth=\"1\"/>");
            xml.Append("</cols><sheetData>");
            foreach (var (row, cells) in rows)
            {
                xml.Append(rowHeights.TryGetValue(row, out var height) ? $"<row r=\"{row}\" ht=\"{height.ToString(CultureInfo.InvariantCulture)}\" customHeight=\"1\">" : $"<row r=\"{row}\">");
                foreach (var (_, cell) in cells) xml.Append(cell);
                xml.Append("</row>");
            }
            xml.Append("</sheetData>");
            if (merges.Count > 0) xml.Append($"<mergeCells count=\"{merges.Count}\">{string.Concat(merges.Select(item => $"<mergeCell ref=\"{item}\"/>"))}</mergeCells>");
            xml.Append("<pageMargins left=\"0.4\" right=\"0.4\" top=\"0.5\" bottom=\"0.5\" header=\"0.3\" footer=\"0.3\"/><pageSetup paperSize=\"9\" orientation=\"landscape\" fitToWidth=\"1\" fitToHeight=\"0\"/></worksheet>");

            var styles = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
            styles.Append($"<fonts count=\"{fonts.Count}\">{string.Concat(fonts)}</fonts><fills count=\"{fills.Count}\">{string.Concat(fills)}</fills>");
            styles.Append("<borders count=\"2\"><border><left/><right/><top/><bottom/><diagonal/></border><border><left style=\"thin\"><color rgb=\"FFB9CFC7\"/></left><right style=\"thin\"><color rgb=\"FFB9CFC7\"/></right><top style=\"thin\"><color rgb=\"FFB9CFC7\"/></top><bottom style=\"thin\"><color rgb=\"FFB9CFC7\"/></bottom><diagonal/></border></borders>");
            styles.Append("<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>");
            styles.Append($"<cellXfs count=\"{formats.Count}\">{string.Concat(formats)}</cellXfs><cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles></styleSheet>");

            using var stream = new MemoryStream();
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                void Add(string path, string content)
                {
                    var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
                    using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                    writer.Write(content);
                }
                Add("[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/></Types>");
                Add("_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
                Add("xl/workbook.xml", $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"{SecurityElement.Escape(sheetName)}\" sheetId=\"1\" r:id=\"rId1\"/></sheets>{(printTitleRow > 0 ? $"<definedNames><definedName name=\"_xlnm.Print_Titles\" localSheetId=\"0\">'{SecurityElement.Escape(sheetName)}'!${printTitleRow}:${printTitleRow}</definedName></definedNames>" : "")}</workbook>");
                Add("xl/_rels/workbook.xml.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>");
                Add("xl/styles.xml", styles.ToString());
                Add("xl/worksheets/sheet1.xml", xml.ToString());
            }
            return stream.ToArray();
        }
    }
}
