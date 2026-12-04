using Microsoft.Extensions.Configuration;
using MySqlConnector;
using BlazorStoc.Modules.Pontaj;
using BlazorStoc.Services;

namespace BlazorStoc.Checks;

public static partial class MariaExtendedChecks
{
    // Generated timesheets of the module Pontaj: one per employee and month, generating again replaces it, the days off come from the calendar, deletion of a sheet and of a month, journal.
    private static async Task PontajSheetsAsync(IConfiguration configuration, IAccessControl admin, IAuditTrail audit, MySqlConnection probe)
    {
        var suffix = Suffix();
        var repository = new MariaPontajRepository(configuration, admin, audit);
        var since = DateTime.UtcNow;
        await Task.Delay(30);
        async Task<int> Events(string action) => (await audit.GetEventsAsync()).Count(item => item.TimestampUtc > since && item.EntityType == AuditEntities.Timesheet && item.Action == action);
        var first = await repository.SaveEmployeeAsync(new PontajEmployee(0, "ExtFoaieA" + suffix, "Ana", "Electrician", 8m, new DateOnly(2020, 1, 1), null, "", true, 0));
        var second = await repository.SaveEmployeeAsync(new PontajEmployee(0, "ExtFoaieB" + suffix, "Dan", "Electrician", 8m, new DateOnly(2020, 1, 1), null, "", true, 0));
        const int year = 2031, month = 5;
        try
        {
            var calendar = await repository.GetCalendarAsync(year);
            var offExpected = PontajRules.OffDays(year, month, calendar);
            var result = await repository.GenerateSheetsAsync(year, month, [first.Id], "Ext Firma SRL");
            var sheets = (await repository.GetSheetsAsync()).Where(sheet => sheet.EmployeeId == first.Id || sheet.EmployeeId == second.Id).ToList();
            Check(result == new PontajGenerateResult(1, 0) && sheets.Count == 1 && sheets[0].EmployeeName == first.NameWithJob && sheets[0].CompanyName == "Ext Firma SRL"
                && sheets[0].OffDays.SequenceEqual(offExpected) && sheets[0].Number >= 1 && sheets[0].GeneratedBy.Length > 0, "A sheet is generated for the chosen employee with the firm, the number and the days off of the month");
            var oldId = sheets[0].Id;
            var again = await repository.GenerateSheetsAsync(year, month, [first.Id], "Ext Firma Noua SRL");
            sheets = [.. (await repository.GetSheetsAsync()).Where(sheet => sheet.EmployeeId == first.Id)];
            Check(again == new PontajGenerateResult(1, 1) && sheets.Count == 1 && sheets[0].Id == oldId && sheets[0].CompanyName == "Ext Firma Noua SRL", "Generating again replaces the sheet of the employee and the month (the last one stays)");
            var all = await repository.GenerateSheetsAsync(year, month, null, "Ext Firma SRL");
            var ours = (await repository.GetSheetsAsync()).Where(sheet => sheet.Year == year && sheet.Month == month && (sheet.EmployeeId == first.Id || sheet.EmployeeId == second.Id)).ToList();
            Check(all.Generated >= 2 && all.Replaced >= 1 && ours.Count == 2 && ours.Select(sheet => sheet.EmployeeId).Distinct().Count() == 2, "Generating for everybody makes one separate sheet for each employee");
            var otherMonth = await repository.GenerateSheetsAsync(year, month + 1, [first.Id], "Ext Firma SRL");
            Check(otherMonth.Generated == 1 && (await repository.GetSheetsAsync()).Count(sheet => sheet.EmployeeId == first.Id) == 2, "Another month keeps its own sheet");
            await Rejects<PontajOperationException>(() => repository.GenerateSheetsAsync(year, 13, [first.Id], "x"), "A month out of range is refused");
            await Rejects<PontajOperationException>(() => repository.GenerateSheetsAsync(year, month, [first.Id], "   "), "A sheet cannot be generated without the name of the firm");
            await repository.DeleteSheetAsync(ours.First(sheet => sheet.EmployeeId == second.Id));
            Check((await repository.GetSheetsAsync()).All(sheet => sheet.EmployeeId != second.Id), "A sheet is deleted");
            await Rejects<PontajOperationException>(() => repository.DeleteSheetAsync(ours.First(sheet => sheet.EmployeeId == second.Id)), "Deleting a sheet twice says it is gone");
            var removed = await repository.DeleteSheetsOfMonthAsync(year, month);
            Check(removed >= 1 && (await repository.GetSheetsAsync()).All(sheet => !(sheet.Year == year && sheet.Month == month)), "A whole month of sheets is deleted at once");
            Check(await Events(AuditActions.PontajSheetGenerated) >= 3 && await Events(AuditActions.PontajSheetReplaced) >= 2 && await Events(AuditActions.PontajSheetDeleted) == 1
                && await Events(AuditActions.PontajSheetMonthDeleted) == 1, "Generation, replacement, deletion of a sheet and of a month are journaled with their own actions");
            await repository.DeleteSheetsOfMonthAsync(year, month + 1);
        }
        finally
        {
            await using (var cleanup = new MySqlCommand("DELETE FROM pontaj_foi WHERE employee_id IN (@a, @b)", probe))
            {
                cleanup.Parameters.AddWithValue("@a", first.Id); cleanup.Parameters.AddWithValue("@b", second.Id);
                await cleanup.ExecuteNonQueryAsync();
            }
            foreach (var employee in new[] { first, second }) await repository.DeleteEmployeeAsync((await repository.GetEmployeesAsync()).First(item => item.Id == employee.Id));
        }
    }
}
