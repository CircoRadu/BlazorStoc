using BlazorStoc.Modules.PackageServer.Keys;
using BlazorStoc.Services;
using BlazorStoc.Services.Update;
using MySqlConnector;

namespace BlazorStoc.Modules.PackageServer;

/// <summary>The name and note of a development machine, by fingerprint (table dev_machine_keys). A label only: it never decides what a server trusts.</summary>
public sealed record DevMachineLabel(string Fingerprint, string Name, string Note, string UpdatedBy, DateTime UpdatedUtc);

public interface IDevMachineKeyStore
{
    Task<IReadOnlyList<DevMachineLabel>> ListAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(DevMachineLabel label, string createdBy, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(string fingerprint, CancellationToken cancellationToken = default);
}

public sealed class MariaDevMachineKeyStore(IConfiguration configuration) : IDevMachineKeyStore
{
    public async Task<IReadOnlyList<DevMachineLabel>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var command = new MySqlCommand("SELECT fingerprint, name, note, updated_by, updated_utc FROM dev_machine_keys ORDER BY name, fingerprint", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var list = new List<DevMachineLabel>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            list.Add(new DevMachineLabel(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), DateTime.SpecifyKind(reader.GetDateTime(4), DateTimeKind.Utc)));
        return list;
    }

    public Task SaveAsync(DevMachineLabel label, string createdBy, CancellationToken cancellationToken = default) =>
        MariaDb.WriteAsync(configuration, async (connection, transaction) =>
        {
            await using var command = new MySqlCommand("""
                INSERT INTO dev_machine_keys (fingerprint, name, note, created_by, created_utc, updated_by, updated_utc) VALUES (@f, @n, @note, @by, @at, @by, @at)
                ON DUPLICATE KEY UPDATE name=VALUES(name), note=VALUES(note), updated_by=VALUES(updated_by), updated_utc=VALUES(updated_utc)
                """, connection, transaction);
            command.Parameters.AddWithValue("@f", label.Fingerprint);
            command.Parameters.AddWithValue("@n", label.Name);
            command.Parameters.AddWithValue("@note", label.Note);
            command.Parameters.AddWithValue("@by", label.UpdatedBy);
            command.Parameters.AddWithValue("@at", label.UpdatedUtc);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }, message => new PackageServerOperationException(message), cancellationToken);

    public Task<bool> DeleteAsync(string fingerprint, CancellationToken cancellationToken = default) =>
        MariaDb.WriteAsync(configuration, async (connection, transaction) =>
        {
            await using var command = new MySqlCommand("DELETE FROM dev_machine_keys WHERE fingerprint=@f", connection, transaction);
            command.Parameters.AddWithValue("@f", fingerprint);
            return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0;
        }, message => new PackageServerOperationException(message), cancellationToken);
}

/// <summary>
/// Stages 2 and 3 of docs/PROPUNERE_CHEI_AMPRENTARE.md. On a development machine: the request file (.bsr) of this machine, and the approval of another machine (the .bst statement, signed with the key of
/// THIS machine, which must already be trusted by the target server). On a server installed by the updater: the upload of a statement, accepted only from the server itself (127.0.0.1, no proxy
/// headers), passed to the updater, which verifies it with the keys it trusts and adds the fingerprint; the application never writes the list of trusted keys.
/// </summary>
public sealed class TrustStatementService(UpdateInstallation installation, IUpdateLauncher launcher, IDevMachineKeyStore store, IAccessControl access, IAuditTrail audit, TimeProvider clock, string? keyFolder = null)
{
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(90);
    public TimeSpan Poll { get; init; } = TimeSpan.FromMilliseconds(400);

    private SigningKeyStore Store => new(keyFolder ?? SigningKeyStore.DefaultFolder);
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<DevMachineLabel>> LabelsAsync(CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(PackageServerSettingsService.ViewPermission, cancellationToken).ConfigureAwait(false);
        return await store.ListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveLabelAsync(string fingerprint, string name, string note, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(PackageServerSettingsService.EditPermission, cancellationToken).ConfigureAwait(false);
        fingerprint = TrustStatements.Normalise(fingerprint);
        if (fingerprint.Length != 64 || !fingerprint.All(Uri.IsHexDigit)) throw new PackageServerOperationException("Amprenta are 64 de caractere hexazecimale (spațiile se ignoră).");
        if (TrustStatements.CheckName(name) is { } problem) throw new PackageServerOperationException(problem);
        note = (note ?? "").Trim();
        if (note.Length > 200 || note.Any(char.IsControl)) throw new PackageServerOperationException("Nota are cel mult 200 de caractere, fără caractere de control.");
        var user = await access.GetUsernameAsync(cancellationToken).ConfigureAwait(false) ?? "necunoscut";
        var before = (await store.ListAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(item => item.Fingerprint == fingerprint);
        await store.SaveAsync(new DevMachineLabel(fingerprint, name.Trim(), note, user, Now), user, cancellationToken).ConfigureAwait(false);
        await AuditRecorder.RecordActionAsync(audit, access, AuditEntities.PackageServer, AuditActions.DevMachineNamed, fingerprint[..16], name.Trim(),
            AuditDetails.Changes(new AuditChange("Nume", before?.Name ?? "", name.Trim()), new AuditChange("Notă", before?.Note ?? "", note), new AuditChange("Amprentă", "", SigningKeyStore.Display(fingerprint))), "", cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteLabelAsync(string fingerprint, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(PackageServerSettingsService.EditPermission, cancellationToken).ConfigureAwait(false);
        fingerprint = TrustStatements.Normalise(fingerprint);
        var before = (await store.ListAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(item => item.Fingerprint == fingerprint);
        if (before is null || !await store.DeleteAsync(fingerprint, cancellationToken).ConfigureAwait(false)) throw new PackageServerOperationException("Calculatorul nu mai este în listă.");
        await AuditRecorder.RecordActionAsync(audit, access, AuditEntities.PackageServer, AuditActions.DevMachineNameRemoved, fingerprint[..16], before.Name,
            $"Nume șters: {before.Name}, amprentă {SigningKeyStore.Display(fingerprint)}. Încrederea serverelor nu se schimbă.", "", cancellationToken).ConfigureAwait(false);
    }

    private async Task EnsureDevelopmentMachineAsync(CancellationToken cancellationToken)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        if (installation.IsManaged) throw new PackageServerOperationException("Un server instalat nu semnează: cererile și declarațiile se fac pe calculatorul de dezvoltare.");
        if (!Store.Exists) throw new PackageServerOperationException("Acest calculator nu are încă o cheie de semnare: apasă mai întâi „Amprentează acest calculator”.");
    }

    /// <summary>The request file (.bsr) of THIS machine, to be taken to a machine that is already trusted. The name is the one the person gives to this machine.</summary>
    public async Task<(string FileName, string Content)> CreateRequestAsync(string name, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(PackageServerSettingsService.EditPermission, cancellationToken).ConfigureAwait(false);
        await EnsureDevelopmentMachineAsync(cancellationToken).ConfigureAwait(false);
        if (TrustStatements.CheckName(name) is { } problem) throw new PackageServerOperationException(problem);
        var content = TrustStatements.CreateRequest(Store, name, Now);
        var fingerprint = SigningKeyStore.Fingerprint(Store.LoadPublic());
        await AuditRecorder.RecordActionAsync(audit, access, AuditEntities.PackageServer, AuditActions.DevMachineRequestMade, fingerprint[..16], name.Trim(),
            $"Cerere de încredere pentru calculatorul „{name.Trim()}”, amprentă {SigningKeyStore.Display(fingerprint)}.", "", cancellationToken).ConfigureAwait(false);
        return ($"{FileSafe(name)}.bsr", content);
    }

    /// <summary>Reads a request file given by a person (the machine to approve): its fingerprint and name, after the signature of the file is checked.</summary>
    public async Task<(string Fingerprint, string Name)> ReadRequestAsync(string content, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(PackageServerSettingsService.ViewPermission, cancellationToken).ConfigureAwait(false);
        var (request, problem) = TrustStatements.ReadRequest(content);
        return request is null ? throw new PackageServerOperationException(problem ?? "Cererea nu este validă.") : (request.Fingerprint, request.Name);
    }

    /// <summary>Approves another machine for ONE server: the statement (.bst) signed with the key of this machine. It works only on the server named by <paramref name="serverId"/>, once, until it expires.</summary>
    public async Task<(string FileName, string Content)> ApproveAsync(string fingerprint, string name, string serverId, int validHours, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(PackageServerSettingsService.EditPermission, cancellationToken).ConfigureAwait(false);
        await EnsureDevelopmentMachineAsync(cancellationToken).ConfigureAwait(false);
        if (validHours is < 1 or > 168) throw new PackageServerOperationException("Valabilitatea este între 1 oră și 7 zile.");
        string content;
        try { content = TrustStatements.Issue(Store, fingerprint, name, serverId.Trim().ToLowerInvariant(), Now, TimeSpan.FromHours(validHours)); }
        catch (ArgumentException exception) { throw new PackageServerOperationException(exception.Message); }
        fingerprint = TrustStatements.Normalise(fingerprint);
        await SaveLabelAsync(fingerprint, name, "", cancellationToken).ConfigureAwait(false);
        await AuditRecorder.RecordActionAsync(audit, access, AuditEntities.PackageServer, AuditActions.DevMachineApproved, fingerprint[..16], name.Trim(),
            $"Aprobat calculatorul „{name.Trim()}”, amprentă {SigningKeyStore.Display(fingerprint)}, pentru serverul {serverId.Trim().ToLowerInvariant()}, valabil {validHours} h, semnat cu cheia acestui calculator ({SigningKeyStore.Display(SigningKeyStore.Fingerprint(Store.LoadPublic()))}).", "", cancellationToken).ConfigureAwait(false);
        return ($"{FileSafe(name)}.bst", content);
    }

    /// <summary>On the server: takes the statement uploaded from the server itself, passes it to the updater and returns its answer. <paramref name="serverLocal"/> is decided by the caller from the connection (never from headers).</summary>
    public async Task<TrustResultView> UploadStatementAsync(Stream statement, bool serverLocal, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(PackageServerSettingsService.EditPermission, cancellationToken).ConfigureAwait(false);
        if (!installation.IsManaged) throw new PackageServerOperationException("Declarația se încarcă pe serverul instalat prin Updater, nu pe un calculator de dezvoltare.");
        if (!serverLocal) throw new PackageServerOperationException("Declarația de încredere se încarcă numai de pe serverul însuși (adresa 127.0.0.1, direct pe portul aplicației, fără proxy invers).");
        var actor = await access.GetUsernameAsync(cancellationToken).ConfigureAwait(false) ?? "necunoscut";
        var buffer = new MemoryStream();
        var chunk = new byte[2048];
        int read;
        while ((read = await statement.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > TrustStatements.MaximumBytes) throw new PackageServerOperationException("Fișierul este prea mare pentru o declarație de încredere.");
        }
        if (buffer.Length == 0) throw new PackageServerOperationException("Fișierul este gol.");

        var id = Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(installation.StagedFolder);
        await File.WriteAllBytesAsync(installation.StatementPath(id), buffer.ToArray(), cancellationToken).ConfigureAwait(false);
        var result = await RunRequestAsync(new UpdateRequestDocument(id, UpdateRequestKinds.Trust, "trust-" + id + ".bst", null, actor, "declarație de încredere", Now), "Updater-ul nu a răspuns. Verifică sarcina programată a Updater-ului sau adaugă cheia la consolă (BlazorStoc.Updater trust add).", cancellationToken).ConfigureAwait(false);
        await AuditRecorder.RecordActionAsync(audit, access, AuditEntities.PackageServer, AuditActions.TrustStatementUploaded, id[..8], result.Name ?? "declarație",
            result.Ok ? $"Cheie adăugată la cele de încredere ale serverului: „{result.Name}”, amprentă {SigningKeyStore.Display(result.Fingerprint ?? "")}, declarație semnată de {SigningKeyStore.Display(result.Signer ?? "")}."
                : $"Declarație refuzată: {result.Message}", "", cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>Revokes a trusted key of this server: the updater takes the fingerprint out of its list (the application never writes that list), and refuses the last key. Less trust, never more; still
    /// accepted only from the server itself, like the upload of a statement.</summary>
    public async Task<TrustResultView> RevokeAsync(string fingerprint, bool serverLocal, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(PackageServerSettingsService.EditPermission, cancellationToken).ConfigureAwait(false);
        if (!installation.IsManaged) throw new PackageServerOperationException("Cheile de încredere se revocă pe serverul instalat prin Updater.");
        if (!serverLocal) throw new PackageServerOperationException("O cheie se revocă numai de pe serverul însuși (adresa 127.0.0.1, direct pe portul aplicației, fără proxy invers).");
        fingerprint = TrustStatements.Normalise(fingerprint);
        if (fingerprint.Length != 64 || !fingerprint.All(Uri.IsHexDigit)) throw new PackageServerOperationException("Amprenta are 64 de caractere hexazecimale.");
        var actor = await access.GetUsernameAsync(cancellationToken).ConfigureAwait(false) ?? "necunoscut";
        var id = Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(installation.StagedFolder);
        var result = await RunRequestAsync(new UpdateRequestDocument(id, UpdateRequestKinds.Untrust, fingerprint, null, actor, "revocare cheie", Now), "Updater-ul nu a răspuns. Verifică sarcina programată a Updater-ului sau revocă cheia la consolă (BlazorStoc.Updater trust remove).", cancellationToken).ConfigureAwait(false);
        if (result.Ok)
            await AuditRecorder.RecordActionAsync(audit, access, AuditEntities.PackageServer, AuditActions.TrustKeyRevoked, fingerprint[..16], result.Name ?? "calculator",
                $"Cheie revocată: „{result.Name ?? "fără nume"}”, amprentă {SigningKeyStore.Display(fingerprint)}. Serverul nu mai acceptă pachete semnate cu ea.", "", cancellationToken).ConfigureAwait(false);
        return result;
    }

    private async Task<TrustResultView> RunRequestAsync(UpdateRequestDocument request, string noAnswer, CancellationToken cancellationToken)
    {
        var id = request.Id;
        var path = installation.RequestPath(id);
        await File.WriteAllTextAsync(path + ".tmp", System.Text.Json.JsonSerializer.Serialize(request, UpdateJson.Options), cancellationToken).ConfigureAwait(false);
        File.Move(path + ".tmp", path, overwrite: true);
        if (await launcher.StartAsync(cancellationToken).ConfigureAwait(false) is { } error)
        {
            Discard(id);
            throw new PackageServerOperationException(error);
        }
        var deadline = Now + Timeout;
        TrustResultView? result;
        while ((result = installation.TrustResult(id)) is null)
        {
            if (Now >= deadline)
            {
                Discard(id);
                throw new PackageServerOperationException(noAnswer);
            }
            await Task.Delay(Poll, clock, cancellationToken).ConfigureAwait(false);
        }
        return result;
    }

    private void Discard(string id)
    {
        foreach (var file in new[] { installation.StatementPath(id), installation.RequestPath(id) })
        {
            try { if (File.Exists(file)) File.Delete(file); } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }
    }

    private static string FileSafe(string name) => new string([.. name.Trim().Select(character => char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '-')]).Trim('-') is { Length: > 0 } text ? text : "calculator";
}
