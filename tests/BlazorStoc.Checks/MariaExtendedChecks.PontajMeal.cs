using Microsoft.Extensions.Configuration;
using MySqlConnector;
using BlazorStoc.Modules.Pontaj;
using BlazorStoc.Services;

namespace BlazorStoc.Checks;

public static partial class MariaExtendedChecks
{
    // Meal vouchers: the switch of a position (off by default, its change is journaled); a day timed as worked = one voucher (weekend / holiday worked too); the other days are listed with the
    // reason; the file name of the exports; the PDF and the Excel are produced.
    private static async Task PontajMealAsync(IConfiguration configuration, IAccessControl admin, IAuditTrail audit, MySqlConnection probe)
    {
        var suffix = Suffix();
        var repository = new MariaPontajRepository(configuration, admin, audit);
        var since = DateTime.UtcNow;
        await Task.Delay(30);
        async Task<int> Events(string action) => (await audit.GetEventsAsync()).Count(item => item.TimestampUtc > since && item.EntityType == AuditEntities.Timesheet && item.Action == action);
        var types = await repository.GetDayTypesAsync();
        var worked = types.First(type => type.Code == "L");
        var leaveType = types.First(type => type.HoursMode != PontajHoursModes.Worked && type.Code != "ZL" && type.Active);
        var year = DateTime.Today.Year + 8; var month = 5;
        var first = new DateOnly(year, month, 1); var last = first.AddMonths(1).AddDays(-1);
        var employee = await repository.SaveEmployeeAsync(new PontajEmployee(0, "ExtBon" + suffix, "Ana", "Electrician/Șef", 8m, new DateOnly(2020, 1, 1), null, "", true, 0));
        try
        {
            Check(!employee.MealVouchers, "A position generates no meal vouchers by default");
            var turned = await repository.SaveEmployeeAsync(employee with { MealVouchers = true });
            Check(turned.MealVouchers && (await repository.GetEmployeesAsync()).Single(item => item.Id == employee.Id).MealVouchers && await Events(AuditActions.PontajMealVouchersChanged) == 1, "The switch is kept and its change is journaled as its own operation");
            employee = turned;

            var monday = first; while (monday.DayOfWeek != DayOfWeek.Monday) monday = monday.AddDays(1);
            await repository.TimeDaysAsync([employee.Id], monday, monday.AddDays(2), worked.Id, 0m, "", true);          // Monday - Wednesday worked
            await repository.TimeDaysAsync([employee.Id], monday.AddDays(3), monday.AddDays(3), leaveType.Id, 0m, "", true); // Thursday: other type
            var saturday = monday.AddDays(5);
            await repository.TimeDaysAsync([employee.Id], saturday, saturday, worked.Id, 0m, "", false);                    // a Saturday worked

            var report = await PontajMealVouchers.LoadAsync(repository, employee.Id, year, month, "Firma");
            var result = report!.Month;
            var calendar = (await repository.GetCalendarAsync(year)).Where(day => day.Date.Month == month).Select(day => day.Date).ToHashSet();
            var workingDays = PontajRules.Days(first, last).Count(day => !PontajRules.IsWeekend(day) && !calendar.Contains(day));
            Check(result.WorkedDays == 4 && result.Vouchers == 4, "A day timed as worked is one voucher, also on a weekend");
            Check(result.WorkingDays == workingDays, "The working days are the days of the month without weekends and public holidays");
            Check(result.OtherCount == DateTime.DaysInMonth(year, month) - 4 && result.OtherDays.Any(day => day.Date == monday.AddDays(3) && day.Code == leaveType.Code), "The other days are listed, the leave day with its type");
            Check(result.OtherDays.Any(day => PontajRules.IsWeekend(day.Date) && day.Explanation.Contains("weekend")) && result.OtherDays.Any(day => !PontajRules.IsWeekend(day.Date) && day.Explanation.Contains("nepontat")), "A weekend and a working day not timed have their own explanation");
            var groups = result.Groups;
            Check(groups.Sum(group => group.Count()) == result.OtherCount && groups.Select(group => group.Key).Distinct().Count() == groups.Count && groups.Any(group => group.Key == leaveType.Name && group.Count() == 1) && groups.Any(group => group.Key == "Zi liberă (weekend)"), "The other days are grouped by type of day (one section per type, the worked ones excluded)");
            var yearly = await PontajMealVouchers.LoadYearAsync(repository, employee, year);
            Check(yearly.Count == 12 && yearly[month - 1].Vouchers == 4 && yearly.Sum(item => item.Vouchers) == 4, "The year has twelve months and sums the vouchers");
            Check(report.FileStem == $"ExtBon{suffix} Ana-Electrician Sef-Situatie bonuri de masa-05-{year}" || report.FileStem.EndsWith($"-Situatie bonuri de masa-05-{year}"), "The name of the exported file is Name-Function-Situatie bonuri de masa-MM-YYYY");
            var firm = await PontajMealVouchersCompany.LoadAsync(repository, year, month, "Firma Test SRL");
            var mine = firm!.Month.Rows.Where(row => row.Employee.Id == employee.Id).ToList();
            Check(mine.Count == 1 && mine[0].Vouchers == 4 && firm.Month.Vouchers >= 4 && firm.Month.WorkingDays == workingDays, "The situation of the firm lists the position that generates vouchers, with its vouchers and the working days");
            var offEmployee = await repository.SaveEmployeeAsync(new PontajEmployee(0, "ExtBonOff" + suffix, "Ion", "Paznic", 8m, new DateOnly(2020, 1, 1), null, "", true, 0));
            try { Check((await PontajMealVouchersCompany.LoadAsync(repository, year, month, "F"))!.Month.Rows.All(row => row.Employee.Id != offEmployee.Id), "A position without the switch is not in the situation of the firm"); }
            finally { await ExecuteAsync(probe, "DELETE FROM pontaj_angajati WHERE id=@id", ("@id", offEmployee.Id)); }
            Check(firm.FileStem == $"Firma Test SRL-Situatie bonuri de masa-05-{year}" && PontajMealVouchersCompany.BuildPdf(firm).Length > 1000 && PontajMealVouchersCompany.BuildExcel(firm).Length > 500, "The file name is Company-Situatie bonuri de masa-MM-YYYY and the PDF and the Excel of the firm are produced");
            Check(PontajMealVouchers.BuildPdf(report).Length > 1000 && PontajMealVouchers.BuildExcel(report).Length > 500, "The PDF and the Excel of the situation are produced");
        }
        finally
        {
            await ExecuteAsync(probe, "DELETE FROM pontaj_zile WHERE employee_id=@id", ("@id", employee.Id));
            await ExecuteAsync(probe, "DELETE FROM pontaj_angajati WHERE id=@id", ("@id", employee.Id));
        }
    }
}
