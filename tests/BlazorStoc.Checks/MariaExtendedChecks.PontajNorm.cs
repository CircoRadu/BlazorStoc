using Microsoft.Extensions.Configuration;
using MySqlConnector;
using BlazorStoc.Modules.Pontaj;
using BlazorStoc.Services;

namespace BlazorStoc.Checks;

public static partial class MariaExtendedChecks
{
    // PROP-0076 / PROP-0075: a position is normed per day or per month (the existing ones are per day); the month is filled in with the daily norm the first time it is opened
    // (working days only, empty days only, a month once, positions normed per month stay empty); a monthly norm has no daily balance; journal.
    private static async Task PontajNormAsync(IConfiguration configuration, IAccessControl admin, IAuditTrail audit, MySqlConnection probe)
    {
        var suffix = Suffix();
        var repository = new MariaPontajRepository(configuration, admin, audit);
        var since = DateTime.UtcNow;
        await Task.Delay(30);
        async Task<int> Events(string action) => (await audit.GetEventsAsync()).Count(item => item.TimestampUtc > since && item.EntityType == AuditEntities.Timesheet && item.Action == action);
        var worked = (await repository.GetDayTypesAsync()).First(type => type.Code == "L");
        var year = DateTime.Today.Year + 7; var month = 3;
        var first = new DateOnly(year, month, 1); var last = first.AddMonths(1).AddDays(-1);
        var daily = await repository.SaveEmployeeAsync(new PontajEmployee(0, "ExtNormZi" + suffix, "Ana", "Electrician", 6m, new DateOnly(2020, 1, 1), null, "", true, 0));
        var monthly = await repository.SaveEmployeeAsync(new PontajEmployee(0, "ExtNormLuna" + suffix, "Ion", "Consultant", 8m, new DateOnly(2020, 1, 1), null, "", true, 0, NormKind: PontajNorm.Monthly, MonthlyNormHours: 120m));
        try
        {
            Check(!daily.IsMonthlyNorm && daily.NormKind == PontajNorm.Daily && monthly.IsMonthlyNorm && monthly.MonthlyNormHours == 120m && monthly.NormText == "120 h/lună" && daily.NormText == "6 h/zi",
                "A position is normed per day (the default) or per month");
            var reloaded = (await repository.GetEmployeesAsync()).Single(item => item.Id == monthly.Id);
            Check(reloaded.IsMonthlyNorm && reloaded.MonthlyNormHours == 120m, "The monthly norm is kept in the database");
            await Rejects<PontajOperationException>(() => repository.SaveEmployeeAsync(monthly with { MonthlyNormHours = 0m }), "A monthly norm of 0 hours is refused");
            var renormed = await repository.SaveEmployeeAsync(monthly with { MonthlyNormHours = 140m });
            Check(renormed.MonthlyNormHours == 140m && await Events(AuditActions.PontajNormChanged) == 1, "Changing the norm of a position is journaled as its own operation");
            monthly = renormed;
            await Rejects<PontajOperationException>(() => repository.SaveEmployeeAsync(daily with { NormKind = "weekly" }), "An unknown kind of norm is refused");

            // A day typed by hand before the month is opened stays as it is.
            var firstMonday = first; while (firstMonday.DayOfWeek != DayOfWeek.Monday) firstMonday = firstMonday.AddDays(1);
            await repository.TimeDaysAsync([daily.Id], firstMonday, firstMonday, worked.Id, 0m, "", true);
            await repository.SetDayHoursAsync(daily.Id, firstMonday, 10m);

            var result = await repository.PrefillMonthAsync(year, month);
            var days = (await repository.GetDaysAsync(first, last)).ToList();
            var mine = days.Where(day => day.EmployeeId == daily.Id).ToList();
            var holidays = new HashSet<DateOnly>((await repository.GetCalendarAsync(year)).Where(day => day.Date.Month == month).Select(day => day.Date));
            var workingDays = PontajRules.Days(first, last).Count(day => !PontajRules.IsWeekend(day) && !holidays.Contains(day));
            Check(mine.Count == workingDays && mine.All(day => !PontajRules.IsWeekend(day.Date) && !holidays.Contains(day.Date)), "The month is filled in on the working days of a position normed per day");
            Check(mine.Where(day => day.Date != firstMonday).All(day => day.Hours == 6m && day.DayTypeId == worked.Id) && mine.Single(day => day.Date == firstMonday).Hours == 10m,
                "The days are filled in with the daily norm and a day already timed is not changed");
            Check(days.All(day => day.EmployeeId != monthly.Id), "A position normed per month stays empty");
            Check(result.Days >= workingDays - 1 && result.Employees >= 1 && await Events(AuditActions.PontajMonthPrefilled) == 1, "The filling in is journaled");
            await repository.ClearDaysAsync([daily.Id], first, first.AddDays(6));
            var again = await repository.PrefillMonthAsync(year, month);
            Check(again.Days == 0 && (await repository.GetDaysAsync(first, last)).Count(day => day.EmployeeId == daily.Id) == mine.Count - mine.Count(day => day.Date <= first.AddDays(6)),
                "A month is filled in once: a day deleted by hand is not filled in again");
            Check((await repository.PrefillMonthAsync(DateTime.Today.Year - 1, 1)).Days == 0, "A month in the past is never filled in");

            // A monthly norm has no daily difference: hours by hand on a day open no balance.
            var tuesday = first; while (tuesday.DayOfWeek != DayOfWeek.Tuesday) tuesday = tuesday.AddDays(1);
            await repository.TimeDaysAsync([monthly.Id], tuesday, tuesday, worked.Id, 0m, "", true);
            await repository.SetDayHoursAsync(monthly.Id, tuesday, 12m);
            Check((await repository.GetBalancesAsync()).All(item => item.EmployeeId != monthly.Id), "Hours worked over 8 on a position normed per month open no balance");
        }
        finally
        {
            await ExecuteAsync(probe, "DELETE FROM pontaj_zile WHERE work_date BETWEEN @a AND @b", ("@a", first.ToDateTime(TimeOnly.MinValue)), ("@b", last.ToDateTime(TimeOnly.MinValue)));
            await ExecuteAsync(probe, "DELETE FROM pontaj_luni_precompletate WHERE pre_year=@y AND pre_month=@m", ("@y", year), ("@m", month));
            foreach (var id in new[] { daily.Id, monthly.Id })
            {
                await ExecuteAsync(probe, "DELETE FROM pontaj_solduri WHERE employee_id=@id", ("@id", id));
                await ExecuteAsync(probe, "DELETE FROM pontaj_angajati WHERE id=@id", ("@id", id));
            }
        }
    }
}
