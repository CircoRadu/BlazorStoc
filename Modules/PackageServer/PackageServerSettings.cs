using System.Text.RegularExpressions;
using BlazorStoc.Services;
using Microsoft.AspNetCore.DataProtection;
using MySqlConnector;

namespace BlazorStoc.Modules.PackageServer;

// The connection to the package server (tools/BlazorStoc.PackageServer): address, port, token and the name of this installation. Kept in package_server_settings (migration 102), the token
// protected with the data protection of the application (never stored or shown as plain text). Edited in Setari -> Dezvoltare -> Server de pachete.
public sealed record PackageServerSettings(string Address, int Port, string Token, string InstanceName, bool AutoSync)
{
    public bool IsConfigured => Address.Length > 0 && Token.Length > 0 && InstanceName.Length > 0;
    public Uri BaseUri => new($"http://{Address}:{Port}/");
    public static PackageServerSettings Empty => new("", 8099, "", PackageServerRules.SuggestedInstanceName(), false);
}

/// <summary>What the page shows: the token is never sent back, only whether one is saved.</summary>
public sealed record PackageServerSettingsView(string Address, int Port, bool HasToken, string InstanceName, bool AutoSync, string UpdatedBy, DateTime? UpdatedUtc);


public static partial class PackageServerRules
{
    public const int MinimumTokenLength = 16;

    [GeneratedRegex(@"^[A-Za-z0-9]([A-Za-z0-9.-]{0,251}[A-Za-z0-9])?$", RegexOptions.CultureInvariant)] private static partial Regex AddressPattern();
    [GeneratedRegex(@"^[A-Za-z0-9]([A-Za-z0-9-]{0,38}[A-Za-z0-9])?$", RegexOptions.CultureInvariant)] private static partial Regex InstancePattern();

    /// <summary>The name of this installation: the machine name made of letters, digits and hyphens.</summary>
    public static string SuggestedInstanceName()
    {
        var text = Regex.Replace(Environment.MachineName.Trim(), "[^A-Za-z0-9-]+", "-").Trim('-');
        return text.Length == 0 ? "INSTALARE" : text.Length > 40 ? text[..40].Trim('-') : text;
    }

    /// <summary>The validated settings; an empty <paramref name="token"/> keeps the saved one (<paramref name="current"/>).</summary>
    public static PackageServerSettings Validate(string address, int port, string token, string instance, bool autoSync, PackageServerSettings current)
    {
        address = (address ?? "").Trim();
        instance = (instance ?? "").Trim();
        token = (token ?? "").Trim();
        if (address.Length == 0 || !AddressPattern().IsMatch(address)) throw new PackageServerOperationException("Completează adresa serverului (nume sau adresă IP, fără „http://” și fără port).");
        if (port is < 1 or > 65535) throw new PackageServerOperationException("Portul trebuie să fie între 1 și 65535.");
        if (!InstancePattern().IsMatch(instance)) throw new PackageServerOperationException("Numele instalării poate avea litere, cifre și cratime (cel mult 40 de caractere).");
        if (token.Length == 0) token = current.Token;
        else if (token.Length < MinimumTokenLength) throw new PackageServerOperationException($"Tokenul trebuie să aibă cel puțin {MinimumTokenLength} caractere.");
        if (token.Length == 0) throw new PackageServerOperationException("Completează tokenul serverului (îl dă scriptul de instalare al serverului).");
        return new PackageServerSettings(address, port, token, instance, autoSync);
    }

    /// <summary>The name of a package on the server: installation, underscore, number, for example ESP-2-RADU_PROP-0034.zip.</summary>
    public static string PackageName(string instance, string number) => $"{instance}_{number}.zip";

    /// <summary>The installation and the number of a package name, or null when the name does not have that form.</summary>
    public static (string Instance, string Number)? ParseName(string name)
    {
        if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return null;
        var core = name[..^4];
        var at = core.LastIndexOf('_');
        return at <= 0 || at == core.Length - 1 ? null : (core[..at], core[(at + 1)..]);
    }
}

public interface IPackageServerSettingsStore
{
    Task<PackageServerSettings> GetAsync(CancellationToken cancellationToken = default);
    Task<PackageServerSettingsView> GetViewAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(PackageServerSettings settings, string updatedBy, DateTime updatedUtc, CancellationToken cancellationToken = default);
}

public sealed class MariaPackageServerSettingsStore(IConfiguration configuration, IDataProtectionProvider protection) : IPackageServerSettingsStore
{
    private readonly IDataProtector protector = protection.CreateProtector("BlazorStoc.PackageServer.Token");

    private async Task<(PackageServerSettings Settings, string UpdatedBy, DateTime? UpdatedUtc)> ReadAsync(CancellationToken cancellationToken)
    {
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var command = new MySqlCommand("SELECT address, port, token_protected, instance_name, enabled, updated_by, updated_utc FROM package_server_settings WHERE id=1", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return (PackageServerSettings.Empty, "", null);
        var protectedToken = reader.GetString(2);
        string token;
        try { token = protectedToken.Length == 0 ? "" : protector.Unprotect(protectedToken); }
        catch (System.Security.Cryptography.CryptographicException) { token = ""; }   // another key ring (a restored database): the token is entered again
        var instance = reader.GetString(3);
        return (new PackageServerSettings(reader.GetString(0), reader.GetInt32(1), token, instance.Length == 0 ? PackageServerRules.SuggestedInstanceName() : instance, reader.GetBoolean(4)),
            reader.GetString(5), reader.IsDBNull(6) ? null : DateTime.SpecifyKind(reader.GetDateTime(6), DateTimeKind.Utc));
    }

    public async Task<PackageServerSettings> GetAsync(CancellationToken cancellationToken = default) => (await ReadAsync(cancellationToken).ConfigureAwait(false)).Settings;

    public async Task<PackageServerSettingsView> GetViewAsync(CancellationToken cancellationToken = default)
    {
        var (settings, by, at) = await ReadAsync(cancellationToken).ConfigureAwait(false);
        return new PackageServerSettingsView(settings.Address, settings.Port, settings.Token.Length > 0, settings.InstanceName, settings.AutoSync, by, at);
    }

    public Task SaveAsync(PackageServerSettings settings, string updatedBy, DateTime updatedUtc, CancellationToken cancellationToken = default) =>
        MariaDb.WriteAsync(configuration, async (connection, transaction) =>
        {
            await using var command = new MySqlCommand("""
                INSERT INTO package_server_settings (id, address, port, token_protected, instance_name, enabled, updated_by, updated_utc) VALUES (1, @a, @p, @t, @i, @e, @by, @at)
                ON DUPLICATE KEY UPDATE address=VALUES(address), port=VALUES(port), token_protected=VALUES(token_protected), instance_name=VALUES(instance_name), enabled=VALUES(enabled),
                    updated_by=VALUES(updated_by), updated_utc=VALUES(updated_utc)
                """, connection, transaction);
            command.Parameters.AddWithValue("@a", settings.Address);
            command.Parameters.AddWithValue("@p", settings.Port);
            command.Parameters.AddWithValue("@t", protector.Protect(settings.Token));
            command.Parameters.AddWithValue("@i", settings.InstanceName);
            command.Parameters.AddWithValue("@e", settings.AutoSync);
            command.Parameters.AddWithValue("@by", updatedBy);
            command.Parameters.AddWithValue("@at", updatedUtc);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }, message => new PackageServerOperationException(message), cancellationToken);
}

/// <summary>The settings screen: the permission, the validation and the journal (the old and the new values, never the token).</summary>
public sealed class PackageServerSettingsService(IPackageServerSettingsStore store, IAccessControl access, IAuditTrail audit, TimeProvider clock)
{
    public const string ViewPermission = "setari-server-pachete.view", EditPermission = "setari-server-pachete.edit", RunPermission = "setari-server-pachete.run";

    public async Task<PackageServerSettingsView> GetAsync(CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(ViewPermission, cancellationToken).ConfigureAwait(false);
        return await store.GetViewAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveAsync(string address, int port, string token, string instance, bool autoSync, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(EditPermission, cancellationToken).ConfigureAwait(false);
        var current = await store.GetAsync(cancellationToken).ConfigureAwait(false);
        var value = PackageServerRules.Validate(address, port, token, instance, autoSync, current);
        var user = await access.GetUsernameAsync(cancellationToken).ConfigureAwait(false) ?? "necunoscut";
        await store.SaveAsync(value, user, clock.GetUtcNow().UtcDateTime, cancellationToken).ConfigureAwait(false);
        var tokenChanged = !string.Equals(value.Token, current.Token, StringComparison.Ordinal);
        await AuditRecorder.RecordActionAsync(audit, access, AuditEntities.PackageServer, AuditActions.PackageServerSettingsEdited, "1", "Server de pachete",
            AuditDetails.Changes(new AuditChange("Adresă", current.Address, value.Address), new AuditChange("Port", current.Port.ToString(), value.Port.ToString()),
                new AuditChange("Nume instalare", current.InstanceName, value.InstanceName), new AuditChange("Trimitere automată", current.AutoSync ? "Da" : "Nu", value.AutoSync ? "Da" : "Nu"),
                new AuditChange("Token", current.Token.Length > 0 ? "salvat" : "lipsă", tokenChanged ? "schimbat" : "neschimbat")), "", cancellationToken).ConfigureAwait(false);
    }
}
