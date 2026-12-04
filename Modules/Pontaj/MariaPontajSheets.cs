using System.Globalization;
using BlazorStoc.Services;
using MySqlConnector;
using static BlazorStoc.Services.MariaDb;

namespace BlazorStoc.Modules.Pontaj;

// The generated timesheets of the module Pontaj (table pontaj_foi, migration 107): one row per employee and month with the data the sheet is drawn from.
public sealed partial class MariaPontajRepository
{
    private const string SheetColumns = "id, employee_id, sheet_year, sheet_month, employee_name, list_number, company_name, off_days, generated_by, generated_utc";

    private static PontajStoredSheet ReadSheet(MySqlDataReader reader) => new(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetInt32(3), reader.GetString(4), reader.GetInt32(5),
        reader.GetString(6), [.. reader.GetString(7).Split(',', StringSplitOptions.RemoveEmptyEntries).Select(day => int.Parse(day, CultureInfo.InvariantCulture))], reader.GetString(8),
        MariaTimeText.Parse(reader.GetString(9)));

    public async Task<IReadOnlyList<PontajStoredSheet>> GetSheetsAsync(CancellationToken cancellationToken = default)
    {
        await EnsureAsync("view", cancellationToken).ConfigureAwait(false);
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var command = Command(connection, $"SELECT {SheetColumns} FROM pontaj_foi ORDER BY sheet_year DESC, sheet_month DESC, list_number, employee_name");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var sheets = new List<PontajStoredSheet>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) sheets.Add(ReadSheet(reader));
        return sheets;
    }

    public async Task<PontajGenerateResult> GenerateSheetsAsync(int year, int month, IReadOnlyCollection<int>? employeeIds, string companyName, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("export", cancellationToken).ConfigureAwait(false);
        if (month is < 1 or > 12 || year is < 2000 or > 2099) throw new PontajOperationException("Alege o lună și un an valide.");
        var company = CompanySettingsRules.Normalize(companyName);
        if (company.Length == 0 || company.Length > CompanySettingsRules.MaximumLength) throw new PontajOperationException("Numele firmei nu este setat (Setări → Firmă).");
        var listed = (await GetEmployeesAsync(cancellationToken).ConfigureAwait(false)).Where(employee => employee.IsListedIn(year, month)).ToList();
        var wanted = listed.Select((employee, index) => (Employee: employee, Number: index + 1))
            .Where(item => employeeIds is null || employeeIds.Count == 0 || employeeIds.Contains(item.Employee.Id)).ToList();
        if (wanted.Count == 0) throw new PontajOperationException("Nu există angajați de pontat în luna aleasă.");
        var off = string.Join(',', PontajRules.OffDays(year, month, await GetCalendarAsync(year, cancellationToken).ConfigureAwait(false)));
        var by = accessControl is null ? "" : await accessControl.GetUsernameAsync(cancellationToken).ConfigureAwait(false) ?? "";
        var existing = new Dictionary<int, DateTime>();
        await WriteAsync(async (connection, transaction) =>
        {
            await using (var read = Command(connection, transaction, "SELECT employee_id, generated_utc FROM pontaj_foi WHERE sheet_year=@y AND sheet_month=@m", ("@y", year), ("@m", month)))
            await using (var reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) existing[reader.GetInt32(0)] = MariaTimeText.Parse(reader.GetString(1));
            foreach (var (employee, number) in wanted)
            {
                await using var upsert = Command(connection, transaction, """
                    INSERT INTO pontaj_foi (employee_id, sheet_year, sheet_month, employee_name, list_number, company_name, off_days, generated_by, generated_utc)
                    VALUES (@e, @y, @m, @name, @n, @c, @o, @by, @at)
                    ON DUPLICATE KEY UPDATE employee_name=VALUES(employee_name), list_number=VALUES(list_number), company_name=VALUES(company_name), off_days=VALUES(off_days),
                        generated_by=VALUES(generated_by), generated_utc=VALUES(generated_utc)
                    """, ("@e", employee.Id), ("@y", year), ("@m", month), ("@name", employee.NameWithJob), ("@n", number), ("@c", company), ("@o", off), ("@by", by),
                    ("@at", MariaTimeText.Format(DateTime.UtcNow)));
                await upsert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            return true;
        }, cancellationToken).ConfigureAwait(false);
        var replaced = wanted.Where(item => existing.ContainsKey(item.Employee.Id)).ToList();
        var created = wanted.Where(item => !existing.ContainsKey(item.Employee.Id)).ToList();
        var title = $"{PontajRules.MonthName(month)} {year}";
        if (created.Count > 0)
            await AuditAsync(AuditActions.PontajSheetGenerated, "0", "Foi de pontaj", $"{title}: {string.Join(", ", created.Select(item => item.Employee.FullName))}", cancellationToken).ConfigureAwait(false);
        if (replaced.Count > 0)
            await AuditAsync(AuditActions.PontajSheetReplaced, "0", "Foi de pontaj",
                $"{title}: {string.Join(", ", replaced.Select(item => $"{item.Employee.FullName} (generată înainte la {existing[item.Employee.Id].ToLocalTime():dd.MM.yyyy HH:mm})"))}", cancellationToken).ConfigureAwait(false);
        return new PontajGenerateResult(created.Count + replaced.Count, replaced.Count);
    }

    public async Task DeleteSheetAsync(PontajStoredSheet sheet, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("delete", cancellationToken).ConfigureAwait(false);
        var removed = await WriteAsync(async (connection, transaction) =>
        {
            await using var delete = Command(connection, transaction, "DELETE FROM pontaj_foi WHERE id=@id", ("@id", sheet.Id));
            return await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
        if (removed == 0) throw new PontajOperationException("Foaia a fost ștearsă deja. Actualizează pagina.");
        await AuditAsync(AuditActions.PontajSheetDeleted, sheet.Id.ToString(CultureInfo.InvariantCulture), sheet.EmployeeName, $"{sheet.MonthTitle}: {sheet.EmployeeName}", cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> DeleteSheetsOfMonthAsync(int year, int month, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("delete", cancellationToken).ConfigureAwait(false);
        var names = new List<string>();
        await WriteAsync(async (connection, transaction) =>
        {
            await using (var read = Command(connection, transaction, "SELECT employee_name FROM pontaj_foi WHERE sheet_year=@y AND sheet_month=@m ORDER BY list_number", ("@y", year), ("@m", month)))
            await using (var reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) names.Add(reader.GetString(0));
            await using var delete = Command(connection, transaction, "DELETE FROM pontaj_foi WHERE sheet_year=@y AND sheet_month=@m", ("@y", year), ("@m", month));
            await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
        if (names.Count > 0)
            await AuditAsync(AuditActions.PontajSheetMonthDeleted, "0", "Foi de pontaj", $"{PontajRules.MonthName(month)} {year}: {names.Count} foi ({string.Join(", ", names)})", cancellationToken).ConfigureAwait(false);
        return names.Count;
    }
}
