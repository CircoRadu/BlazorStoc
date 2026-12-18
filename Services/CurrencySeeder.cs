using System.Globalization;
using System.Text.RegularExpressions;
using MySqlConnector;

namespace BlazorStoc.Services;

// Migration 122 only makes the structure (the migrator account has no data rights), so the application does the data at startup, idempotently:
//  1. the first currencies of an empty nomenclator: Lei (default), EURO and USD, exactly the three the manual invoice pickup offered until now, with the names
//     the descriptions of the entries already use;
//  2. the currency of the invoices taken before the currency was kept (manual, PDF/OCR or e-Factura): only when it is certain, i.e. at least one entry of the invoice
//     has a description with a price and a currency ("<price> <currency>", as the manual pickup writes it or as the templates render it) and every entry that names
//     a currency names the same one. Any other invoice stays without a currency ("—"); nothing is guessed.
public static partial class CurrencySeeder
{
    public sealed record Result(int Seeded, int Completed, int Skipped);

    // "12,5 EURO, Factura nr. ..." (the manual pickup) or "Preț: 12,5 EUR" (a template): a price followed by one of the three currencies, by name or by ISO code.
    [GeneratedRegex(@"(?<![\w.,])\d+(?:[.,]\d+)?\s*(Lei|RON|EURO|EUR|USD)(?![\w])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ManualDescription();

    private static readonly (string Name, string Code)[] First = [("Lei", "RON"), ("EURO", "EUR"), ("USD", "USD")];

    public static async Task<Result> EnsureAsync(IConfiguration configuration, IAuditTrail? trail = null, CancellationToken cancellationToken = default)
    {
        if (!MariaDatabaseGuard.IsAllowedDatabase(configuration)) return new(0, 0, 0);
        try
        {
            await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
            var seeded = await SeedAsync(connection, cancellationToken).ConfigureAwait(false);
            var (completed, skipped) = await CompleteInvoicesAsync(connection, cancellationToken).ConfigureAwait(false);
            if (trail is not null)
            {
                if (seeded > 0)
                    await trail.RecordAsync(new("sistem", AccessRoles.Administrator, AuditEntities.Currency, AuditActions.AddCurrency, "Nomenclator monede",
                        AuditDetails.Identification(("Monede adăugate", string.Join(", ", First.Select(item => $"{item.Name} ({item.Code})")))), string.Empty, "0"), cancellationToken).ConfigureAwait(false);
                if (completed > 0)
                    await trail.RecordAsync(new("sistem", AccessRoles.Administrator, AuditEntities.SupplierInvoice, AuditActions.SetInvoiceCurrencies, "Facturi preluate manual",
                        AuditDetails.Identification(("Facturi completate", completed.ToString(CultureInfo.InvariantCulture)), ("Rămase fără monedă (nesigure)", skipped.ToString(CultureInfo.InvariantCulture))),
                        string.Empty, "0"), cancellationToken).ConfigureAwait(false);
            }
            return new(seeded, completed, skipped);
        }
        catch (MySqlException exception) when (exception.Number is 1146 or 1054)
        {
            return new(0, 0, 0);   // migration 122 is not applied yet (no migrator account configured): nothing to do
        }
    }

    private static async Task<int> SeedAsync(MySqlConnection connection, CancellationToken token)
    {
        await using (var count = new MySqlCommand("SELECT COUNT(*) FROM currencies", connection))
            if (Convert.ToInt64(await count.ExecuteScalarAsync(token).ConfigureAwait(false), CultureInfo.InvariantCulture) > 0) return 0;
        var now = MariaTimeText.Format(DateTime.UtcNow);
        var made = 0;
        for (var index = 0; index < First.Length; index++)
        {
            await using var insert = new MySqlCommand("""
                INSERT IGNORE INTO currencies(name,name_key,code,active,is_default,sort_order,version,created_utc,updated_utc) VALUES(@name,@key,@code,1,@default,@order,0,@now,@now)
                """, connection);
            insert.Parameters.AddWithValue("@name", First[index].Name);
            insert.Parameters.AddWithValue("@key", CurrencyRules.Key(First[index].Name));
            insert.Parameters.AddWithValue("@code", First[index].Code);
            insert.Parameters.AddWithValue("@default", index == 0 ? 1 : 0);
            insert.Parameters.AddWithValue("@order", index + 1);
            insert.Parameters.AddWithValue("@now", now);
            made += await insert.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        }
        return made;
    }

    private static string CodeOf(string word) => word.ToUpperInvariant() switch { "LEI" or "RON" => "RON", "EURO" or "EUR" => "EUR", _ => "USD" };

    private static async Task<(int Completed, int Skipped)> CompleteInvoicesAsync(MySqlConnection connection, CancellationToken token)
    {
        var currencies = new Dictionary<string, long>(StringComparer.Ordinal);
        await using (var read = new MySqlCommand("SELECT id,code FROM currencies WHERE code IN ('RON','EUR','USD')", connection))
        await using (var reader = await read.ExecuteReaderAsync(token).ConfigureAwait(false))
            while (await reader.ReadAsync(token).ConfigureAwait(false)) currencies[reader.GetString(1)] = reader.GetInt64(0);
        if (currencies.Count == 0) return (0, 0);
        // For every invoice taken by hand without a currency: the currency each of its entries names, or "" for an entry whose description is not of the manual pickup.
        var found = new Dictionary<long, List<string>>();
        await using (var query = new MySqlCommand("""
            SELECT i.id,m.description FROM supplier_invoices i INNER JOIN stock_movements m ON m.invoice_id=i.id AND m.kind=1
            WHERE i.currency_id IS NULL
            """, connection) { CommandTimeout = 120 })
        await using (var reader = await query.ExecuteReaderAsync(token).ConfigureAwait(false))
            while (await reader.ReadAsync(token).ConfigureAwait(false))
            {
                var id = reader.GetInt64(0);
                if (!found.TryGetValue(id, out var list)) found[id] = list = [];
                if (ManualDescription().Match(reader.GetString(1)) is { Success: true } match) list.Add(CodeOf(match.Groups[1].Value));
            }
        int completed = 0, skipped = 0;
        foreach (var (invoice, names) in found)
        {
            var distinct = names.Distinct(StringComparer.Ordinal).ToList();
            if (distinct.Count != 1 || !currencies.TryGetValue(distinct[0], out var currencyId)) { skipped++; continue; }
            await using var update = new MySqlCommand("UPDATE supplier_invoices SET currency_id=@currency WHERE id=@id AND currency_id IS NULL", connection);
            update.Parameters.AddWithValue("@currency", currencyId);
            update.Parameters.AddWithValue("@id", invoice);
            completed += await update.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        }
        return (completed, skipped);
    }
}
