using System.Globalization;

namespace BlazorStoc.Modules.Pontaj;

/// <summary>The leave data kept for an employee and a calendar year: the annual entitlement, the days already taken that were entered by hand (the year before the timesheet was kept
/// here) and the carried-over days entered by hand (null = computed from the previous year).</summary>
public sealed record PontajLeaveRow(decimal Entitlement, decimal ManualUsed, decimal? ManualCarry);

/// <summary>A period of leave: consecutive working days (a weekend or a holiday between two of them does not break it); Days counts the working days only.</summary>
public sealed record PontajLeaveInterval(DateOnly From, DateOnly To, int Days)
{
    public string Text => From == To ? PontajRules.DisplayDate(From) : $"{PontajRules.DisplayDate(From)} – {PontajRules.DisplayDate(To)}";
}

/// <summary>A weekend or holiday day worked: it earns one day of leave unless it is paid instead (Excluded) or it was used to recover a day of absence (UsedForRecovery).</summary>
public sealed record PontajEarnedDay(DateOnly Date, string Reason, decimal Hours, bool Excluded, bool UsedForRecovery)
{
    public bool Counts => !Excluded && !UsedForRecovery;
}

public sealed record PontajLeaveSummary(PontajEmployee Employee, int Year, bool HasRow, decimal AnnualEntitlement, decimal Entitlement, decimal Carried, bool CarriedManual,
    decimal ManualUsed, decimal PontajUsed, decimal Earned, IReadOnlyList<PontajLeaveInterval> Intervals, IReadOnlyList<PontajEarnedDay> EarnedDays)
{
    public decimal Total => Entitlement + Carried + Earned;
    public decimal Used => PontajUsed + ManualUsed;
    public decimal Remaining => Total - Used;
    /// <summary>The carried-over days still unused: the oldest days are used first.</summary>
    public decimal CarriedRemaining => Carried - Math.Min(Carried, Math.Max(0, Used));
    public int CarriedFromYear => Year - 1;
}

public static class PontajLeaveRules
{
    public const decimal MaximumDays = 60m;

    /// <summary>The entitlement of the year: the full annual value, or its share by the days of the year the employee is employed (hire date, end date), rounded up to a whole day.</summary>
    public static decimal Prorated(decimal annual, PontajEmployee employee, int year)
    {
        var first = new DateOnly(year, 1, 1);
        var last = new DateOnly(year, 12, 31);
        var start = employee.HireDate is { } hired && hired > first ? hired : first;
        var end = employee.EndDate is { } ended && ended < last ? ended : last;
        if (start > last || end < first || end < start) return 0m;
        if (start == first && end == last) return annual;
        var span = end.DayNumber - start.DayNumber + 1;
        var daysInYear = DateTime.IsLeapYear(year) ? 366 : 365;
        return Math.Min(annual, Math.Ceiling(annual * span / daysInYear));
    }

    public static decimal CheckDays(decimal days, string message)
    {
        if (days < 0 || days > MaximumDays) throw new PontajOperationException(message);
        return decimal.Round(days, 2);
    }

    /// <summary>The days without the trailing zeros of the database scale (21.00 becomes 21, 10.50 stays 10.5), for the fields of a form.</summary>
    public static decimal Plain(decimal days) => days / 1.0000000000000000000000000000m;

    public static string DaysText(decimal days) => days.ToString("0.##", CultureInfo.GetCultureInfo("ro-RO"));

    /// <summary>Groups the leave days into periods: two days are in the same period when every day between them is a day off.</summary>
    public static IReadOnlyList<PontajLeaveInterval> Intervals(IEnumerable<DateOnly> usedDates, Func<DateOnly, bool> isDayOff)
    {
        var result = new List<PontajLeaveInterval>();
        DateOnly? from = null, last = null;
        var count = 0;
        foreach (var date in usedDates.Distinct().OrderBy(date => date))
        {
            if (last is { } previous && Between(previous, date, isDayOff)) { last = date; count++; continue; }
            if (from is { } start) result.Add(new(start, last!.Value, count));
            from = last = date;
            count = 1;
        }
        if (from is { } open) result.Add(new(open, last!.Value, count));
        return result;
    }

    private static bool Between(DateOnly previous, DateOnly next, Func<DateOnly, bool> isDayOff)
    {
        for (var day = previous.AddDays(1); day < next; day = day.AddDays(1)) if (!isDayOff(day)) return false;
        return true;
    }

    private static string WeekdayName(DateOnly date) => date.DayOfWeek == DayOfWeek.Saturday ? "Sâmbătă" : "Duminică";

    /// <summary>The leave of every employee for the year. rows holds the data per (employee, year); days the timesheet days of the years involved; calendar the non-working days of the firm
    /// (date → name); excluded the worked days paid instead of compensated; balances give the days used to recover a day of absence (they earn no leave).</summary>
    public static IReadOnlyList<PontajLeaveSummary> Summarize(IReadOnlyList<PontajEmployee> employees, int year, IReadOnlyDictionary<(int Employee, int Year), PontajLeaveRow> rows,
        IReadOnlyList<PontajDay> days, IReadOnlyList<PontajDayType> types, IReadOnlyDictionary<DateOnly, string> calendar, IReadOnlySet<(int Employee, DateOnly Date)> excluded,
        IReadOnlyList<PontajBalance> balances)
    {
        var typeById = types.ToDictionary(type => type.Id);
        bool IsDayOff(DateOnly date) => PontajRules.IsWeekend(date) || calendar.ContainsKey(date);
        var recovery = balances.Where(balance => balance.Kind == PontajBalanceKinds.ToRecover)
            .SelectMany(balance => balance.Settlements.Select(settlement => (balance.EmployeeId, settlement.Date))).ToHashSet();
        var daysByEmployee = days.GroupBy(day => day.EmployeeId).ToDictionary(group => group.Key, group => group.ToList());
        var cache = new Dictionary<(int, int), PontajLeaveSummary>();

        PontajLeaveSummary Compute(PontajEmployee employee, int y)
        {
            if (cache.TryGetValue((employee.Id, y), out var known)) return known;
            var hasRow = rows.TryGetValue((employee.Id, y), out var row);
            row ??= new PontajLeaveRow(0m, 0m, null);
            var own = daysByEmployee.TryGetValue(employee.Id, out var list) ? list.Where(day => day.Date.Year == y).ToList() : [];
            var used = own.Where(day => typeById.TryGetValue(day.DayTypeId, out var type) && type.ConsumesLeave && !IsDayOff(day.Date)).Select(day => day.Date).ToList();
            var earned = own.Where(day => IsDayOff(day.Date) && day.Hours > 0 && typeById.TryGetValue(day.DayTypeId, out var type) && type.HoursMode == PontajHoursModes.Worked)
                .OrderBy(day => day.Date)
                .Select(day => new PontajEarnedDay(day.Date, calendar.TryGetValue(day.Date, out var name) ? name : WeekdayName(day.Date), day.Hours,
                    excluded.Contains((employee.Id, day.Date)), recovery.Contains((employee.Id, day.Date)))).ToList();
            decimal carried = 0m;
            var manualCarry = false;
            if (hasRow && row.ManualCarry is { } manual) { carried = manual; manualCarry = true; }
            else if (rows.ContainsKey((employee.Id, y - 1))) carried = CarryOut(employee, y - 1);
            var summary = new PontajLeaveSummary(employee, y, hasRow, row.Entitlement, Prorated(row.Entitlement, employee, y), carried, manualCarry, row.ManualUsed, used.Count,
                earned.Count(item => item.Counts), Intervals(used, IsDayOff), earned);
            cache[(employee.Id, y)] = summary;
            return summary;
        }

        // What a year hands over to the next: its own days (entitlement and earned) that were not used, after the days carried into it were used first; never negative.
        decimal CarryOut(PontajEmployee employee, int y)
        {
            var summary = Compute(employee, y);
            var own = summary.Entitlement + summary.Earned;
            return Math.Max(0m, own - Math.Max(0m, summary.Used - summary.Carried));
        }

        return [.. employees.Select(employee => Compute(employee, year))];
    }
}
