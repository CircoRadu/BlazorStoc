using System.Globalization;
using MySqlConnector;
using static BlazorStoc.Services.MariaDb;

namespace BlazorStoc.Services;

// MariaDB mode: `currencies` and `supplier_invoices.currency_id` (migration 122). Reading needs any permission (the currency is chosen on the invoice pages), changing
// needs an administrator; every change is checked against the version read (a concurrent change is refused) and has its own journal action. A currency that
// an invoice uses is counted under the row lock, so it cannot be deleted a moment after an invoice took it (the foreign key refuses it as well).
public sealed class MariaCurrencyRepository(
    IConfiguration configuration,
    IAccessControl? accessControl = null,
    IAuditTrail? auditTrail = null) : ICurrencyRepository
{
    public async Task<IReadOnlyList<Currency>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        if (accessControl is not null) await accessControl.EnsureAnyPermissionAsync(cancellationToken).ConfigureAwait(false);
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        return await ReadAllAsync(connection, null, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<List<Currency>> ReadAllAsync(MySqlConnection connection, MySqlTransaction? transaction, CancellationToken token)
    {
        var result = new List<Currency>();
        await using var command = Command(connection, transaction, """
            SELECT c.id,c.name,c.code,c.active,c.is_default,c.sort_order,
                   (SELECT COUNT(*) FROM supplier_invoices i WHERE i.currency_id=c.id),c.version
            FROM currencies c ORDER BY c.sort_order,c.id
            """);
        await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        while (await reader.ReadAsync(token).ConfigureAwait(false))
            result.Add(new Currency(checked((int)reader.GetInt64(0)), reader.GetString(1), reader.GetString(2), Convert.ToBoolean(reader.GetValue(3)),
                Convert.ToBoolean(reader.GetValue(4)), Convert.ToInt32(reader.GetValue(5)), Convert.ToInt32(reader.GetValue(6)), reader.GetInt64(7)));
        return result;
    }

    public async Task<Currency> CreateAsync(string name, string code, CancellationToken cancellationToken = default)
    {
        await EnsureAdministratorAsync(cancellationToken).ConfigureAwait(false);
        var text = CurrencyRules.Clean(name);
        var iso = CurrencyRules.CleanCode(code);
        var id = await WriteAsync(async (connection, transaction) =>
        {
            var all = await ReadAllAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
            if (CurrencyRules.Problem(text, iso, all) is { } problem) throw new CurrencyOperationException(problem);
            var now = MariaTimeText.Format(DateTime.UtcNow);
            // The first currency of an empty list is the default one.
            await using var insert = Command(connection, transaction, """
                INSERT INTO currencies(name,name_key,code,active,is_default,sort_order,version,created_utc,updated_utc) VALUES(@name,@key,@code,1,@default,@order,0,@now,@now)
                """, ("@name", text), ("@key", CurrencyRules.Key(text)), ("@code", iso), ("@default", all.Count == 0 ? 1 : 0),
                ("@order", all.Count == 0 ? 1 : all.Max(item => item.SortOrder) + 1), ("@now", now));
            await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return checked((int)insert.LastInsertedId);
        }, cancellationToken).ConfigureAwait(false);
        await AuditRecorder.RecordActionAsync(auditTrail, accessControl, AuditEntities.Currency, AuditActions.AddCurrency, id.ToString(), $"{text} ({iso})",
            AuditDetails.Identification(("Denumire", text), ("Cod ISO", iso)), string.Empty, cancellationToken).ConfigureAwait(false);
        return await GetAsync(id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Currency> UpdateAsync(Currency original, string name, string code, string reason, CancellationToken cancellationToken = default)
    {
        await EnsureAdministratorAsync(cancellationToken).ConfigureAwait(false);
        var text = CurrencyRules.Clean(name);
        var iso = CurrencyRules.CleanCode(code);
        var motif = ChangeReasonRules.Normalize(reason);
        var current = await WriteAsync(async (connection, transaction) =>
        {
            var all = await ReadAllAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
            var currency = CheckCurrent(all, original);
            if (text == currency.Name && iso == currency.Code) throw new CurrencyOperationException(CurrencyRules.NoChangeMessage);
            if (CurrencyRules.Problem(text, iso, all, currency.Id) is { } problem) throw new CurrencyOperationException(problem);
            // The count was read in this transaction: a currency used by an invoice needs the reason.
            if (currency.InUse && ChangeReasonRules.ValidationError(motif) is { } reasonError) throw new CurrencyOperationException(reasonError);
            await UpdateRowAsync(connection, transaction, currency, "name=@name,name_key=@key,code=@code", cancellationToken, ("@name", text), ("@key", CurrencyRules.Key(text)), ("@code", iso)).ConfigureAwait(false);
            return currency;
        }, cancellationToken).ConfigureAwait(false);
        var changes = new List<AuditChange>();
        if (text != current.Name) changes.Add(new AuditChange("Denumire", current.Name, text));
        if (iso != current.Code) changes.Add(new AuditChange("Cod ISO", current.Code, iso));
        await AuditRecorder.RecordEditAsync(auditTrail, accessControl, AuditEntities.Currency, current.Id.ToString(), $"{text} ({iso})", changes,
            current.InUse ? motif : string.Empty, cancellationToken, AuditActions.EditCurrency).ConfigureAwait(false);
        return await GetAsync(current.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Currency> SetActiveAsync(Currency original, bool active, CancellationToken cancellationToken = default)
    {
        await EnsureAdministratorAsync(cancellationToken).ConfigureAwait(false);
        var current = await WriteAsync(async (connection, transaction) =>
        {
            var currency = CheckCurrent(await ReadAllAsync(connection, transaction, cancellationToken).ConfigureAwait(false), original);
            if (currency.Active == active) return currency;
            if (!active && currency.IsDefault) throw new CurrencyOperationException(CurrencyRules.DefaultCannotDeactivateMessage);
            await UpdateRowAsync(connection, transaction, currency, "active=@active", cancellationToken, ("@active", active ? 1 : 0)).ConfigureAwait(false);
            return currency;
        }, cancellationToken).ConfigureAwait(false);
        if (current.Active != active)
            await AuditRecorder.RecordEditAsync(auditTrail, accessControl, AuditEntities.Currency, current.Id.ToString(), CurrencyRules.Target(current),
                [new AuditChange("Stare", current.Active ? "Activă" : "Inactivă", active ? "Activă" : "Inactivă")], string.Empty, cancellationToken,
                active ? AuditActions.ActivateCurrency : AuditActions.DeactivateCurrency).ConfigureAwait(false);
        return await GetAsync(current.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Currency> SetDefaultAsync(Currency original, CancellationToken cancellationToken = default)
    {
        await EnsureAdministratorAsync(cancellationToken).ConfigureAwait(false);
        var (current, previous) = await WriteAsync(async (connection, transaction) =>
        {
            var all = await ReadAllAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
            var currency = CheckCurrent(all, original);
            if (currency.IsDefault) return (currency, (Currency?)null);
            if (!currency.Active) throw new CurrencyOperationException(CurrencyRules.DefaultMustBeActiveMessage);
            var old = all.FirstOrDefault(item => item.IsDefault);
            if (old is not null)
                await using (var clear = Command(connection, transaction, "UPDATE currencies SET is_default=0,version=version+1,updated_utc=@now WHERE id=@id",
                    ("@id", old.Id), ("@now", MariaTimeText.Format(DateTime.UtcNow))))
                    await clear.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            await UpdateRowAsync(connection, transaction, currency, "is_default=1", cancellationToken).ConfigureAwait(false);
            return (currency, old);
        }, cancellationToken).ConfigureAwait(false);
        if (!current.IsDefault)
            await AuditRecorder.RecordEditAsync(auditTrail, accessControl, AuditEntities.Currency, current.Id.ToString(), CurrencyRules.Target(current),
                [new AuditChange("Moneda implicită", previous?.Name ?? "—", current.Name)], string.Empty, cancellationToken, AuditActions.SetDefaultCurrency).ConfigureAwait(false);
        return await GetAsync(current.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Currency> MoveAsync(Currency original, int direction, CancellationToken cancellationToken = default)
    {
        await EnsureAdministratorAsync(cancellationToken).ConfigureAwait(false);
        var moved = await WriteAsync(async (connection, transaction) =>
        {
            var all = await ReadAllAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
            var currency = CheckCurrent(all, original);
            var index = all.FindIndex(item => item.Id == currency.Id);
            var neighbourIndex = index + Math.Sign(direction);
            if (neighbourIndex < 0 || neighbourIndex >= all.Count) return (Currency: currency, Changed: false, From: 0, To: 0);
            // The two currencies swap places: orders are renumbered 1..n so equal or missing numbers never matter.
            var order = all.Select(item => item.Id).ToList();
            (order[index], order[neighbourIndex]) = (order[neighbourIndex], order[index]);
            for (var position = 0; position < order.Count; position++)
                await using (var update = Command(connection, transaction, "UPDATE currencies SET sort_order=@order,version=version+1,updated_utc=@now WHERE id=@id",
                    ("@order", position + 1), ("@id", order[position]), ("@now", MariaTimeText.Format(DateTime.UtcNow))))
                    await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return (Currency: currency, Changed: true, From: index + 1, To: neighbourIndex + 1);
        }, cancellationToken).ConfigureAwait(false);
        if (moved.Changed)
            await AuditRecorder.RecordEditAsync(auditTrail, accessControl, AuditEntities.Currency, moved.Currency.Id.ToString(), CurrencyRules.Target(moved.Currency),
                [new AuditChange("Poziție", moved.From.ToString(CultureInfo.InvariantCulture), moved.To.ToString(CultureInfo.InvariantCulture))], string.Empty, cancellationToken,
                AuditActions.MoveCurrency).ConfigureAwait(false);
        return await GetAsync(moved.Currency.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(Currency original, CancellationToken cancellationToken = default)
    {
        await EnsureAdministratorAsync(cancellationToken).ConfigureAwait(false);
        var current = await WriteAsync(async (connection, transaction) =>
        {
            var currency = CheckCurrent(await ReadAllAsync(connection, transaction, cancellationToken).ConfigureAwait(false), original);
            if (currency.InUse) throw new CurrencyOperationException(CurrencyRules.DeleteBlockedMessage(currency.InvoiceCount));
            if (currency.IsDefault) throw new CurrencyOperationException(CurrencyRules.DefaultCannotDeleteMessage);
            await using var delete = Command(connection, transaction, "DELETE FROM currencies WHERE id=@id AND version=@version", ("@id", currency.Id), ("@version", currency.Version));
            if (await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1) throw new CurrencyOperationException(CurrencyRules.StaleMessage);
            return currency;
        }, cancellationToken).ConfigureAwait(false);
        await AuditRecorder.RecordActionAsync(auditTrail, accessControl, AuditEntities.Currency, AuditActions.DeleteCurrency, current.Id.ToString(), CurrencyRules.Target(current),
            AuditDetails.Identification(("Denumire", current.Name), ("Cod ISO", current.Code)), string.Empty, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Currency> GetAsync(int id, CancellationToken token)
    {
        await using var connection = await MariaDb.OpenAsync(configuration, token).ConfigureAwait(false);
        return (await ReadAllAsync(connection, null, token).ConfigureAwait(false)).FirstOrDefault(item => item.Id == id)
               ?? throw new CurrencyOperationException(CurrencyRules.StaleMessage);
    }

    // The version read by the page must still be the stored one.
    private static Currency CheckCurrent(IEnumerable<Currency> all, Currency original)
    {
        var current = all.FirstOrDefault(item => item.Id == original.Id);
        if (current is null || current.Version != original.Version) throw new CurrencyOperationException(CurrencyRules.StaleMessage);
        return current;
    }

    private static async Task UpdateRowAsync(MySqlConnection connection, MySqlTransaction transaction, Currency currency, string assignments, CancellationToken token,
        params (string Name, object? Value)[] parameters)
    {
        var all = parameters.Concat([("@id", (object)currency.Id), ("@version", (object)currency.Version), ("@now", (object)MariaTimeText.Format(DateTime.UtcNow))]).ToArray();
        await using var update = Command(connection, transaction,
            $"UPDATE currencies SET {assignments},version=version+1,updated_utc=@now WHERE id=@id AND version=@version", all);
        if (await update.ExecuteNonQueryAsync(token).ConfigureAwait(false) != 1) throw new CurrencyOperationException(CurrencyRules.StaleMessage);
    }

    private Task<T> WriteAsync<T>(Func<MySqlConnection, MySqlTransaction, Task<T>> action, CancellationToken token) =>
        MariaDb.WriteAsync(configuration, action, message => new CurrencyOperationException(message),
            exception => exception.Number switch
            {
                1062 => new CurrencyOperationException(CurrencyRules.DuplicateMessage),
                1451 => new CurrencyOperationException("Moneda este folosită de facturi și nu poate fi ștearsă. O poți dezactiva, ca să nu se mai ofere la facturi noi."),
                _ => null
            }, token,
            "Modificările sunt permise numai în baza BlazorStoc. Verifică numele bazei configurate.");

    private Task EnsureAdministratorAsync(CancellationToken token) => accessControl?.EnsureAdministratorAsync(token) ?? Task.CompletedTask;
}
