using BlazorStoc.Modules;
using BlazorStoc.Modules.Pontaj;
using BlazorStoc.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BlazorStoc.Checks;

// The Pontaj module: the legal holidays computed from rules, the balance (extra minus to recover), the hours text, the employees listed on a month, the totals per day type, the sheets,
// the registration and the permission. Pure logic: the storage is covered by the MariaDB checks.
public static class PontajModuleChecks
{
    public static Task RunAsync(Action<bool, string> check)
    {
        Holidays(check);
        Balances(check);
        Employees(check);
        Sheets(check);
        Leave(check);
        Wiring(check);
        return Task.CompletedTask;
    }

    private static void Holidays(Action<bool, string> check)
    {
        check(PontajRules.OrthodoxEaster(2025) == new DateOnly(2025, 4, 20) && PontajRules.OrthodoxEaster(2026) == new DateOnly(2026, 4, 12) && PontajRules.OrthodoxEaster(2027) == new DateOnly(2027, 5, 2),
            "Pontaj: the Orthodox Easter is computed (20.04.2025, 12.04.2026, 02.05.2027)");
        var holidays = PontajRules.LegalHolidays(2026).ToDictionary(item => item.Date, item => item.Name);
        check(holidays.Count == 16 && holidays[new DateOnly(2026, 1, 6)] == "Boboteaza" && holidays[new DateOnly(2026, 1, 7)] == "Sfântul Ioan Botezătorul" && holidays.ContainsKey(new DateOnly(2026, 4, 10)) && holidays.ContainsKey(new DateOnly(2026, 4, 13)) && holidays.ContainsKey(new DateOnly(2026, 5, 31)),
            "Pontaj: the legal holidays of 2026 include Good Friday, Easter Monday and Pentecost");
        check(holidays[new DateOnly(2026, 6, 1)].Contains("Ziua Copilului") && holidays[new DateOnly(2026, 6, 1)].Contains("Rusalii"),
            "Pontaj: two holidays on the same day (1 June 2026) are one calendar day with both names");
        check(PontajRules.LegalHolidays(2027).Count == 17, "Pontaj: a year without a coinciding date has 17 legal holidays");
    }

    private static void Balances(Action<bool, string> check)
    {
        var anna = new PontajEmployee(1, "Popescu", "Ana", "", 8m, null, null, "", true, 0);
        var ion = new PontajEmployee(2, "Ionescu", "Ion", "", 8m, null, null, "", true, 0);
        PontajBalance Entry(int id, int employee, string kind, decimal hours, string state) => new(id, employee, kind, new DateOnly(2026, 3, id), hours, state, "", null, []);
        var balances = new[]
        {
            Entry(1, 1, PontajBalanceKinds.ExtraWorked, 8m, PontajBalanceKinds.Open), Entry(2, 1, PontajBalanceKinds.ExtraWorked, 4m, PontajBalanceKinds.Open),
            Entry(3, 1, PontajBalanceKinds.ToRecover, 8m, PontajBalanceKinds.Open), Entry(4, 1, PontajBalanceKinds.ExtraWorked, 8m, PontajBalanceKinds.Closed),
            Entry(5, 2, PontajBalanceKinds.ToRecover, 16m, PontajBalanceKinds.Open)
        };
        var result = PontajRules.Balances([anna, ion], balances).ToDictionary(item => item.Employee.Id);
        check(result[1].OpenExtra == 12m && result[1].OpenToRecover == 8m && result[1].Net == 4m && result[2].Net == -16m,
            "Pontaj: the net balance is the open extra hours minus the open hours to recover; a closed entry does not count");
        check(PontajRules.HoursText(20m, 8m) == "2 zile și 4 ore" && PontajRules.HoursText(-8m, 8m) == "-1 zi" && PontajRules.HoursText(3m, 8m) == "3 ore",
            "Pontaj: hours are shown as days and hours against the norm of the day");

        // PROP-0061/0062: the seniority in a position is counted from its hire date, to today or to the end of the contract.
        var today = new DateOnly(2026, 12, 8);
        check(PontajSeniority.Text(new DateOnly(2024, 9, 3), null, today) == "2 ani, 3 luni și 5 zile"
            && PontajSeniority.Text(new DateOnly(2026, 12, 8), null, today) == "0 zile" && PontajSeniority.Text(new DateOnly(2026, 11, 8), null, today) == "1 lună"
            && PontajSeniority.Text(new DateOnly(2006, 12, 7), null, today) == "20 de ani și 1 zi" && PontajSeniority.Text(new DateOnly(2025, 12, 8), null, today) == "1 an"
            && PontajSeniority.Text(new DateOnly(2026, 1, 31), null, today) == "10 luni și 8 zile" && PontajSeniority.Text(new DateOnly(2000, 2, 29), null, new DateOnly(2001, 2, 28)) == "11 luni și 30 de zile",
            "Pontaj: the seniority is counted in years, months and days from the hire date, with the Romanian plural (1 an, 2 ani, 20 de ani)");
        check(PontajSeniority.Text(new DateOnly(2020, 1, 10), new DateOnly(2022, 3, 12), today) == "2 ani, 2 luni și 2 zile" && PontajSeniority.Text(new DateOnly(2020, 1, 10), new DateOnly(2030, 1, 1), today) == "6 ani, 10 luni și 28 de zile"
            && PontajSeniority.Text(null, null, today) == "–" && PontajSeniority.Text(new DateOnly(2027, 1, 1), null, today) == "–",
            "Pontaj: the seniority stops at the end of the contract when it ended, is empty without a hire date or before the contract starts");
    }

    private static void Employees(Action<bool, string> check)
    {
        var employee = new PontajEmployee(1, "Popescu", "Ana", "", 8m, new DateOnly(2026, 3, 15), new DateOnly(2026, 5, 10), "", true, 0);
        check(!employee.IsListedIn(2026, 2) && employee.IsListedIn(2026, 3) && employee.IsListedIn(2026, 5) && !employee.IsListedIn(2026, 6) && !(employee with { Active = false }).IsListedIn(2026, 4),
            "Pontaj: an employee is listed only on the months between the hire and the end date, and only while active");
        check(!employee.IsEmployedOn(new DateOnly(2026, 3, 14)) && employee.IsEmployedOn(new DateOnly(2026, 3, 15)) && employee.IsEmployedOn(new DateOnly(2026, 5, 10)) && !employee.IsEmployedOn(new DateOnly(2026, 5, 11)),
            "Pontaj: an employee is employed from the hire date to the end date, both included");
    }

    private static void Sheets(Action<bool, string> check)
    {
        var worked = new PontajDayType(1, "Zi lucrată", "L", "verde", PontajHoursModes.Worked, 1, true, true);
        var leave = new PontajDayType(2, "Concediu de odihnă", "CO", "albastru", PontajHoursModes.WholeDay, 2, true, true);
        var types = new[] { worked, leave };
        var employee = new PontajEmployee(1, "Popescu", "Ana", "Contabil", 8m, null, null, "", true, 0);
        var days = new[]
        {
            new PontajDay(1, 1, new DateOnly(2026, 3, 2), 1, 8m, ""), new PontajDay(2, 1, new DateOnly(2026, 3, 3), 1, 6m, ""),
            new PontajDay(3, 1, new DateOnly(2026, 3, 4), 2, 0m, ""), new PontajDay(4, 1, new DateOnly(2026, 3, 5), 2, 0m, "")
        };
        var totals = PontajRules.Totals(days, types.ToDictionary(type => type.Id));
        check(totals.WorkedHours == 14m && totals.ByType[2] == (2, 0m) && totals.ByType[1] == (2, 14m), "Pontaj: only the types with worked hours add to the hours; every type counts its days");
        var calendar = new[] { new PontajCalendarDay(1, new DateOnly(2026, 3, 9), "Zi liberă a firmei", 2, false) };
        var off = PontajRules.OffDays(2026, 3, calendar);
        check(off.Count == 10 && off.Contains(1) && off.Contains(7) && off.Contains(9) && off.Contains(29) && !off.Contains(2), "Pontaj: the days off of a month are the weekends and the days of the calendar of the firm");
        var sheet = new PontajStoredSheet(1, employee.Id, 2026, 3, employee.FullName, 5, "SC Test SRL", off, "admin", new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc));
        var writer = new PontajSheetPdfWriter();
        var pdf = writer.Write([sheet]);
        check(pdf.Length > 1000 && pdf[0] == (byte)'%' && pdf[1] == (byte)'P', "Pontaj: the PDF of a generated sheet is produced from its data");
        int Pages(byte[] bytes) { using var document = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(bytes), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import); return document.PageCount; }
        var landscape = PontajPrintOptions.From("peisaj", "A5", "late", false, "gri", 3, true);
        check(Pages(pdf) == 1 && Pages(writer.Write([sheet], PontajPrintOptions.From(null, null, null, null, null, 3, null))) == 3, "Pontaj: each sheet is repeated for the number of copies and a fitted sheet stays on one page");
        check(Pages(writer.Write([sheet, sheet with { Id = 2, Number = 6 }], PontajPrintOptions.Default)) == 2 && Pages(writer.Write([sheet], landscape)) >= 3 * 2, "Pontaj: a sheet that does not fit at 100% continues on the next page (landscape A5, tall rows)");
        check(PontajPrintOptions.From("x", "A3", "?", null, "?", 99, null) == PontajPrintOptions.Default with { Copies = PontajPrintOptions.MaximumCopies }, "Pontaj: unknown print properties fall back to the defaults and the copies are limited");
        check(PontajColors.IsValid("verde") && PontajColors.IsValid("#0E7490") && !PontajColors.IsValid("#12345") && !PontajColors.IsValid("roz") && PontajColors.Normalize("#0E7490") == "#0e7490" && PontajColors.Class("#0e7490") == "" && PontajColors.Class("verde") == "pontaj-color-verde" && PontajColors.Style("verde") is null && PontajColors.Style("#ff0000") == "background:rgb(255,217,217);color:rgb(153,0,0)", "Pontaj: a colour of a type of day is a named one or a free #rrggbb, painted by a class or by a tint of it");
        check(Enumerable.Range(7, 7).Select(day => PontajRules.WeekdayShort(new DateOnly(2026, 12, day))).SequenceEqual(["L", "M", "Mi", "J", "V", "S", "D"]), "Pontaj: the grid header shows L, M, Mi, J, V, S, D above the days");
        check(PontajRules.MonthName(12) == "Decembrie" && PontajRules.WeekdayName(new DateOnly(2026, 12, 5)) == "Sâmbătă", "Pontaj: the names of the months and of the days start with a capital letter");
        check(CompanySettingsRules.Initial("SC Firma SRL") == 'F' && CompanySettingsRules.Initial("S.C. electric standard prest S.R.L.") == 'E' && CompanySettingsRules.Initial("  Alfa SC ") == 'A' && CompanySettingsRules.Initial("SRL") == 'S' && CompanySettingsRules.Initial("PFA Ionescu") == 'I' && CompanySettingsRules.Initial("") == '?', "Company: the letter of the brand skips the legal forms (SC, SRL, SA, PFA ...)");
        check(CompanySettingsRules.DisplayName("SC ELECTRIC STANDARD PREST SRL") == "ELECTRIC STANDARD PREST" && CompanySettingsRules.DisplayName("S.C. Alfa S.R.L.") == "Alfa" && CompanySettingsRules.DisplayName("SRL") == "SRL" && CompanySettingsRules.DisplayName("Delta PFA Sud") == "Delta Sud", "Company: the brand shows the name without the legal forms (SC, SRL, PFA ...)");
        // The Excel export: employees on rows, days on columns painted by type; the types of day on the right after two empty columns (symbol, colour, explanation).
        var excel = PontajMonthExcel.Build(2026, 3, types, [employee], days, calendar);
        using var excelStream = new MemoryStream(excel);
        var book = BlazorStoc.Services.XlsxReader.Read(excelStream);
        var grid = book.Sheet("Pontaj");
        var found = grid is null ? [] : Enumerable.Range(1, grid.LastRow).SelectMany(row => Enumerable.Range(1, grid.LastColumn).Select(column => (row, column, text: grid.Text(row, column)))).ToList();
        var totalHeader = found.FirstOrDefault(cell => cell.text == "Ore lucrate");
        var symbolHeader = found.FirstOrDefault(cell => cell.text == "Simbol");
        var legend = found.Where(cell => cell.row > symbolHeader.row).ToList();
        check(grid is not null && totalHeader.column > 0 && symbolHeader.column == 2 && symbolHeader.row > totalHeader.row + 1 && found.Any(cell => cell.text == "Nr." && cell.column == 1) && grid!.Number(totalHeader.row + 1, 1) == 1d
              && !found.Any(cell => cell.column > totalHeader.column && cell.text.Length > 0)
              && found.Any(cell => cell.text.StartsWith("Popescu Ana")) && found.Any(cell => cell.text == "6" && cell.column < totalHeader.column) && found.Count(cell => cell.text == "8" && cell.column < totalHeader.column) >= 1
              && grid!.Number(found.First(cell => cell.text.StartsWith("Popescu Ana")).row, totalHeader.column) == 14d
              && legend.Any(cell => cell.text == "L") && legend.Any(cell => cell.text == "CO") && !found.Any(cell => cell.text is "Culoare" or "Verde" or "Albastru")
              && legend.Any(cell => cell.text.StartsWith("Concediu de odihnă — ")),
            "Pontaj Excel: the grid has the employee, the hours of the worked days (as on the page) and the codes of the other days, the total hours, and the legend (symbol and explanation, no colour column) is under the table");
        // The title starts with the company; the legend lists only the types of day that appear in the month.
        var unused = new PontajDayType(99, "Tip nefolosit", "ZZ", "roz", PontajHoursModes.Worked, 9, false, true);
        using var titled = new MemoryStream(PontajMonthExcel.Build(2026, 3, [.. types, unused], [employee], days, calendar, "SC Firma SRL"));
        var titledGrid = BlazorStoc.Services.XlsxReader.Read(titled).Sheet("Pontaj");
        var titledCells = titledGrid is null ? [] : Enumerable.Range(1, titledGrid.LastRow).SelectMany(row => Enumerable.Range(1, titledGrid.LastColumn).Select(column => titledGrid.Text(row, column))).ToList();
        check(titledCells.Contains("SC Firma SRL") && titledCells.Contains("Pontaj Martie 2026") && titledCells.Any(text => text.StartsWith("Generat la ")) && titledCells.IndexOf("SC Firma SRL") < titledCells.FindIndex(text => text.StartsWith("Generat la "))
              && !titledCells.Contains("ZZ") && titledCells.Contains("L") && titledCells.Contains("CO"),
            "Pontaj Excel: the file starts with the name of the company, then the date of the export, then the title; the legend lists only the types of day used in that month");
        using var raw = new System.IO.Compression.ZipArchive(new MemoryStream(PontajMonthExcel.Build(2026, 3, types, [employee with { JobTitle = "Electrician" }], days, calendar, "SC Firma SRL")));
        string Part(string path) { using var reader = new StreamReader(raw.GetEntry(path)!.Open()); return reader.ReadToEnd(); }
        var sheetXml = Part("xl/worksheets/sheet1.xml"); var workbookXml = Part("xl/workbook.xml"); var stylesXml = Part("xl/styles.xml");
        check(sheetXml.Contains("paperSize=\"9\"") && sheetXml.Contains("orientation=\"landscape\"") && sheetXml.Contains("fitToWidth=\"1\"") && workbookXml.Contains("_xlnm.Print_Titles") && workbookXml.Contains("$5:$5")
              && stylesXml.Contains("<sz val=\"13\"/>") && stylesXml.Contains("<sz val=\"12\"/>") && stylesXml.Contains("<sz val=\"14\"/>") && sheetXml.Contains("<sz val=\"11\"/>") && sheetXml.Contains("Electrician"),
            "Pontaj Excel: A4 landscape, header of the table repeated on every page, fonts 14 (company) / 13 (header) / 12 (table) and the job title under the name in font 11");
        check(System.Text.RegularExpressions.Regex.Matches(sheetXml, @"<mergeCell ref=""C\d+:AH\d+""/>").Count >= 2, "Pontaj Excel: the explanation of the legend (header and rows) is one merged cell over the columns of the days and the total");
        check(PontajColors.Tint("#ff0000") == ("FFD9D9", "990000") && PontajColors.Tint("verde").Background.Length == 6, "Pontaj Excel: the cells take the tint and the text colour of the type of day");
    }

    private static void Leave(Action<bool, string> check)
    {
        PontajEmployee Person(int id, string last, DateOnly? hired = null, DateOnly? ended = null) => new(id, last, "X", "", 8m, hired, ended, "", true, 0);
        // The entitlement of the year of the hire (or of the end): by the days employed, rounded up to a whole day; a full year is the annual value.
        check(PontajLeaveRules.Prorated(21m, Person(1, "A"), 2026) == 21m && PontajLeaveRules.Prorated(21m, Person(1, "A", new DateOnly(2026, 7, 1)), 2026) == 11m
              && PontajLeaveRules.Prorated(21m, Person(1, "A", null, new DateOnly(2026, 3, 31)), 2026) == 6m && PontajLeaveRules.Prorated(21m, Person(1, "A", new DateOnly(2026, 12, 15)), 2026) == 1m
              && PontajLeaveRules.Prorated(21m, Person(1, "A", new DateOnly(2027, 1, 1)), 2026) == 0m && PontajLeaveRules.Prorated(21m, Person(1, "A", new DateOnly(2020, 5, 5)), 2026) == 21m,
            "Pontaj leave: the entitlement of the year of the hire or of the end is proportional to the days employed, rounded up; a full year is the annual value");
        // Periods of leave: Friday and Monday are one period (the weekend between them is not counted), Wednesday is another.
        bool Off(DateOnly date) => PontajRules.IsWeekend(date);
        var periods = PontajLeaveRules.Intervals([new DateOnly(2026, 8, 17), new DateOnly(2026, 8, 14), new DateOnly(2026, 8, 19)], Off);
        check(periods.Count == 2 && periods[0].From == new DateOnly(2026, 8, 14) && periods[0].To == new DateOnly(2026, 8, 17) && periods[0].Days == 2 && periods[1].From == periods[1].To && periods[1].Days == 1
              && periods[0].Text == "14.08.2026 – 17.08.2026" && periods[1].Text == "19.08.2026" && PontajLeaveRules.Intervals([], Off).Count == 0,
            "Pontaj leave: consecutive working days form one period (a weekend between two days does not break it) and the weekend is not counted");

        var worked = new PontajDayType(1, "Zi lucrată", "L", "verde", PontajHoursModes.Worked, 1, true, true);
        var rest = new PontajDayType(2, "Concediu de odihnă", "CO", "albastru", PontajHoursModes.WholeDay, 2, true, true, ConsumesLeave: true);
        var absence = new PontajDayType(3, "Învoire", "I", "galben", PontajHoursModes.WholeDay, 3, true, true, CreatesRecovery: true);
        var types = new[] { worked, rest, absence };
        var calendar = new Dictionary<DateOnly, string> { [new DateOnly(2025, 12, 1)] = "Ziua Națională a României", [new DateOnly(2026, 1, 1)] = "Anul Nou" };
        var ana = Person(1, "Ana");
        var bob = Person(2, "Bob");
        var cara = Person(3, "Cara");
        var dan = Person(4, "Dan");
        var rows = new Dictionary<(int, int), PontajLeaveRow>
        {
            [(1, 2025)] = new(21m, 0m, null), [(1, 2026)] = new(21m, 2m, null),
            [(2, 2024)] = new(21m, 0m, null), [(2, 2025)] = new(21m, 0m, null), [(2, 2026)] = new(21m, 0m, null),
            [(3, 2025)] = new(21m, 30m, null), [(3, 2026)] = new(21m, 0m, null),
            [(4, 2026)] = new(21m, 0m, 5m)
        };
        var days = new List<PontajDay>();
        var id = 0;
        void Day(int employee, DateOnly date, int type, decimal hours) => days.Add(new PontajDay(++id, employee, date, type, hours, ""));
        for (var day = 1; day <= 5; day++) Day(1, new DateOnly(2025, 12, day), 2, 0m);        // 1 December is a holiday: 4 days count
        Day(1, new DateOnly(2026, 2, 2), 2, 0m); Day(1, new DateOnly(2026, 2, 3), 2, 0m);
        Day(1, new DateOnly(2026, 3, 7), 1, 8m);                                               // Saturday worked: +1
        Day(1, new DateOnly(2026, 3, 8), 1, 8m);                                               // Sunday worked, paid instead: 0
        Day(1, new DateOnly(2026, 1, 1), 1, 8m);                                               // holiday worked, used to recover a day: 0
        Day(1, new DateOnly(2026, 3, 9), 1, 8m);                                               // an ordinary Monday: nothing
        Day(1, new DateOnly(2026, 3, 14), 1, 0m);                                              // Saturday with no hours: nothing
        Day(1, new DateOnly(2026, 3, 10), 3, 0m);                                              // leave of absence: not a leave day
        var recovered = new PontajBalance(1, 1, PontajBalanceKinds.ToRecover, new DateOnly(2025, 11, 3), 8m, PontajBalanceKinds.Closed, "", null, [new PontajSettlement(1, 1, new DateOnly(2026, 1, 1), 8m, "")]);
        var excluded = new HashSet<(int, DateOnly)> { (1, new DateOnly(2026, 3, 8)) };
        var result = PontajLeaveRules.Summarize([ana, bob, cara, dan], 2026, rows, days, types, calendar, excluded, [recovered]);
        var a = result[0];
        check(a.PontajUsed == 2m && a.ManualUsed == 2m && a.Used == 4m && a.Carried == 17m && a.Earned == 1m && a.Total == 39m && a.Remaining == 35m && a.CarriedRemaining == 13m
              && a.Intervals.Count == 1 && a.Intervals[0].Days == 2 && a.EarnedDays.Count == 3 && a.EarnedDays.Count(item => item.Counts) == 1
              && a.EarnedDays.Single(item => item.Date == new DateOnly(2026, 1, 1)).UsedForRecovery && a.EarnedDays.Single(item => item.Date == new DateOnly(2026, 3, 8)).Excluded
              && a.EarnedDays.Single(item => item.Date == new DateOnly(2026, 3, 7)).Reason == "Sâmbătă" && a.EarnedDays.Single(item => item.Date == new DateOnly(2026, 1, 1)).Reason == "Anul Nou",
            "Pontaj leave: remaining = entitlement + carried + earned − taken (timesheet and manual); a holiday of the calendar is not a leave day; days paid or used to recover earn nothing");
        check(result[1].Carried == 21m && result[1].Remaining == 42m && result[2].Carried == 0m && result[2].Remaining == 21m && result[3].Carried == 5m && result[3].CarriedManual && result[3].Remaining == 26m,
            "Pontaj leave: only the unused days of the previous year are carried (a carried day not used expires after one year), never below zero, and a manual carry-over wins");
        // The day types: a recovery type opens balances, the leave type consumes; the Excel export has one row per employee.
        var excel = PontajLeaveExcel.Build(2026, result);
        using var stream = new MemoryStream(excel);
        var grid = BlazorStoc.Services.XlsxReader.Read(stream).Sheet("Concedii");
        var rowOfAna = grid is null ? 0 : Enumerable.Range(1, grid.LastRow).FirstOrDefault(row => grid.Text(row, 1) == "Ana X");
        check(grid is not null && rowOfAna > 0 && grid.Text(3, 9) == "Rămase" && grid.Number(rowOfAna, 9) == 35d && grid.Number(rowOfAna, 4) == 17d && grid.Text(rowOfAna, 10).Contains("02.02.2026 – 03.02.2026 (2)"),
            "Pontaj leave Excel: one row per employee with entitlement, carried, earned, taken, remaining and the periods of leave");
        // The report of one employee (page "Sold angajat"): the same content as an Excel workbook and as a PDF.
        var extra = new PontajBalance(2, 1, PontajBalanceKinds.ExtraWorked, new DateOnly(2026, 2, 7), 8m, PontajBalanceKinds.Open, "Sâmbătă lucrată", null, []);
        var report = new PontajEmployeeReport(ana, 2026, "SC Firma SRL", new DateTime(2026, 12, 8, 14, 5, 0), 0m, 8m, [recovered], [extra], a);
        using var reportStream = new MemoryStream(PontajEmployeeExcel.Build(report));
        var reportGrid = BlazorStoc.Services.XlsxReader.Read(reportStream).Sheet("Sold");
        var netRow = reportGrid is null ? 0 : Enumerable.Range(1, reportGrid.LastRow).FirstOrDefault(row => reportGrid.Text(row, 1) == "Sold net");
        check(reportGrid is not null && reportGrid.Text(1, 1).StartsWith("Ana X") && netRow > 0 && reportGrid.Number(netRow, 2) == 8d
              && Enumerable.Range(1, reportGrid.LastRow).Any(row => reportGrid.Text(row, 1) == "02.02.2026 – 03.02.2026") && Enumerable.Range(1, reportGrid.LastRow).Any(row => reportGrid.Text(row, 5) == "Sâmbătă lucrată"),
            "Pontaj employee report Excel: summary, balances with their state and description, and the leave of the year in one sheet");
        var pdf = new PontajEmployeePdfWriter().Write(report);
        using var pdfDocument = UglyToad.PdfPig.PdfDocument.Open(pdf);
        var pdfText = string.Join(" ", pdfDocument.GetPages().Select(page => page.Text));
        check(pdf.Length > 1000 && pdfText.Contains("Ana X") && pdfText.Contains("Sold net") && pdfText.Contains("Sâmbătă lucrată") && pdfText.Contains("Concediu de odihnă 2026") && report.FileStem == "sold-ana-x-2026",
            "Pontaj employee report PDF: the same content as the Excel, with Romanian diacritics, and the file named after the employee and the year");
    }

    private static void Wiring(Action<bool, string> check)
    {
        var module = new PontajModule();
        var registry = new ModuleRegistry();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        check(registry.Add(module, services, new ConfigurationBuilder().Build()) && module.Id == "pontaj" && module.Nav.Count == 0 && registry.StatusOf("pontaj") == ModuleStatus.Healthy,
            "Pontaj: the module registers and its menu section is built by MainLayout (no flat item)");
        check(Permissions.Modules.Any(item => item.Id == "pontaj" && item.Actions.Select(action => action.Id).OrderBy(id => id).SequenceEqual(["add", "delete", "edit", "export", "view"]))
            && !Permissions.DefaultUserKeys.Any(key => key.StartsWith("pontaj.", StringComparison.Ordinal)),
            "Pontaj: the permission module has view/add/edit/delete/export and the system type Utilizator does not get it by default");
        TestView.Mark("pontaj", false);   // the module registered above is in test view; the process-wide set must not leak into the checks that follow
        check(MariaSchemaMigrations.All.Any(migration => migration.Version == 102 && migration.ExpectedColumns.Any(column => column.Table == "pontaj_zile")),
            "Pontaj: migration 102 creates the tables of the module");
    }
}
