using Microsoft.Extensions.Configuration;
using MySqlConnector;
using BlazorStoc.Modules.Pontaj;
using BlazorStoc.Services;

namespace BlazorStoc.Checks;

public static partial class MariaExtendedChecks
{
    // Leave of rest and the balances to recover created from the leave of absence: flags of the day types, the entitlement per year, the manual values (current year only), the days worked on a
    // weekend that earn a day of leave (and the switch that pays them instead), a day of absence that opens a balance to recover and cannot change once recovered, journal.
    private static async Task PontajLeaveAsync(IConfiguration configuration, IAccessControl admin, IAuditTrail audit, MySqlConnection probe)
    {
        var suffix = Suffix();
        var repository = new MariaPontajRepository(configuration, admin, audit);
        var since = DateTime.UtcNow;
        await Task.Delay(30);
        async Task<int> Events(string action) => (await audit.GetEventsAsync()).Count(item => item.TimestampUtc > since && item.EntityType == AuditEntities.Timesheet && item.Action == action);
        var types = await repository.GetDayTypesAsync();
        var rest = types.First(type => type.Code == "CO");
        var absence = types.First(type => type.Code == "I");
        var worked = types.First(type => type.Code == "L");
        Check(rest.ConsumesLeave && !rest.CreatesRecovery && absence.CreatesRecovery && !absence.ConsumesLeave && !worked.ConsumesLeave && !worked.CreatesRecovery,
            "The usual day types carry their flags: the rest leave consumes leave, the leave of absence creates a day to recover");
        var employee = await repository.SaveEmployeeAsync(new PontajEmployee(0, "ExtConcediu" + suffix, "Ion", "Electrician", 6m, new DateOnly(2020, 1, 1), null, "", true, 0));
        var year = DateTime.Today.Year;
        const int farYear = 2032;
        var tuesday = new DateOnly(farYear, 3, 2);
        try
        {
            Check(await repository.GetLeaveEntitlementAsync(employee.Id, year) is null, "A new employee has no entitlement until it is set");
            await repository.SaveLeaveEntitlementAsync(employee.Id, year, 21m);
            Check(await repository.GetLeaveEntitlementAsync(employee.Id, year) == 21m, "The annual entitlement is saved for the year");
            await Rejects<PontajOperationException>(() => repository.SaveLeaveEntitlementAsync(employee.Id, year, 61m), "An entitlement above the limit is refused");
            await Rejects<PontajOperationException>(() => repository.SaveLeaveEntitlementAsync(employee.Id, year, -1m), "A negative entitlement is refused");

            // The leave of absence: one balance to recover per day, no duplicates, another type removes the open balance.
            await repository.TimeDaysAsync([employee.Id], tuesday, tuesday.AddDays(1), absence.Id, 0m, "", true);
            var balances = (await repository.GetBalancesAsync(PontajBalanceKinds.ToRecover)).Where(item => item.EmployeeId == employee.Id).ToList();
            Check(balances.Count == 2 && balances.All(item => item.Hours == 6m && item.IsOpen && item.SourceDate == item.Date && item.Description.Contains("pontată")),
                "Two days timed as leave of absence open two balances to recover of one norm each (6 hours), linked to their day");
            await repository.TimeDaysAsync([employee.Id], tuesday, tuesday.AddDays(1), absence.Id, 0m, "", true);
            Check((await repository.GetBalancesAsync(PontajBalanceKinds.ToRecover)).Count(item => item.EmployeeId == employee.Id) == 2, "Timing the same days again does not duplicate the balances");
            await repository.TimeDaysAsync([employee.Id], tuesday, tuesday, rest.Id, 0m, "", true);
            balances = [.. (await repository.GetBalancesAsync(PontajBalanceKinds.ToRecover)).Where(item => item.EmployeeId == employee.Id)];
            Check(balances.Count == 1 && balances[0].Date == tuesday.AddDays(1), "Timing a day with another type removes its open balance to recover");
            var left = balances[0];
            await repository.SettleBalanceAsync(left, [(new DateOnly(farYear, 3, 20), 6m)], "");
            await Rejects<PontajOperationException>(() => repository.TimeDaysAsync([employee.Id], left.Date, left.Date, rest.Id, 0m, "", true), "A day whose balance was recovered cannot change type");
            await Rejects<PontajOperationException>(() => repository.ClearDaysAsync([employee.Id], left.Date, left.Date), "A day whose balance was recovered cannot be erased");
            await repository.ReopenBalanceAsync((await repository.GetBalancesAsync(PontajBalanceKinds.ToRecover)).First(item => item.Id == left.Id));
            await repository.ClearDaysAsync([employee.Id], left.Date, left.Date);
            Check((await repository.GetBalancesAsync(PontajBalanceKinds.ToRecover)).All(item => item.EmployeeId != employee.Id), "Erasing a day removes the open balance it opened");

            // Leave days taken, from the timesheet (a far year, so no entitlement row is created for it).
            var summary = (await repository.GetLeaveAsync(farYear, employee.Id)).Single();
            Check(summary.PontajUsed == 1m && !summary.HasRow && summary.Intervals.Count == 1 && summary.Intervals[0].From == tuesday, "A rest-leave day of the timesheet counts as a day of leave taken, in a period");

            // Manual values and days worked on a weekend, in the current year.
            await Rejects<PontajOperationException>(() => repository.SaveLeaveManualAsync(employee.Id, year - 1, 3m, null), "Manual values are only for the current year");
            await Rejects<PontajOperationException>(() => repository.SaveLeaveManualAsync(employee.Id, year, 61m, null), "Manual days above the limit are refused");
            await repository.SaveLeaveManualAsync(employee.Id, year, 3m, 2m);
            var saturday = new DateOnly(year, 1, 1);
            while (saturday.DayOfWeek != DayOfWeek.Saturday) saturday = saturday.AddDays(1);
            await repository.TimeDaysAsync([employee.Id], saturday, saturday, worked.Id, 4m, "", false);
            summary = (await repository.GetLeaveAsync(year, employee.Id)).Single();
            Check(summary.ManualUsed == 3m && summary.Carried == 2m && summary.CarriedManual && summary.Earned == 1m && summary.Total == 24m && summary.Remaining == 21m && summary.EarnedDays.Count == 1,
                "Remaining = 21 + 2 carried + 1 worked on a Saturday − 3 taken by hand (a whole day, whatever the hours)");
            await repository.SetLeaveExcludedAsync(employee.Id, saturday, true);
            summary = (await repository.GetLeaveAsync(year, employee.Id)).Single();
            Check(summary.Earned == 0m && summary.Remaining == 20m && summary.EarnedDays[0].Excluded, "A day paid instead of compensated earns no leave");
            await repository.SetLeaveExcludedAsync(employee.Id, saturday, false);
            Check((await repository.GetLeaveAsync(year, employee.Id)).Single().Earned == 1m, "Switching the day back to compensated earns its day again");
            await repository.SaveLeaveManualAsync(employee.Id, year, 0m, null);
            summary = (await repository.GetLeaveAsync(year, employee.Id)).Single();
            Check(summary.ManualUsed == 0m && !summary.CarriedManual, "The manual values can be reset to zero and to calculated");

            Check(await Events(AuditActions.PontajRecoveryFromTimesheet) >= 1 && await Events(AuditActions.PontajRecoveryFromTimesheetRemoved) >= 2 && await Events(AuditActions.PontajLeaveEntitlementSet) >= 1
                && await Events(AuditActions.PontajLeaveManualSet) >= 2 && await Events(AuditActions.PontajLeaveExcluded) == 1 && await Events(AuditActions.PontajLeaveIncluded) == 1,
                "Balances created from the timesheet, the entitlement, the manual values and the paid days are journaled with their own actions");
        }
        finally
        {
            foreach (var table in new[] { "pontaj_zile" })
            {
                await using var cleanup = new MySqlCommand($"DELETE FROM {table} WHERE employee_id=@e", probe);
                cleanup.Parameters.AddWithValue("@e", employee.Id);
                await cleanup.ExecuteNonQueryAsync();
            }
            await using (var balances = new MySqlCommand("DELETE FROM pontaj_solduri WHERE employee_id=@e", probe))
            {
                balances.Parameters.AddWithValue("@e", employee.Id);
                await balances.ExecuteNonQueryAsync();
            }
            await repository.DeleteEmployeeAsync((await repository.GetEmployeesAsync()).First(item => item.Id == employee.Id));
        }
    }
}
