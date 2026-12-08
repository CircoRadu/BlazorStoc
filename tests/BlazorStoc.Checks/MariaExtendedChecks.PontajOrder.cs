using Microsoft.Extensions.Configuration;
using MySqlConnector;
using BlazorStoc.Modules.Pontaj;
using BlazorStoc.Services;

namespace BlazorStoc.Checks;

public static partial class MariaExtendedChecks
{
    // The order of the register of the employees (PROP-0066): a new employee goes at the end, an employee is moved to another place, the list (and so the monthly timesheet) follows the order,
    // a place out of range is clamped, the move is journaled with its own action.
    private static async Task PontajOrderAsync(IConfiguration configuration, IAccessControl admin, IAuditTrail audit, MySqlConnection probe)
    {
        var suffix = Suffix();
        var repository = new MariaPontajRepository(configuration, admin, audit);
        var since = DateTime.UtcNow;
        await Task.Delay(30);
        async Task<int> Events(string action) => (await audit.GetEventsAsync()).Count(item => item.TimestampUtc > since && item.EntityType == AuditEntities.Timesheet && item.Action == action);
        PontajEmployee New(string last) => new(0, last + suffix, "Ord", "Electrician", 8m, new DateOnly(2020, 1, 1), null, "", true, 0);
        var a = await repository.SaveEmployeeAsync(New("ExtOrdZ"));
        var b = await repository.SaveEmployeeAsync(New("ExtOrdA"));
        var c = await repository.SaveEmployeeAsync(New("ExtOrdM"));
        var ids = new[] { a.Id, b.Id, c.Id };
        async Task<List<int>> Ours() => [.. (await repository.GetEmployeesAsync()).Where(item => ids.Contains(item.Id)).Select(item => item.Id)];
        try
        {
            Check((await Ours()).SequenceEqual([a.Id, b.Id, c.Id]), "New employees go at the end of the register, in the order they were added (not by name)");
            var all = await repository.GetEmployeesAsync();
            Check(all.Select(item => item.Number).SequenceEqual(Enumerable.Range(1, all.Count)), "The number of each employee is its place in the register (1..N), the one shown in the register (the timesheet numbers its own list)");
            var placeOfC = all.ToList().FindIndex(item => item.Id == c.Id);
            await repository.MoveEmployeeAsync(c.Id, placeOfC - 2);
            Check((await Ours()).SequenceEqual([c.Id, a.Id, b.Id]), "An employee moved two places up is shown there");
            await repository.MoveEmployeeAsync(c.Id, 100000);
            Check((await Ours()).SequenceEqual([a.Id, b.Id, c.Id]) && (await repository.GetEmployeesAsync()).Last().Id == c.Id, "A place past the end is clamped to the last place");
            var count = (await repository.GetEmployeesAsync()).Count;
            await using (var read = new MySqlCommand("SELECT COUNT(DISTINCT sort_order), MIN(sort_order), MAX(sort_order) FROM pontaj_angajati", probe))
            await using (var reader = await read.ExecuteReaderAsync())
            {
                await reader.ReadAsync();
                Check(reader.GetInt32(0) == count && reader.GetInt32(1) == 1 && reader.GetInt32(2) == count, "The places are 1..N without gaps or repeats after the moves");
            }
            await Rejects<PontajOperationException>(() => repository.MoveEmployeeAsync(-5, 0), "Moving an employee that is not in the register is refused");
            var before = await Events(AuditActions.PontajEmployeeMoved);
            await repository.MoveEmployeeAsync(a.Id, (await repository.GetEmployeesAsync()).ToList().FindIndex(item => item.Id == a.Id));
            Check(await Events(AuditActions.PontajEmployeeMoved) == before, "Moving an employee to the place it already has is not journaled");
            Check(before == 2, "Each real move is journaled with its own action, with the old and the new place");
        }
        finally
        {
            foreach (var employee in new[] { a, b, c }) await repository.DeleteEmployeeAsync((await repository.GetEmployeesAsync()).First(item => item.Id == employee.Id));
        }
    }
}
