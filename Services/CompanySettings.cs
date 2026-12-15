using MySqlConnector;
using static BlazorStoc.Services.MariaDb;

namespace BlazorStoc.Services;

// Setari -> Firma (administrator only): the name of the firm printed at the top of the documents of the application (today the timesheets of the module Pontaj).
public static class CompanySettingsRules
{
    public const string DefaultName = "SC ELECTRIC STANDARD PREST SRL";
    public const int MaximumLength = 200;
    public const string EmptyMessage = "Numele firmei nu poate fi gol.";
    public static readonly string TooLongMessage = $"Numele firmei poate avea cel mult {MaximumLength} de caractere.";

    // Spaces inside are collapsed to one; the text is kept as typed otherwise (capitals, SC, SRL).
    public const string CuiMessage = "CUI-ul firmei trebuie să aibă între 2 și 10 cifre (fără RO).";
    /// <summary>The tax id as digits (a leading RO and spaces are dropped); null when it is not 2-10 digits.</summary>
    public static string? NormalizeCui(string? text)
    {
        var value = (text ?? "").Trim().Replace(" ", "");
        if (value.StartsWith("RO", StringComparison.OrdinalIgnoreCase)) value = value[2..];
        return value.Length is >= 2 and <= 10 && value.All(char.IsAsciiDigit) ? value : null;
    }

    public static string Normalize(string? name) => string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    public static string? ValidationError(string normalized) => normalized.Length == 0 ? EmptyMessage : normalized.Length > MaximumLength ? TooLongMessage : null;

    // The legal forms that precede the name of a firm: they are not the letter of the brand ("SC Firma SRL" gives F, not S).
    private static readonly HashSet<string> LegalForms = new(StringComparer.OrdinalIgnoreCase) { "SC", "SA", "SRL", "SRLD", "SNC", "SCS", "SCA", "PFA", "II", "IF", "RA", "SRLS" };

    /// <summary>The name as the brand of the menu shows it: the legal forms (SC, SRL, SA, PFA ...) are left out wherever they stand; a name made only of legal forms is shown as it is.</summary>
    public static string DisplayName(string? name)
    {
        var words = Normalize(name).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(word => !LegalForms.Contains(word.Replace(".", ""))).ToArray();
        return words.Length > 0 ? string.Join(' ', words) : Normalize(name);
    }

    /// <summary>The letter of the square of the brand: the first letter of the displayed name; "?" while the name has no letter.</summary>
    public static char Initial(string? name) => DisplayName(name).FirstOrDefault(char.IsLetterOrDigit) is var letter && letter != default ? char.ToUpperInvariant(letter) : '?';
}

public interface ICompanySettings
{
    /// <summary>The saved name of the firm, or the default one while nothing is saved.</summary>
    Task<string> GetNameAsync(CancellationToken cancellationToken = default);
    /// <summary>The name saved by the administrator, or null while none is saved (the brand of the application keeps its own name then). Readable by every signed-in user.</summary>
    Task<string?> GetSavedNameAsync(CancellationToken cancellationToken = default);
    /// <summary>Administrator only; returns the name as saved.</summary>
    Task<string> SaveNameAsync(string name, CancellationToken cancellationToken = default);
    /// <summary>The tax id of the firm as digits (no RO); empty while none is saved. Readable by every signed-in user.</summary>
    Task<string> GetCuiAsync(CancellationToken cancellationToken = default);
    /// <summary>Administrator only; empty text clears it. Returns the digits as saved.</summary>
    Task<string> SaveCuiAsync(string? cui, CancellationToken cancellationToken = default);
}

public sealed class MariaCompanySettings(IConfiguration configuration, IAccessControl? access = null, IAuditTrail? audit = null) : ICompanySettings
{
    public async Task<string?> GetSavedNameAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var command = Command(connection, null, "SELECT name FROM company_settings WHERE id=1");
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is string { Length: > 0 } name ? name : null;
    }

    public async Task<string> GetNameAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        return await ReadAsync(connection, null, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string> ReadAsync(MySqlConnection connection, MySqlTransaction? transaction, CancellationToken token)
    {
        await using var command = Command(connection, transaction, "SELECT name FROM company_settings WHERE id=1");
        return await command.ExecuteScalarAsync(token).ConfigureAwait(false) is string { Length: > 0 } name ? name : CompanySettingsRules.DefaultName;
    }

    public async Task<string> GetCuiAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var command = Command(connection, null, "SELECT cui FROM company_settings WHERE id=1");
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is string { Length: > 0 } cui ? cui : "";
    }

    public async Task<string> SaveCuiAsync(string? cui, CancellationToken cancellationToken = default)
    {
        if (access is not null) await access.EnsureAdministratorAsync(cancellationToken).ConfigureAwait(false);
        var text = (cui ?? "").Trim();
        var value = text.Length == 0 ? "" : CompanySettingsRules.NormalizeCui(text) ?? throw new ProductOperationException(CompanySettingsRules.CuiMessage);
        var by = access is null ? "" : await access.GetUsernameAsync(cancellationToken).ConfigureAwait(false) ?? "";
        var old = await MariaDb.WriteAsync(configuration, async (connection, transaction) =>
        {
            await using var read = Command(connection, transaction, "SELECT cui FROM company_settings WHERE id=1");
            var before = await read.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is string { Length: > 0 } stored ? stored : "";
            await using var save = Command(connection, transaction, """
                INSERT INTO company_settings(id,name,cui,updated_by,updated_utc) VALUES(1,'',@cui,@by,@now)
                ON DUPLICATE KEY UPDATE cui=@cui,updated_by=@by,updated_utc=@now
                """, ("@cui", value), ("@by", by), ("@now", MariaTimeText.Format(DateTime.UtcNow)));
            await save.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return before;
        }, message => new ProductOperationException(message), cancellationToken,
            "Modificările sunt permise numai în baza BlazorStoc. Verifică numele bazei configurate.").ConfigureAwait(false);
        if (old != value)
            await AuditRecorder.RecordActionAsync(audit, access, AuditEntities.CompanySettings, AuditActions.EditCompanyCui, "", "Setări firmă",
                AuditDetails.Changes([new AuditChange("CUI firmă", old.Length == 0 ? "(necompletat)" : old, value.Length == 0 ? "(necompletat)" : value)]), "", cancellationToken).ConfigureAwait(false);
        return value;
    }

    public async Task<string> SaveNameAsync(string name, CancellationToken cancellationToken = default)
    {
        if (access is not null) await access.EnsureAdministratorAsync(cancellationToken).ConfigureAwait(false);
        var value = CompanySettingsRules.Normalize(name);
        if (CompanySettingsRules.ValidationError(value) is { } problem) throw new ProductOperationException(problem);
        var by = access is null ? "" : await access.GetUsernameAsync(cancellationToken).ConfigureAwait(false) ?? "";
        var old = await MariaDb.WriteAsync(configuration, async (connection, transaction) =>
        {
            var before = await ReadAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
            await using var save = Command(connection, transaction, """
                INSERT INTO company_settings(id,name,updated_by,updated_utc) VALUES(1,@name,@by,@now)
                ON DUPLICATE KEY UPDATE name=@name,updated_by=@by,updated_utc=@now
                """, ("@name", value), ("@by", by), ("@now", MariaTimeText.Format(DateTime.UtcNow)));
            await save.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return before;
        }, message => new ProductOperationException(message), cancellationToken,
            "Modificările sunt permise numai în baza BlazorStoc. Verifică numele bazei configurate.").ConfigureAwait(false);
        if (old != value)
            await AuditRecorder.RecordActionAsync(audit, access, AuditEntities.CompanySettings, AuditActions.EditCompanyName, "", "Setări firmă",
                AuditDetails.Changes([new AuditChange("Nume firmă", old, value)]), "", cancellationToken).ConfigureAwait(false);
        return value;
    }
}

