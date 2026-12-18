using System.Globalization;

namespace BlazorStoc.Modules.Pontaj;

// Domain of the Pontaj (timesheet) module: employees (a register of its own, apart from the application users), the editable register of day types,
// the timed days, the balances (days to recover / days worked extra, with their settlements) and the calendar of non-working days.

public static class PontajHoursModes
{
    /// <summary>Hours are asked and counted as worked (a worked day, a delegation).</summary>
    public const string Worked = "ore_lucrate";
    /// <summary>A whole day without worked hours (leave, holiday, day off).</summary>
    public const string WholeDay = "zi_fara_ore";
    /// <summary>An unexcused absence.</summary>
    public const string Absence = "absenta";

    public static readonly IReadOnlyList<(string Value, string Label)> All =
    [
        (Worked, "Ore lucrate (implicit norma angajatului)"),
        (WholeDay, "Zi întreagă fără ore lucrate"),
        (Absence, "Absență nemotivată")
    ];

    public static string Label(string value) => All.FirstOrDefault(item => item.Value == value).Label ?? value;

    /// <summary>What the choice does in the monthly timesheet and in the totals, in words for the user (BUG-0058).</summary>
    public static string Explain(string value) => value switch
    {
        Worked => "Ziua se pontează cu norma de ore a angajatului (de exemplu 8) și se adună în totalul orelor lucrate din lună; orele zilei se pot schimba apoi cu creionul din celulă (1–16). Peste normă apar ca „lucrat în plus”. Alegerea pentru „Zi lucrată”, delegație.",
        WholeDay => "Ziua se pontează întreagă, fără să introduci ore: nu adaugă ore lucrate, dar nici nu se socotește absență. Alegerea pentru concedii, sărbători, zile libere.",
        Absence => "Ziua se pontează ca neprezentare, fără ore lucrate și fără motiv; apare ca absență în totalul lunii.",
        _ => ""
    };
}

public static class PontajColors
{
    // The names map to the classes pontaj-color-<name> of app.css (tokens of the palette).
    public static readonly IReadOnlyList<(string Value, string Label)> All =
    [
        ("verde", "Verde"), ("albastru", "Albastru"), ("rosu", "Roșu"), ("galben", "Galben"), ("portocaliu", "Portocaliu"), ("violet", "Violet"), ("gri", "Gri")
    ];

    // The palette of the window of a type of day: the named colours (with the colour of their text, to show the swatch and to start the colour picker from it) and a few more ready colours.
    public static readonly IReadOnlyList<(string Value, string Label, string Hex)> Palette =
    [
        ("verde", "Verde", "#3a8964"), ("albastru", "Albastru", "#1c4a82"), ("rosu", "Roșu", "#a63a32"), ("galben", "Galben", "#a78135"), ("portocaliu", "Portocaliu", "#e8590c"),
        ("violet", "Violet", "#4a2a82"), ("gri", "Gri", "#5a6d68"), ("#0e7490", "Turcoaz", "#0e7490"), ("#be185d", "Roz", "#be185d"), ("#7c4a1d", "Maro", "#7c4a1d"),
        ("#4d7c0f", "Lime", "#4d7c0f"), ("#334155", "Albastru-gri", "#334155")
    ];

    /// <summary>A named colour of the palette or a free colour written as #rrggbb.</summary>
    public static bool IsValid(string? color) => !string.IsNullOrEmpty(color) && (All.Any(item => item.Value == color) || IsHex(color));

    public static bool IsHex(string? color) => color is { Length: 7 } && color[0] == '#' && color.Skip(1).All(Uri.IsHexDigit);

    public static string Normalize(string? color) => IsHex(color) ? color!.ToLowerInvariant() : color ?? "";

    /// <summary>The CSS class of a named colour; a free colour has no class (it is painted by <see cref="Style"/>).</summary>
    public static string Class(string color) => IsHex(color) ? "" : $"pontaj-color-{color}";

    /// <summary>The colours of a type of day as RRGGBB: a tint as background and a darker shade as text (the chip of the legend), for a named colour or a free one (the Excel export paints the cells with them).</summary>
    public static (string Background, string Text) Tint(string color)
    {
        var hex = IsHex(color) ? color : Palette.FirstOrDefault(item => item.Value == color).Hex ?? "#5a6d68";
        var red = Convert.ToInt32(hex.Substring(1, 2), 16);
        var green = Convert.ToInt32(hex.Substring(3, 2), 16);
        var blue = Convert.ToInt32(hex.Substring(5, 2), 16);
        string Mix(double toward, double weight) => $"{(int)Math.Round(red * (1 - weight) + toward * weight):X2}{(int)Math.Round(green * (1 - weight) + toward * weight):X2}{(int)Math.Round(blue * (1 - weight) + toward * weight):X2}";
        return (Mix(255, .85), Mix(0, .4));
    }

    /// <summary>The inline style of a free colour (a tint of it as background and a darker shade as text); null for a named colour.</summary>
    public static string? Style(string color)
    {
        if (!IsHex(color)) return null;
        var red = Convert.ToInt32(color.Substring(1, 2), 16);
        var green = Convert.ToInt32(color.Substring(3, 2), 16);
        var blue = Convert.ToInt32(color.Substring(5, 2), 16);
        string Mix(int part, double toward, double weight) => Math.Round(part * (1 - weight) + toward * weight).ToString(CultureInfo.InvariantCulture);
        return $"background:rgb({Mix(red, 255, .85)},{Mix(green, 255, .85)},{Mix(blue, 255, .85)});color:rgb({Mix(red, 0, .4)},{Mix(green, 0, .4)},{Mix(blue, 0, .4)})";
    }
}

public static class PontajBalanceKinds
{
    public const string ToRecover = "de_recuperat";
    public const string ExtraWorked = "lucrat_in_plus";
    public const string Open = "deschis";
    public const string Closed = "inchis";

    public static string KindLabel(string kind) => kind == ToRecover ? "De recuperat" : "Lucrat în plus";
    public static string StateLabel(string kind, string state) =>
        state == Open ? "Deschis" : kind == ToRecover ? "Recuperat" : "Compensat";
}

public static class PontajNorm
{
    public const string Daily = "daily";
    public const string Monthly = "monthly";
    public const decimal MaximumMonthlyHours = 744m;
}

public sealed record PontajEmployee(int Id, string LastName, string FirstName, string JobTitle, decimal NormHours, DateOnly? HireDate, DateOnly? EndDate,
    string Notes, bool Active, int Version, int? PersonId = null, string Phone = "", string Email = "", DateOnly? BirthDate = null, int Number = 0,
    string NormKind = PontajNorm.Daily, decimal MonthlyNormHours = 0, bool MealVouchers = false)
{
    // PROP-0076: a position is normed per day (NormHours, the timesheet of a month is filled in with it) or per month (MonthlyNormHours: nothing is filled in; the person who makes the timesheet decides when and how many hours were worked).
    public bool IsMonthlyNorm => NormKind == PontajNorm.Monthly;
    /// <summary>"8 h/zi" or "160 h/lună".</summary>
    public string NormText => IsMonthlyNorm ? $"{MonthlyNormHours:0.##} h/lună" : $"{NormHours:0.##} h/zi";
    // Number: the current number of the row in the register of the employees (1..N, the order of Nomenclatoare -> Angajati). The monthly timesheet and its Excel export follow the same ORDER but number their own list (1..N of the month).
    /// <summary>The positions (contracts) of one person share this key: the id of the first one.</summary>
    public int PersonKey => PersonId ?? Id;

    public string FullName => $"{LastName} {FirstName}".Trim();

    /// <summary>The name with the position, for lists where one person can appear once per position (one record per employment contract).</summary>
    public string NameWithJob => string.IsNullOrWhiteSpace(JobTitle) ? FullName : $"{FullName} · {JobTitle.Trim()}";

    /// <summary>The employee is listed on a month while active and employed on at least one of its days.</summary>
    public bool IsListedIn(int year, int month)
    {
        var first = new DateOnly(year, month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        if (!Active) return false;
        if (HireDate is { } hired && hired > last) return false;
        if (EndDate is { } ended && ended < first) return false;
        return true;
    }

    /// <summary>The employee is employed on the day (hire date reached, end date not passed).</summary>
    public bool IsEmployedOn(DateOnly date) => (HireDate is null || HireDate <= date) && (EndDate is null || EndDate >= date);
}

/// <summary>ConsumesLeave: the day counts against the annual leave of rest. CreatesRecovery: a day timed with the type opens a balance to recover (the leave of absence).</summary>
public sealed record PontajDayType(int Id, string Name, string Code, string Color, string HoursMode, int SortOrder, bool IsCommon, bool Active, bool ConsumesLeave = false, bool CreatesRecovery = false);

public sealed record PontajDay(int Id, int EmployeeId, DateOnly Date, int DayTypeId, decimal Hours, string Notes);

public sealed record PontajSettlement(int Id, int BalanceId, DateOnly Date, decimal Hours, string Description);

public sealed record PontajBalance(int Id, int EmployeeId, string Kind, DateOnly Date, decimal Hours, string State, string Description, int? LinkedId,
    IReadOnlyList<PontajSettlement> Settlements, DateOnly? SourceDate = null)
{
    public bool IsOpen => State == PontajBalanceKinds.Open;
}

public sealed record PontajCalendarDay(int Id, DateOnly Date, string Name, int DayTypeId, bool Generated);

/// <summary>A generated timesheet: the data it is drawn from (one per employee and month; generating again replaces it). The PDF, the view and the print are drawn from these data.</summary>
public sealed record PontajStoredSheet(int Id, int EmployeeId, int Year, int Month, string EmployeeName, int Number, string CompanyName, IReadOnlyList<int> OffDays,
    string GeneratedBy, DateTime GeneratedUtc)
{
    public string MonthTitle => $"{PontajRules.MonthName(Month)} {Year}";
}

public sealed record PontajPrefillResult(int Days, int Employees);

public sealed record PontajGenerateResult(int Generated, int Replaced);

/// <summary>One employee's balance: the open hours to recover, the open extra hours and the net (extra minus to recover).</summary>
public sealed record PontajEmployeeBalance(PontajEmployee Employee, decimal OpenToRecover, decimal OpenExtra)
{
    public decimal Net => OpenExtra - OpenToRecover;
}

/// <summary>The totals of one employee on a month: hours worked, and the days and hours per day type.</summary>
public sealed record PontajMonthTotals(decimal WorkedHours, IReadOnlyDictionary<int, (int Days, decimal Hours)> ByType);

public sealed class PontajOperationException(string message) : Exception(message);

/// <summary>
/// The seniority in a position (PROP-0061, PROP-0062): never typed, always counted from the hire date of THAT position (contract) to today, or to its end date when the contract ended
/// before today. Written as years, months and days ("2 ani, 3 luni și 5 zile").
/// </summary>
public static class PontajSeniority
{
    /// <summary>Whole years, months and days from <paramref name="from"/> to <paramref name="to"/>; null when the position has not started yet on <paramref name="to"/>.</summary>
    public static (int Years, int Months, int Days)? Between(DateOnly from, DateOnly to)
    {
        if (from > to) return null;
        var months = (to.Year - from.Year) * 12 + to.Month - from.Month;
        if (to.Day < from.Day) months--;
        var anchor = from.AddMonths(months);
        return (months / 12, months % 12, to.DayNumber - anchor.DayNumber);
    }

    /// <summary>The seniority of a position as text; "–" without a hire date or before it.</summary>
    public static string Text(DateOnly? hire, DateOnly? end, DateOnly today)
    {
        if (hire is not { } start) return "–";
        var until = end is { } ended && ended < today ? ended : today;
        if (Between(start, until) is not { } span) return "–";
        var parts = new List<string>();
        if (span.Years > 0) parts.Add(Unit(span.Years, "an", "ani"));
        if (span.Months > 0) parts.Add(Unit(span.Months, "lună", "luni"));
        if (span.Days > 0 || parts.Count == 0) parts.Add(Unit(span.Days, "zi", "zile"));
        return parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts.Take(parts.Count - 1))} și {parts[^1]}";
    }

    public static string Text(PontajEmployee employee, DateOnly today) => Text(employee.HireDate, employee.EndDate, today);

    // Romanian numbers from 20 up take "de" (20 de ani, 105 zile); 1 is singular.
    private static string Unit(int count, string singular, string plural) =>
        count == 1 ? $"1 {singular}" : count != 0 && count % 100 is 0 or >= 20 ? $"{count} de {plural}" : $"{count} {plural}";
}

public static class PontajRules
{
    public const string ConcurrentMessage = "Înregistrarea a fost modificată între timp. Reîncarcă pagina.";
    public const decimal MaximumHoursPerDay = 24m;

    public static string Required(string? value, string message, int max)
    {
        var text = (value ?? "").Trim();
        if (text.Length == 0) throw new PontajOperationException(message);
        if (text.Length > max) throw new PontajOperationException($"Textul poate avea cel mult {max} de caractere.");
        return text;
    }

    public static bool IsEmail(string value) => System.Text.RegularExpressions.Regex.IsMatch(value, @"^[^@\s]+@[^@\s]+\.[^@\s]+$");

    public static string Optional(string? value, int max)
    {
        var text = (value ?? "").Trim();
        if (text.Length > max) throw new PontajOperationException($"Textul poate avea cel mult {max} de caractere.");
        return text;
    }

    /// <summary>Most hours worked on one day, as set by the administrator (PROP-0067): whole hours, from 1 to 16.</summary>
    public const decimal MaximumWorkedHoursPerDay = 16m;

    public static decimal CheckWorkedHours(decimal hours)
    {
        if (hours < 1 || hours > MaximumWorkedHoursPerDay || hours != decimal.Truncate(hours))
            throw new PontajOperationException($"Orele lucrate într-o zi trebuie să fie un număr întreg între 1 și {MaximumWorkedHoursPerDay:0}.");
        return hours;
    }

    public static decimal CheckHours(decimal hours, bool allowZero = false)
    {
        if (hours < 0 || hours > MaximumHoursPerDay || (!allowZero && hours == 0))
            throw new PontajOperationException($"Numărul de ore trebuie să fie între {(allowZero ? "0" : "0,25")} și {MaximumHoursPerDay:0}.");
        return decimal.Round(hours, 2);
    }

    public static IEnumerable<DateOnly> Days(DateOnly from, DateOnly to)
    {
        if (to < from) throw new PontajOperationException("Data de sfârșit nu poate fi înaintea celei de început.");
        if (to.DayNumber - from.DayNumber > 366) throw new PontajOperationException("Perioada poate avea cel mult un an.");
        for (var day = from; day <= to; day = day.AddDays(1)) yield return day;
    }

    public static bool IsWeekend(DateOnly date) => date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    /// <summary>The days off of a month (the day numbers): Saturdays, Sundays and the days of the calendar of the firm.</summary>
    public static IReadOnlyList<int> OffDays(int year, int month, IEnumerable<PontajCalendarDay> calendar)
    {
        var holidays = calendar.Where(day => day.Date.Year == year && day.Date.Month == month).Select(day => day.Date.Day).ToHashSet();
        return [.. Enumerable.Range(1, DateTime.DaysInMonth(year, month)).Where(day => holidays.Contains(day) || IsWeekend(new DateOnly(year, month, day)))];
    }

    /// <summary>"2 zile și 3 ore" for hours measured against the norm of the day; the sign is kept.</summary>
    public static string HoursText(decimal hours, decimal norm)
    {
        var sign = hours < 0 ? "-" : "";
        var value = Math.Abs(hours);
        if (norm <= 0) norm = 8m;
        var days = (int)(value / norm);
        var rest = value - days * norm;
        var restText = rest.ToString("0.##", CultureInfo.GetCultureInfo("ro-RO"));
        if (days == 0) return $"{sign}{restText} ore";
        return rest == 0 ? $"{sign}{days} {(days == 1 ? "zi" : "zile")}" : $"{sign}{days} {(days == 1 ? "zi" : "zile")} și {restText} ore";
    }

    public static string DisplayDate(DateOnly date) => date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    // The names of the days and of the months start with a capital letter (Luni, Decembrie) wherever the module shows them.
    /// <summary>The short name of the day for the header of the month grid: L, M, Mi, J, V, S, D.</summary>
    public static string WeekdayShort(DateOnly date) => date.DayOfWeek switch
    {
        DayOfWeek.Monday => "L", DayOfWeek.Tuesday => "M", DayOfWeek.Wednesday => "Mi", DayOfWeek.Thursday => "J", DayOfWeek.Friday => "V", DayOfWeek.Saturday => "S", _ => "D"
    };

    public static string WeekdayName(DateOnly date) => Capitalized(CultureInfo.GetCultureInfo("ro-RO").DateTimeFormat.GetDayName(date.DayOfWeek));

    public static string MonthName(int month) => Capitalized(CultureInfo.GetCultureInfo("ro-RO").DateTimeFormat.GetMonthName(month));

    private static string Capitalized(string text) => text.Length == 0 ? text : char.ToUpper(text[0], CultureInfo.GetCultureInfo("ro-RO")) + text[1..];

    /// <summary>The hours counted for a day: the typed hours for a worked type, none for the others.</summary>
    public static decimal CountedHours(PontajDayType type, decimal hours) => type.HoursMode == PontajHoursModes.Worked ? hours : 0m;

    public static PontajMonthTotals Totals(IEnumerable<PontajDay> days, IReadOnlyDictionary<int, PontajDayType> types)
    {
        decimal worked = 0;
        var byType = new Dictionary<int, (int Days, decimal Hours)>();
        foreach (var day in days)
        {
            if (!types.TryGetValue(day.DayTypeId, out var type)) continue;
            var hours = CountedHours(type, day.Hours);
            worked += hours;
            byType[type.Id] = byType.TryGetValue(type.Id, out var current) ? (current.Days + 1, current.Hours + hours) : (1, hours);
        }
        return new PontajMonthTotals(worked, byType);
    }

    public static IReadOnlyList<PontajEmployeeBalance> Balances(IEnumerable<PontajEmployee> employees, IEnumerable<PontajBalance> balances)
    {
        var open = balances.Where(balance => balance.IsOpen).ToLookup(balance => balance.EmployeeId);
        return [.. employees.Select(employee => new PontajEmployeeBalance(employee,
            open[employee.Id].Where(b => b.Kind == PontajBalanceKinds.ToRecover).Sum(b => b.Hours),
            open[employee.Id].Where(b => b.Kind == PontajBalanceKinds.ExtraWorked).Sum(b => b.Hours)))];
    }

    // Legal holidays of Romania (Codul muncii, art. 139): the fixed dates and the Orthodox Easter and Pentecost, computed. A starting point the operator checks each year.
    public static IReadOnlyList<(DateOnly Date, string Name)> LegalHolidays(int year)
    {
        var easter = OrthodoxEaster(year);
        var pentecost = easter.AddDays(49);
        // Two holidays can fall on the same day (in 2026 the second day of Pentecost is 1 June): one calendar day with both names.
        return [.. All().GroupBy(item => item.Date).OrderBy(group => group.Key).Select(group => (group.Key, string.Join(" / ", group.Select(item => item.Name))))];

        (DateOnly Date, string Name)[] All() =>
        [
            (new(year, 1, 1), "Anul Nou"), (new(year, 1, 2), "A doua zi de Anul Nou"), (new(year, 1, 6), "Boboteaza"), (new(year, 1, 7), "Sfântul Ioan Botezătorul"), (new(year, 1, 24), "Ziua Unirii Principatelor Române"),
            (easter.AddDays(-2), "Vinerea Mare"), (easter, "Paștele ortodox"), (easter.AddDays(1), "A doua zi de Paște"),
            (new(year, 5, 1), "Ziua Muncii"), (new(year, 6, 1), "Ziua Copilului"),
            (pentecost, "Rusaliile"), (pentecost.AddDays(1), "A doua zi de Rusalii"),
            (new(year, 8, 15), "Adormirea Maicii Domnului"), (new(year, 11, 30), "Sfântul Andrei"), (new(year, 12, 1), "Ziua Națională a României"),
            (new(year, 12, 25), "Crăciunul"), (new(year, 12, 26), "A doua zi de Crăciun")
        ];
    }

    // Meeus algorithm for the Julian Easter, moved to the Gregorian calendar (valid for 1900-2099).
    public static DateOnly OrthodoxEaster(int year)
    {
        var a = year % 4;
        var b = year % 7;
        var c = year % 19;
        var d = (19 * c + 15) % 30;
        var e = (2 * a + 4 * b - d + 34) % 7;
        var month = (d + e + 114) / 31;
        var day = (d + e + 114) % 31 + 1;
        return new DateOnly(year, month, day).AddDays(13);
    }
}

public interface IPontajRepository
{
    // Employees
    Task<IReadOnlyList<PontajEmployee>> GetEmployeesAsync(CancellationToken cancellationToken = default);
    Task<PontajEmployee> SaveEmployeeAsync(PontajEmployee employee, CancellationToken cancellationToken = default);
    Task SetEmployeeActiveAsync(PontajEmployee employee, bool active, CancellationToken cancellationToken = default);
    /// <summary>Moves a row of the register to the place <paramref name="toIndex"/> (counted from 0 among all the employees); the register, the monthly timesheet and the sheets follow the new order.</summary>
    Task MoveEmployeeAsync(int employeeId, int toIndex, CancellationToken cancellationToken = default);
    Task DeleteEmployeeAsync(PontajEmployee employee, CancellationToken cancellationToken = default);

    // Day types
    Task<IReadOnlyList<PontajDayType>> GetDayTypesAsync(CancellationToken cancellationToken = default);
    Task<PontajDayType> SaveDayTypeAsync(PontajDayType type, CancellationToken cancellationToken = default);
    Task SetDayTypeActiveAsync(PontajDayType type, bool active, CancellationToken cancellationToken = default);
    Task MoveDayTypeAsync(int id, bool up, CancellationToken cancellationToken = default);
    Task DeleteDayTypeAsync(PontajDayType type, CancellationToken cancellationToken = default);
    Task<int> RestoreCommonDayTypesAsync(CancellationToken cancellationToken = default);

    /// <summary>PROP-0075: the first time a month (the current one or a later one) is opened it is filled in with the daily norm: every working day of every position normed per day gets a worked day with the hours of the norm; only empty days are filled, a month is done once, positions normed per month stay empty. Returns the number of days written (0 when the month was already done or is in the past).</summary>
    Task<PontajPrefillResult> PrefillMonthAsync(int year, int month, CancellationToken cancellationToken = default);
    Task<int> CountDaysOfTypeAsync(int typeId, CancellationToken cancellationToken = default);

    // Timed days
    Task<IReadOnlyList<PontajDay>> GetDaysAsync(DateOnly from, DateOnly to, int? employeeId = null, CancellationToken cancellationToken = default);
    /// <summary>Times the days of the period for the employees (an existing day is replaced). Returns the number of days written.</summary>
    Task<int> TimeDaysAsync(IReadOnlyList<int> employeeIds, DateOnly from, DateOnly to, int dayTypeId, decimal hours, string notes, bool skipWeekendsAndHolidays,
        CancellationToken cancellationToken = default);
    Task ClearDaysAsync(IReadOnlyList<int> employeeIds, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);
    /// <summary>Sets by hand the hours worked on a day already timed with a worked-hours type; the difference from the norm goes to the balance (extra / to recover).</summary>
    Task SetDayHoursAsync(int employeeId, DateOnly day, decimal hours, CancellationToken cancellationToken = default);

    // Balances
    Task<IReadOnlyList<PontajBalance>> GetBalancesAsync(string? kind = null, CancellationToken cancellationToken = default);
    Task<int> AddBalanceAsync(int employeeId, string kind, DateOnly from, DateOnly to, decimal hours, string description, CancellationToken cancellationToken = default);
    Task<PontajBalance> UpdateBalanceAsync(PontajBalance balance, DateOnly date, decimal hours, string description, CancellationToken cancellationToken = default);
    Task DeleteBalanceAsync(PontajBalance balance, CancellationToken cancellationToken = default);
    Task SettleBalanceAsync(PontajBalance balance, IReadOnlyList<(DateOnly Date, decimal Hours)> dates, string description, CancellationToken cancellationToken = default);
    Task ReopenBalanceAsync(PontajBalance balance, CancellationToken cancellationToken = default);
    Task LinkBalancesAsync(PontajBalance extra, PontajBalance toRecover, CancellationToken cancellationToken = default);

    // Leave of rest per calendar year
    Task<IReadOnlyList<PontajLeaveSummary>> GetLeaveAsync(int year, int? employeeId = null, CancellationToken cancellationToken = default);
    Task<decimal?> GetLeaveEntitlementAsync(int employeeId, int year, CancellationToken cancellationToken = default);
    Task SaveLeaveEntitlementAsync(int employeeId, int year, decimal days, CancellationToken cancellationToken = default);
    Task SaveLeaveManualAsync(int employeeId, int year, decimal usedDays, decimal? carriedDays, CancellationToken cancellationToken = default);
    Task SetLeaveExcludedAsync(int employeeId, DateOnly date, bool excluded, CancellationToken cancellationToken = default);

    // Calendar of non-working days
    Task<IReadOnlyList<PontajCalendarDay>> GetCalendarAsync(int year, CancellationToken cancellationToken = default);
    Task<int> GenerateHolidaysAsync(int year, CancellationToken cancellationToken = default);
    Task<PontajCalendarDay> SaveCalendarDayAsync(PontajCalendarDay day, CancellationToken cancellationToken = default);
    Task DeleteCalendarDayAsync(PontajCalendarDay day, CancellationToken cancellationToken = default);

    // Generated timesheets (one per employee and month; the last generated stays)
    Task<IReadOnlyList<PontajStoredSheet>> GetSheetsAsync(CancellationToken cancellationToken = default);
    /// <summary>Generates the sheets of the month for the employees (null or empty = every employee listed on the month), one sheet each; a sheet that already exists is replaced.</summary>
    Task<PontajGenerateResult> GenerateSheetsAsync(int year, int month, IReadOnlyCollection<int>? employeeIds, string companyName, CancellationToken cancellationToken = default);
    Task DeleteSheetAsync(PontajStoredSheet sheet, CancellationToken cancellationToken = default);
    /// <summary>Deletes every generated sheet of the month; returns how many.</summary>
    Task<int> DeleteSheetsOfMonthAsync(int year, int month, CancellationToken cancellationToken = default);

    // Timesheet export (journal of the downloads and of the prints)
    Task RecordSheetAsync(string action, string details, CancellationToken cancellationToken = default);
}
