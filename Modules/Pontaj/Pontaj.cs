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
        (Worked, "Ore lucrate (se cere numărul de ore)"),
        (WholeDay, "Zi întreagă fără ore lucrate"),
        (Absence, "Absență nemotivată")
    ];

    public static string Label(string value) => All.FirstOrDefault(item => item.Value == value).Label ?? value;
}

public static class PontajColors
{
    // The names map to the classes pontaj-color-<name> of app.css (tokens of the palette).
    public static readonly IReadOnlyList<(string Value, string Label)> All =
    [
        ("verde", "Verde"), ("albastru", "Albastru"), ("rosu", "Roșu"), ("galben", "Galben"), ("portocaliu", "Portocaliu"), ("violet", "Violet"), ("gri", "Gri")
    ];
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

public sealed record PontajEmployee(int Id, string LastName, string FirstName, string JobTitle, decimal NormHours, DateOnly? HireDate, DateOnly? EndDate,
    string Notes, bool Active, int Version)
{
    public string FullName => $"{LastName} {FirstName}".Trim();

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

public sealed record PontajDayType(int Id, string Name, string Code, string Color, string HoursMode, int SortOrder, bool IsCommon, bool Active);

public sealed record PontajDay(int Id, int EmployeeId, DateOnly Date, int DayTypeId, decimal Hours, string Notes);

public sealed record PontajSettlement(int Id, int BalanceId, DateOnly Date, decimal Hours, string Description);

public sealed record PontajBalance(int Id, int EmployeeId, string Kind, DateOnly Date, decimal Hours, string State, string Description, int? LinkedId,
    IReadOnlyList<PontajSettlement> Settlements)
{
    public bool IsOpen => State == PontajBalanceKinds.Open;
}

public sealed record PontajCalendarDay(int Id, DateOnly Date, string Name, int DayTypeId, bool Generated);

/// <summary>One employee's balance: the open hours to recover, the open extra hours and the net (extra minus to recover).</summary>
public sealed record PontajEmployeeBalance(PontajEmployee Employee, decimal OpenToRecover, decimal OpenExtra)
{
    public decimal Net => OpenExtra - OpenToRecover;
}

/// <summary>The totals of one employee on a month: hours worked, and the days and hours per day type.</summary>
public sealed record PontajMonthTotals(decimal WorkedHours, IReadOnlyDictionary<int, (int Days, decimal Hours)> ByType);

public sealed class PontajOperationException(string message) : Exception(message);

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

    public static string Optional(string? value, int max)
    {
        var text = (value ?? "").Trim();
        if (text.Length > max) throw new PontajOperationException($"Textul poate avea cel mult {max} de caractere.");
        return text;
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

    public static string WeekdayName(DateOnly date) => CultureInfo.GetCultureInfo("ro-RO").DateTimeFormat.GetDayName(date.DayOfWeek);

    public static string MonthName(int month) => CultureInfo.GetCultureInfo("ro-RO").DateTimeFormat.GetMonthName(month);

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
            (new(year, 1, 1), "Anul Nou"), (new(year, 1, 2), "A doua zi de Anul Nou"), (new(year, 1, 24), "Ziua Unirii Principatelor Române"),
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
    Task DeleteEmployeeAsync(PontajEmployee employee, CancellationToken cancellationToken = default);

    // Day types
    Task<IReadOnlyList<PontajDayType>> GetDayTypesAsync(CancellationToken cancellationToken = default);
    Task<PontajDayType> SaveDayTypeAsync(PontajDayType type, CancellationToken cancellationToken = default);
    Task SetDayTypeActiveAsync(PontajDayType type, bool active, CancellationToken cancellationToken = default);
    Task MoveDayTypeAsync(int id, bool up, CancellationToken cancellationToken = default);
    Task DeleteDayTypeAsync(PontajDayType type, CancellationToken cancellationToken = default);
    Task<int> RestoreCommonDayTypesAsync(CancellationToken cancellationToken = default);
    Task<int> CountDaysOfTypeAsync(int typeId, CancellationToken cancellationToken = default);

    // Timed days
    Task<IReadOnlyList<PontajDay>> GetDaysAsync(DateOnly from, DateOnly to, int? employeeId = null, CancellationToken cancellationToken = default);
    /// <summary>Times the days of the period for the employees (an existing day is replaced). Returns the number of days written.</summary>
    Task<int> TimeDaysAsync(IReadOnlyList<int> employeeIds, DateOnly from, DateOnly to, int dayTypeId, decimal hours, string notes, bool skipWeekendsAndHolidays,
        CancellationToken cancellationToken = default);
    Task ClearDaysAsync(IReadOnlyList<int> employeeIds, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    // Balances
    Task<IReadOnlyList<PontajBalance>> GetBalancesAsync(string? kind = null, CancellationToken cancellationToken = default);
    Task<int> AddBalanceAsync(int employeeId, string kind, DateOnly from, DateOnly to, decimal hours, string description, CancellationToken cancellationToken = default);
    Task<PontajBalance> UpdateBalanceAsync(PontajBalance balance, DateOnly date, decimal hours, string description, CancellationToken cancellationToken = default);
    Task DeleteBalanceAsync(PontajBalance balance, CancellationToken cancellationToken = default);
    Task SettleBalanceAsync(PontajBalance balance, IReadOnlyList<(DateOnly Date, decimal Hours)> dates, string description, CancellationToken cancellationToken = default);
    Task ReopenBalanceAsync(PontajBalance balance, CancellationToken cancellationToken = default);
    Task LinkBalancesAsync(PontajBalance extra, PontajBalance toRecover, CancellationToken cancellationToken = default);

    // Calendar of non-working days
    Task<IReadOnlyList<PontajCalendarDay>> GetCalendarAsync(int year, CancellationToken cancellationToken = default);
    Task<int> GenerateHolidaysAsync(int year, CancellationToken cancellationToken = default);
    Task<PontajCalendarDay> SaveCalendarDayAsync(PontajCalendarDay day, CancellationToken cancellationToken = default);
    Task DeleteCalendarDayAsync(PontajCalendarDay day, CancellationToken cancellationToken = default);

    // Timesheet export
    Task RecordSheetAsync(string action, string details, CancellationToken cancellationToken = default);
}
