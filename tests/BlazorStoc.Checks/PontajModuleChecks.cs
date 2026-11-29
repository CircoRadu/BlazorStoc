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
        Wiring(check);
        return Task.CompletedTask;
    }

    private static void Holidays(Action<bool, string> check)
    {
        check(PontajRules.OrthodoxEaster(2025) == new DateOnly(2025, 4, 20) && PontajRules.OrthodoxEaster(2026) == new DateOnly(2026, 4, 12) && PontajRules.OrthodoxEaster(2027) == new DateOnly(2027, 5, 2),
            "Pontaj: the Orthodox Easter is computed (20.04.2025, 12.04.2026, 02.05.2027)");
        var holidays = PontajRules.LegalHolidays(2026).ToDictionary(item => item.Date, item => item.Name);
        check(holidays.Count == 14 && holidays.ContainsKey(new DateOnly(2026, 4, 10)) && holidays.ContainsKey(new DateOnly(2026, 4, 13)) && holidays.ContainsKey(new DateOnly(2026, 5, 31)),
            "Pontaj: the legal holidays of 2026 include Good Friday, Easter Monday and Pentecost");
        check(holidays[new DateOnly(2026, 6, 1)].Contains("Ziua Copilului") && holidays[new DateOnly(2026, 6, 1)].Contains("Rusalii"),
            "Pontaj: two holidays on the same day (1 June 2026) are one calendar day with both names");
        check(PontajRules.LegalHolidays(2027).Count == 15, "Pontaj: a year without a coinciding date has 15 legal holidays");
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
        var sheet = PontajSheets.Build(2026, 3, [employee], days, types, calendar, [])[0];
        check(sheet.Days.Count == 31 && sheet.WorkedHours == 14m && sheet.Days[0].IsOff && sheet.Days[8].IsOff && !sheet.Days[1].IsOff && sheet.Days[1].TypeCode == "L" && sheet.Days[3].TypeCode == "CO" && sheet.Totals.Count == 2,
            "Pontaj: the sheet of a month has every day, marks weekends and calendar days, and totals per type");
        var pdf = new PontajSheetPdfWriter().Write([sheet], new DateTime(2026, 3, 31));
        check(pdf.Length > 1000 && pdf[0] == (byte)'%' && pdf[1] == (byte)'P', "Pontaj: the PDF of the sheets is produced");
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
