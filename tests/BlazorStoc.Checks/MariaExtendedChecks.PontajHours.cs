using Microsoft.Extensions.Configuration;
using MySqlConnector;
using BlazorStoc.Modules.Pontaj;
using BlazorStoc.Services;

namespace BlazorStoc.Checks;

public static partial class MariaExtendedChecks
{
    // Hours of a worked day by hand: 0 and more than 12 are refused; hours over / under the norm of a working day go to the balance (extra / to recover) and are kept in line when the
    // hours change; a day off earns no balance; a recovered balance blocks the change; erasing the day removes the balance; journal.
    private static async Task PontajHoursAsync(IConfiguration configuration, IAccessControl admin, IAuditTrail audit, MySqlConnection probe)
    {
        var suffix = Suffix();
        var repository = new MariaPontajRepository(configuration, admin, audit);
        var since = DateTime.UtcNow;
        await Task.Delay(30);
        async Task<int> Events(string action) => (await audit.GetEventsAsync()).Count(item => item.TimestampUtc > since && item.EntityType == AuditEntities.Timesheet && item.Action == action);
        var worked = (await repository.GetDayTypesAsync()).First(type => type.Code == "L");
        var employee = await repository.SaveEmployeeAsync(new PontajEmployee(0, "ExtOre" + suffix, "Ion", "Electrician", 8m, new DateOnly(2020, 1, 1), null, "", true, 0));
        var tuesday = new DateOnly(2033, 3, 1);
        while (tuesday.DayOfWeek != DayOfWeek.Tuesday) tuesday = tuesday.AddDays(1);
        var saturday = tuesday.AddDays(4);
        async Task<List<PontajBalance>> Mine() => [.. (await repository.GetBalancesAsync()).Where(item => item.EmployeeId == employee.Id)];
        try
        {
            await repository.TimeDaysAsync([employee.Id], tuesday, tuesday, worked.Id, 0m, "", true);
            Check((await Mine()).Count == 0, "A day timed with the norm opens no balance");
            await Rejects<PontajOperationException>(() => repository.SetDayHoursAsync(employee.Id, tuesday, 0m), "Zero hours are refused");
            await Rejects<PontajOperationException>(() => repository.SetDayHoursAsync(employee.Id, tuesday, 17m), "More than 16 hours a day are refused");
            await Rejects<PontajOperationException>(() => repository.SetDayHoursAsync(employee.Id, tuesday, 7.5m), "Hours that are not whole numbers are refused");
            await Rejects<PontajOperationException>(() => repository.SetDayHoursAsync(employee.Id, tuesday.AddDays(1), 8m), "A day that is not timed cannot get hours");

            await repository.SetDayHoursAsync(employee.Id, tuesday, 10m);
            var balances = await Mine();
            Check(balances.Count == 1 && balances[0].Kind == PontajBalanceKinds.ExtraWorked && balances[0].Hours == 2m && balances[0].IsOpen && balances[0].SourceDate == tuesday,
                "10 hours on a norm of 8 put 2 hours in the extra-worked balance, linked to the day");
            await repository.SetDayHoursAsync(employee.Id, tuesday, 5m);
            balances = await Mine();
            Check(balances.Count == 1 && balances[0].Kind == PontajBalanceKinds.ToRecover && balances[0].Hours == 3m, "Changing to 5 hours replaces it with 3 hours to recover");
            await repository.SetDayHoursAsync(employee.Id, tuesday, 12m);
            Check((await Mine()) is [{ Kind: PontajBalanceKinds.ExtraWorked, Hours: 4m }], "12 hours (the maximum) give 4 hours extra");
            await repository.SetDayHoursAsync(employee.Id, tuesday, 8m);
            Check((await Mine()).Count == 0, "Going back to the norm removes the balance");

            await repository.SetDayHoursAsync(employee.Id, tuesday, 6m);
            var open = (await Mine()).Single();
            await repository.SettleBalanceAsync(open, [(tuesday.AddDays(10), 2m)], "");
            await Rejects<PontajOperationException>(() => repository.SetDayHoursAsync(employee.Id, tuesday, 9m), "A day whose balance was (partly) recovered cannot change hours");
            await repository.ReopenBalanceAsync((await repository.GetBalancesAsync()).First(item => item.Id == open.Id));

            await repository.TimeDaysAsync([employee.Id], tuesday, tuesday, worked.Id, 9m, "", true);
            Check((await Mine()) is [{ Kind: PontajBalanceKinds.ExtraWorked, Hours: 1m }], "Timing the day again with 9 hours (the brush with hours) keeps the balance in line");
            await repository.ClearDaysAsync([employee.Id], tuesday, tuesday);
            Check((await Mine()).Count == 0, "Erasing the day removes its balance");

            await repository.TimeDaysAsync([employee.Id], saturday, saturday, worked.Id, 4m, "", false);
            await repository.SetDayHoursAsync(employee.Id, saturday, 6m);
            Check((await Mine()).Count == 0, "A day worked on a weekend earns no balance of hours (it earns a day of leave)");

            Check(await Events(AuditActions.PontajHoursEdited) >= 6 && await Events(AuditActions.PontajHoursBalance) >= 3 && await Events(AuditActions.PontajHoursBalanceRemoved) >= 1,
                "The hours and the balances made from them are journaled with their own actions");
        }
        finally
        {
            await using (var cleanup = new MySqlCommand("DELETE FROM pontaj_zile WHERE employee_id=@e", probe))
            {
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

    // One person with two positions: each is its own row (own function, norm, days and balances); the name is kept equal on both; a position of its own can be added to any of them.
    private static async Task PontajPositionsAsync(IConfiguration configuration, IAccessControl admin, IAuditTrail audit, MySqlConnection probe)
    {
        var suffix = Suffix();
        var repository = new MariaPontajRepository(configuration, admin, audit);
        var first = await repository.SaveEmployeeAsync(new PontajEmployee(0, "ExtFunctii" + suffix, "Ana", "Electrician", 8m, new DateOnly(2020, 1, 1), null, "", true, 0));
        PontajEmployee? second = null;
        try
        {
            Check(first.PersonKey == first.Id && first.PersonId is null, "A person with one position has its own id as person key");
            second = await repository.SaveEmployeeAsync(new PontajEmployee(0, first.LastName, first.FirstName, "Magaziner", 4m, new DateOnly(2020, 1, 1), null, "", true, 0, first.PersonKey));
            var all = (await repository.GetEmployeesAsync()).Where(item => item.PersonKey == first.Id).OrderBy(item => item.Id).ToList();
            Check(all.Count == 2 && all[0].PersonId == first.Id && all[1].PersonId == first.Id && all[0].NormHours == 8m && all[1].NormHours == 4m && all[1].JobTitle == "Magaziner",
                "A second position is its own row with its own function and norm, joined to the first by the person key");
            await repository.SaveEmployeeAsync(all[1] with { LastName = first.LastName + "X", FirstName = "Ana Maria" });
            all = [.. (await repository.GetEmployeesAsync()).Where(item => item.PersonKey == first.Id).OrderBy(item => item.Id)];
            Check(all.Count == 2 && all.All(item => item.LastName == first.LastName + "X" && item.FirstName == "Ana Maria"), "Renaming one position renames the person on all its positions");
            var hired = new DateOnly(2020, 1, 1);
            await Rejects<PontajOperationException>(() => repository.SaveEmployeeAsync(new PontajEmployee(0, "ExtObl" + suffix, "", "Electrician", 8m, hired, null, "", true, 0)), "A new employee needs the first name");
            await Rejects<PontajOperationException>(() => repository.SaveEmployeeAsync(new PontajEmployee(0, "ExtObl" + suffix, "Ion", "", 8m, hired, null, "", true, 0)), "A new employee needs at least one function");
            await Rejects<PontajOperationException>(() => repository.SaveEmployeeAsync(new PontajEmployee(0, "ExtObl" + suffix, "Ion", "Electrician", 8m, null, null, "", true, 0)), "A new employee needs the hire date");
            await repository.SaveEmployeeAsync(all[0] with { Phone = "0722 111 222", Email = "ana@exemplu.ro", BirthDate = new DateOnly(1990, 5, 17) });
            all = [.. (await repository.GetEmployeesAsync()).Where(item => item.PersonKey == first.Id).OrderBy(item => item.Id)];
            Check(all.All(item => item.Phone == "0722 111 222" && item.Email == "ana@exemplu.ro" && item.BirthDate == new DateOnly(1990, 5, 17)), "The phone, the e-mail and the date of birth are kept on all the positions of the person");
            await Rejects<PontajOperationException>(() => repository.SaveEmployeeAsync(all[0] with { Email = "nu-este-email" }), "An invalid e-mail address is rejected");
            await Rejects<PontajOperationException>(() => repository.SaveEmployeeAsync(all[0] with { BirthDate = DateOnly.FromDateTime(DateTime.Today.AddDays(1)) }), "A date of birth in the future is rejected");
            var worked = (await repository.GetDayTypesAsync()).First(type => type.Code == "L");
            var day = new DateOnly(2033, 3, 2);
            while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) day = day.AddDays(1);
            await repository.TimeDaysAsync([all[0].Id, all[1].Id], day, day, worked.Id, 0m, "", true);
            var days = await repository.GetDaysAsync(day, day);
            Check(days.Count(item => item.EmployeeId == all[0].Id && item.Hours == 8m) == 1 && days.Count(item => item.EmployeeId == all[1].Id && item.Hours == 4m) == 1,
                "The same day timed on both positions takes the norm of each position");
        }
        finally
        {
            foreach (var id in new[] { first.Id, second?.Id ?? 0 }.Where(id => id != 0))
            {
                await using (var cleanup = new MySqlCommand("DELETE FROM pontaj_zile WHERE employee_id=@e", probe)) { cleanup.Parameters.AddWithValue("@e", id); await cleanup.ExecuteNonQueryAsync(); }
                await using (var balances = new MySqlCommand("DELETE FROM pontaj_solduri WHERE employee_id=@e", probe)) { balances.Parameters.AddWithValue("@e", id); await balances.ExecuteNonQueryAsync(); }
                await repository.DeleteEmployeeAsync((await repository.GetEmployeesAsync()).First(item => item.Id == id));
            }
        }
    }
}
