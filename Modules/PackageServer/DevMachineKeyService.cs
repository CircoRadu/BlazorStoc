using System.Text.Json;
using BlazorStoc.Services;
using BlazorStoc.Services.Update;
using BlazorStoc.Modules.PackageServer.Keys;

namespace BlazorStoc.Modules.PackageServer;

/// <summary>What the "Chei de amprentare" tab shows. <see cref="IsServer"/>: the application runs from an installation made by the updater (a server): there it never signs anything and only shows
/// which signers the server trusts. Otherwise it is a development machine and shows the signing key of the Windows user the application runs as.</summary>
public sealed record DevMachineKeyState(bool IsServer, string MachineName, string UserName, string KeyFolder, bool HasKey, string? Fingerprint, string? KeyProblem, IReadOnlyList<string> TrustedOnServer, string? ServerListProblem, IReadOnlyDictionary<string, string>? TrustedNames = null);

// Stage 1 of docs/PROPUNERE_CHEI_AMPRENTARE.md: the key of this development machine is made from the application (the same code, folder and DPAPI protection as tools\release.ps1, so one
// key serves both) and its fingerprint is shown. The private key never leaves DPAPI. Nothing here grants trust to any server: trust is only given where the server's administrator confirms it.
public sealed class DevMachineKeyService(UpdateInstallation installation, IAccessControl access, IAuditTrail audit, string? keyFolder = null)
{
    private SigningKeyStore Store => new(keyFolder ?? SigningKeyStore.DefaultFolder);

    private sealed record Anchor(List<string>? Signers, Dictionary<string, string>? Names);

    public async Task<DevMachineKeyState> GetAsync(CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(PackageServerSettingsService.ViewPermission, cancellationToken).ConfigureAwait(false);
        if (installation.IsManaged)
        {
            var (list, problem, names) = await ReadTrustedAsync(cancellationToken).ConfigureAwait(false);
            return new DevMachineKeyState(true, Environment.MachineName, Environment.UserName, "", false, null, null, list, problem, names);
        }
        var store = Store;
        string? fingerprint = null, keyProblem = null;
        if (store.Exists)
        {
            try { fingerprint = SigningKeyStore.Fingerprint(store.LoadPublic()); }
            catch (Exception exception) when (exception is IOException or FormatException or UnauthorizedAccessException) { keyProblem = "Cheia publică nu poate fi citită: " + exception.Message; }
        }
        return new DevMachineKeyState(false, Environment.MachineName, Environment.UserName, store.Folder, store.Exists, fingerprint, keyProblem, [], null);
    }

    /// <summary>Makes the key of this machine (once); an existing key is never replaced here, because every server that trusts it would refuse the next release.</summary>
    public async Task<string> FingerprintThisMachineAsync(CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(PackageServerSettingsService.EditPermission, cancellationToken).ConfigureAwait(false);
        if (installation.IsManaged) throw new PackageServerOperationException("Un server instalat nu semnează pachete: cheia se face pe calculatorul de dezvoltare.");
        var store = Store;
        if (store.Exists) throw new PackageServerOperationException("Acest calculator are deja o cheie de semnare; amprenta ei este cea afișată.");
        string fingerprint;
        try { fingerprint = store.Generate(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException) { throw new PackageServerOperationException("Cheia nu a putut fi creată: " + exception.Message); }
        await AuditRecorder.RecordActionAsync(audit, access, AuditEntities.PackageServer, AuditActions.DevMachineFingerprinted, Environment.MachineName, Environment.MachineName,
            $"Calculator {Environment.MachineName}, utilizator Windows {Environment.UserName}, amprentă {SigningKeyStore.Display(fingerprint)}", "", cancellationToken).ConfigureAwait(false);
        return fingerprint;
    }

    private async Task<(IReadOnlyList<string> List, string? Problem, IReadOnlyDictionary<string, string> Names)> ReadTrustedAsync(CancellationToken cancellationToken)
    {
        var file = Path.Combine(installation.Root!, "trust", "signers.json");
        if (!File.Exists(file)) return ([], "Lista semnatarilor de încredere (trust/signers.json) nu există încă: Updater-ul acestui server este o versiune mai veche. Se creează după ce instalezi, pe acest server, Updater-ul din pachetul 0.6.46 sau mai nou.", new Dictionary<string, string>());
        try
        {
            var anchor = JsonSerializer.Deserialize<Anchor>(await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return ([.. anchor?.Signers ?? []], null, anchor?.Names ?? new Dictionary<string, string>());
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException) { return ([], "Lista semnatarilor nu poate fi citită: " + exception.Message, new Dictionary<string, string>()); }
    }
}
