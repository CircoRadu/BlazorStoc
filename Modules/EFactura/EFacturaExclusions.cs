using MySqlConnector;
using static BlazorStoc.Services.MariaDb;

namespace BlazorStoc.Services;

// The issuers excluded from the list "Preluare RO-eFactura" (nomenclator "Emitenti excluși din preluare RO-eFactura"). Their invoices are still downloaded to the disk (ANAF is asked once per
// invoice and never again), so putting an issuer back costs no call to ANAF; only the display is filtered.

public sealed record ExcludedIssuer(string Cui, string Name, bool Verified, string CreatedBy, DateTime CreatedUtc);

public interface IEFacturaExclusions
{
    Task<IReadOnlyList<ExcludedIssuer>> ListAsync(CancellationToken cancellationToken = default);
    /// <summary>Excludes an issuer. Verified = the name was read from ANAF by the CUI. Throws when the CUI is not valid; excluding twice only refreshes the name.</summary>
    Task<ExcludedIssuer> ExcludeAsync(string cui, string name, bool verified, CancellationToken cancellationToken = default);
    /// <summary>Puts the issuer back (its invoices show again, nothing is asked from ANAF). False when it was not excluded.</summary>
    Task<bool> IncludeAsync(string cui, CancellationToken cancellationToken = default);
}

public sealed class MariaEFacturaExclusions(IConfiguration configuration, IAccessControl access, IAuditTrail? audit = null) : IEFacturaExclusions
{
    private const string Key = "efactura.add";

    public async Task<IReadOnlyList<ExcludedIssuer>> ListAsync(CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(Key, cancellationToken).ConfigureAwait(false);
        await using var connection = await OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var command = Command(connection, "SELECT cui, name, verified, created_by, created_utc FROM efactura_excluded_issuers ORDER BY name, cui");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var list = new List<ExcludedIssuer>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            list.Add(new ExcludedIssuer(reader.GetString(0), reader.GetString(1), reader.GetBoolean(2), reader.GetString(3), MariaTimeText.ParseOrNull(reader.GetString(4)) ?? DateTime.MinValue));
        return list;
    }

    public async Task<ExcludedIssuer> ExcludeAsync(string cui, string name, bool verified, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(Key, cancellationToken).ConfigureAwait(false);
        var digits = EFacturaRules.NormalizeCif(cui) ?? throw new ProductOperationException("CUI-ul emitentului trebuie să aibă între 2 și 10 cifre (fără RO).");
        name = (name ?? "").Trim();
        if (name.Length > 200) name = name[..200];
        var by = await access.GetUsernameAsync(cancellationToken).ConfigureAwait(false) ?? "";
        var now = DateTime.UtcNow;
        var created = await WriteAsync(configuration, async (connection, transaction) =>
        {
            await using var existing = Command(connection, transaction, "SELECT COUNT(*) FROM efactura_excluded_issuers WHERE cui=@cui", ("@cui", digits));
            var already = Convert.ToInt32(await existing.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)) > 0;
            await using var save = Command(connection, transaction, """
                INSERT INTO efactura_excluded_issuers(cui,name,verified,created_by,created_utc) VALUES(@cui,@name,@verified,@by,@now)
                ON DUPLICATE KEY UPDATE name=IF(@name='',name,@name), verified=IF(@name='',verified,@verified)
                """, ("@cui", digits), ("@name", name), ("@verified", verified ? 1 : 0), ("@by", by), ("@now", MariaTimeText.Format(now)));
            await save.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return !already;
        }, message => new ProductOperationException(message), cancellationToken).ConfigureAwait(false);
        if (created)
            await AuditRecorder.RecordActionAsync(audit, access, "IntegrareANAF", AuditActions.ExcludeEFacturaIssuer, digits, name.Length > 0 ? name : "CUI " + digits,
                AuditDetails.Identification(("CUI", digits), ("Nume", name), ("Verificare", verified ? "verificat la ANAF" : "introdus manual")), "", cancellationToken).ConfigureAwait(false);
        return new ExcludedIssuer(digits, name, verified, by, now);
    }

    public async Task<bool> IncludeAsync(string cui, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(Key, cancellationToken).ConfigureAwait(false);
        var digits = EFacturaRules.NormalizeCif(cui);
        if (digits is null) return false;
        string? name = null;
        var removed = await WriteAsync(configuration, async (connection, transaction) =>
        {
            await using var read = Command(connection, transaction, "SELECT name FROM efactura_excluded_issuers WHERE cui=@cui", ("@cui", digits));
            name = await read.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
            await using var delete = Command(connection, transaction, "DELETE FROM efactura_excluded_issuers WHERE cui=@cui", ("@cui", digits));
            return await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0;
        }, message => new ProductOperationException(message), cancellationToken).ConfigureAwait(false);
        if (removed)
            await AuditRecorder.RecordActionAsync(audit, access, "IntegrareANAF", AuditActions.IncludeEFacturaIssuer, digits, string.IsNullOrEmpty(name) ? "CUI " + digits : name,
                AuditDetails.Identification(("CUI", digits), ("Nume", name ?? "")), "", cancellationToken).ConfigureAwait(false);
        return removed;
    }
}

public sealed class UnavailableEFacturaExclusions : IEFacturaExclusions
{
    public Task<IReadOnlyList<ExcludedIssuer>> ListAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ExcludedIssuer>>([]);
    public Task<ExcludedIssuer> ExcludeAsync(string cui, string name, bool verified, CancellationToken cancellationToken = default) => throw new BlazorStoc.Modules.ModuleUnavailableException("anaf");
    public Task<bool> IncludeAsync(string cui, CancellationToken cancellationToken = default) => Task.FromResult(false);
}
