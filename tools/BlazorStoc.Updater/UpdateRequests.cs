using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BlazorStoc.Updater;

/// <summary>The two things the page Setari -> Actualizare of the application may ask of the updater (docs/PROPUNERE_ACTUALIZARE.md, section 4).</summary>
public static class RequestKinds
{
    /// <summary>Look at an uploaded package and write a report (state/check-&lt;id&gt;.json): nothing is changed.</summary>
    public const string Check = "check";
    /// <summary>Install an uploaded package that was checked and confirmed by an administrator.</summary>
    public const string Apply = "apply";
    /// <summary>Apply a trust statement (.bst, signed by a key the server already trusts) that adds the fingerprint of a development machine to the trusted keys (docs/PROPUNERE_CHEI_AMPRENTARE.md).</summary>
    public const string Trust = "trust";
    /// <summary>Take the fingerprint named in the request (Package) out of the trusted keys. Less trust, never more, so the application may ask for it; the last key is never removed this way.</summary>
    public const string Untrust = "untrust";
}

/// <summary>
/// updates/staged/request-&lt;id&gt;.json, written by the application (the account it runs as can write only updates/staged) and read by the updater task, which runs with the rights
/// of an administrator. Because the writer has fewer rights than the reader, nothing in it is trusted: the package is a file NAME inside updates/staged (never a path), the updater
/// verifies the signature and every hash itself, the hash given here only proves that the package is the very file the administrator was shown, and a downgrade or a reinstall
/// cannot be asked for in this way.
/// </summary>
public sealed record UpdateRequestFile(string Id, string Kind, string Package, string? Sha256, string Actor, string Reason, DateTime RequestedUtc);

/// <summary>
/// state/check-&lt;id&gt;.json: what the updater found in an uploaded package, for the application to show before the administrator confirms. Blocking: null when the package can be
/// installed, else a code (invalid, untrusted, refused) and Detail says why.
/// </summary>
public sealed record PackageCheckReport(string Id, string Package, string Sha256, long SizeBytes, bool Ok, IReadOnlyList<string> Problems, string? Version, string? Running,
    int? SchemaVersion, int? RunningSchemaVersion, int? NewMigrations, DateTime? BuiltUtc, string? MinFromVersion, string? Signer, bool? Trusted, bool CanInstall, string? Blocking,
    string? Detail, int FileCount, long TotalBytes, string? Notes, DateTime CheckedUtc);

public static class BlockingCodes
{
    public const string Invalid = "invalid";
    public const string Untrusted = "untrusted";
    public const string Refused = "refused";
}

/// <summary>Runs the requests that are waiting in updates/staged, oldest first. One run of the updater task handles all of them.</summary>
public sealed partial class RequestProcessor(InstallLayout layout, UpdateEngine engine, IUpdateLog log, Func<DateTime>? utcNow = null)
{
    public const string RequestPrefix = "request-";
    private const int MaxRequestBytes = 8 * 1024;
    private static readonly TimeSpan Leftover = TimeSpan.FromDays(2);

    private DateTime Now => (utcNow ?? (() => DateTime.UtcNow))();

    public static string RequestFileName(string id) => RequestPrefix + id + ".json";
    public static string CheckFileName(string id) => "check-" + id + ".json";
    public static string StatementFileName(string id) => "trust-" + id + ".bst";
    public static string TrustResultFileName(string id) => "trust-" + id + ".json";

    /// <summary>Why a request is not acted on, or null when it is well formed. Everything that becomes a path or a command line is checked here.</summary>
    public static string? Validate(UpdateRequestFile request)
    {
        if (!IdShape().IsMatch(request.Id ?? "")) return "the id is not 32 hexadecimal characters";
        if (request.Kind is not (RequestKinds.Check or RequestKinds.Apply or RequestKinds.Trust or RequestKinds.Untrust)) return $"the kind \"{request.Kind}\" is not known";
        if (request.Kind == RequestKinds.Untrust)
        {
            if (!HashShape().IsMatch(request.Package ?? "")) return "an untrust request names the fingerprint (64 hexadecimal characters) in the package field";
            return string.IsNullOrWhiteSpace(request.Actor) || request.Actor.Length > 100 || request.Actor.Any(char.IsControl) ? "the actor is empty, too long or has control characters" : null;
        }
        if (request.Kind == RequestKinds.Trust)
        {
            if (request.Package != StatementFileName(request.Id)) return "a trust request names the file trust-<id>.bst in updates/staged";
            return string.IsNullOrWhiteSpace(request.Actor) || request.Actor.Length > 100 || request.Actor.Any(char.IsControl) ? "the actor is empty, too long or has control characters" : null;
        }
        if (!PackageName().IsMatch(request.Package ?? "")) return "the package must be the name of a .bsu file in updates/staged";
        if (request.Kind == RequestKinds.Apply && !HashShape().IsMatch(request.Sha256 ?? "")) return "an apply request must carry the SHA-256 of the package the administrator was shown";
        if (string.IsNullOrWhiteSpace(request.Actor) || request.Actor.Length > 100 || request.Actor.Any(char.IsControl)) return "the actor is empty, too long or has control characters";
        if (request.Kind == RequestKinds.Apply && (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 500 || request.Reason.Any(char.IsControl))) return "the reason is empty, too long or has control characters";
        return null;
    }

    /// <summary>Handles every waiting request and returns how many were taken (valid or not: an invalid one is removed too).</summary>
    public async Task<int> ProcessAsync(CancellationToken cancellationToken = default)
    {
        layout.EnsureFolders();
        var taken = 0;
        foreach (var file in Directory.EnumerateFiles(layout.StagedFolder, RequestPrefix + "*.json").Order(StringComparer.Ordinal).ToList())
        {
            taken++;
            try { await HandleAsync(file, cancellationToken).ConfigureAwait(false); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
            {
                log.Error($"The request {Path.GetFileName(file)} could not be handled: {exception.Message}");
            }
            finally { TryDelete(file); }
        }
        Cleanup();
        return taken;
    }

    private async Task HandleAsync(string file, CancellationToken cancellationToken)
    {
        var info = new FileInfo(file);
        if (info.Length > MaxRequestBytes || info.Attributes.HasFlag(FileAttributes.ReparsePoint)) { log.Warn($"{info.Name}: not a request (too big or a link); removed."); return; }
        UpdateRequestFile? request;
        try { request = JsonSerializer.Deserialize<UpdateRequestFile>(await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false), InstallLayout.Json); }
        catch (JsonException) { request = null; }
        if (request is null) { log.Warn($"{info.Name}: not readable; removed."); return; }
        if (Validate(request) is { } problem) { log.Warn($"{info.Name}: refused, {problem}; removed."); return; }
        if (request.Kind == RequestKinds.Untrust) { await UntrustAsync(request, cancellationToken).ConfigureAwait(false); return; }
        var path = Path.Combine(layout.StagedFolder, request.Package);
        if (!File.Exists(path) || new FileInfo(path).Attributes.HasFlag(FileAttributes.ReparsePoint)) { log.Warn($"{info.Name}: the package {request.Package} is not in updates/staged; removed."); return; }

        if (request.Kind == RequestKinds.Trust) await TrustAsync(request, path, cancellationToken).ConfigureAwait(false);
        else if (request.Kind == RequestKinds.Check) await CheckAsync(request, path, cancellationToken).ConfigureAwait(false);
        else await ApplyAsync(request, path, cancellationToken).ConfigureAwait(false);
    }

    // ---- trust ---------------------------------------------------------------------------------------------------------------------------------------

    private async Task TrustAsync(UpdateRequestFile request, string path, CancellationToken cancellationToken)
    {
        var keys = new TrustedKeys(layout.TrustedKeysFile, layout.TrustAnchorFile);
        var serverId = ServerIdentity.Ensure(layout);
        var used = new UsedStatements(Path.Combine(layout.UpdaterFolder, "used-statements.json"));
        var text = new FileInfo(path).Length > TrustStatements.MaximumBytes ? new string(' ', TrustStatements.MaximumBytes + 1) : await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        var check = TrustStatements.Verify(text, keys.Fingerprints(), serverId, Now);
        bool ok;
        string message;
        if (!check.Ok || check.Statement is not { } statement) { ok = false; message = check.Problem ?? "Declarația nu este validă."; }
        else if (used.WasUsed(statement.Nonce)) { ok = false; message = "Această declarație a fost deja folosită."; }
        else
        {
            keys.Add(statement.SubjectFingerprint, $"{request.Actor} (declarație semnată de {statement.SignerFingerprint[..16]})", statement.SubjectName, Now, statement.SubjectName);
            used.MarkUsed(statement.Nonce, statement.ExpiresUtc, Now);
            ok = true;
            message = $"Cheia calculatorului „{statement.SubjectName}” a fost adăugată la cele de încredere.";
        }
        log.Info($"Trust statement {request.Id} for {request.Actor}: {(ok ? "applied" : "refused")} - {message}");
        var result = new TrustResultDocument(request.Id, ok, message, check.Statement?.SubjectFingerprint, check.Statement?.SubjectName, check.Statement?.SignerFingerprint, request.Actor, Now);
        Directory.CreateDirectory(layout.StateFolder);
        var target = Path.Combine(layout.StateFolder, TrustResultFileName(request.Id));
        await File.WriteAllTextAsync(target + ".tmp", JsonSerializer.Serialize(result, InstallLayout.Json), cancellationToken).ConfigureAwait(false);
        File.Move(target + ".tmp", target, overwrite: true);
        TryDelete(path);
    }

    private async Task UntrustAsync(UpdateRequestFile request, CancellationToken cancellationToken)
    {
        var keys = new TrustedKeys(layout.TrustedKeysFile, layout.TrustAnchorFile);
        var fingerprint = TrustedKeys.Normalise(request.Package);
        var all = keys.Load();
        var key = all.FirstOrDefault(item => item.Fingerprint == fingerprint);
        bool ok;
        string message;
        if (key is null) { ok = false; message = "Cheia nu mai este în lista de încredere."; }
        else if (all.Count <= 1) { ok = false; message = "Aceasta este singura cheie de încredere; dacă ar fi revocată, serverul n-ar mai accepta niciun pachet. Revocă-o din consola Updater-ului (trust remove) după ce adaugi alta."; }
        else { keys.Remove(fingerprint); ok = true; message = $"Cheia calculatorului „{key.Name ?? "fără nume"}” a fost revocată."; }
        log.Info($"Untrust request {request.Id} for {request.Actor}: {(ok ? "applied" : "refused")} - {message}");
        var result = new TrustResultDocument(request.Id, ok, message, fingerprint, key?.Name, null, request.Actor, Now);
        Directory.CreateDirectory(layout.StateFolder);
        var target = Path.Combine(layout.StateFolder, TrustResultFileName(request.Id));
        await File.WriteAllTextAsync(target + ".tmp", JsonSerializer.Serialize(result, InstallLayout.Json), cancellationToken).ConfigureAwait(false);
        File.Move(target + ".tmp", target, overwrite: true);
    }

    // ---- check ---------------------------------------------------------------------------------------------------------------------------------------

    private async Task CheckAsync(UpdateRequestFile request, string path, CancellationToken cancellationToken)
    {
        log.Info($"Checking {request.Package} for {request.Actor}.");
        var sha = await HashAsync(path, cancellationToken).ConfigureAwait(false);
        var size = new FileInfo(path).Length;
        var verification = await PackageVerifier.VerifyAsync(path, new TrustedKeys(layout.TrustedKeysFile).Fingerprints(), cancellationToken).ConfigureAwait(false);
        var running = engine.RunningVersion();
        PackageCheckReport report;
        if (!verification.Ok || verification.Manifest is not { } manifest)
        {
            report = new PackageCheckReport(request.Id, request.Package, sha, size, false, verification.Problems, null, running, null, null, null, null, null,
                verification.SignerFingerprint, verification.Trusted, false, BlockingCodes.Invalid, string.Join(" ", verification.Problems), 0, 0, null, Now);
        }
        else
        {
            var installed = RunningManifest(running);
            var preflight = engine.PreflightProblem(manifest, running);
            var blocking = verification.Trusted == false ? BlockingCodes.Untrusted : preflight is not null ? BlockingCodes.Refused : null;
            var detail = blocking == BlockingCodes.Untrusted ? $"The package is signed with a key this server does not know ({SigningKeyStore.Display(verification.SignerFingerprint!)})." : preflight;
            report = new PackageCheckReport(request.Id, request.Package, sha, size, true, [], manifest.Version, running, manifest.SchemaVersion, installed?.SchemaVersion,
                installed is null ? null : manifest.Migrations.Count(migration => migration.Version > installed.SchemaVersion), manifest.BuiltUtc, manifest.MinFromVersion,
                verification.SignerFingerprint, verification.Trusted, blocking is null, blocking, detail, manifest.Files.Count, manifest.Files.Sum(item => item.Size), manifest.Notes, Now);
        }
        Directory.CreateDirectory(layout.StateFolder);
        var target = Path.Combine(layout.StateFolder, CheckFileName(request.Id));
        await File.WriteAllTextAsync(target + ".tmp", JsonSerializer.Serialize(report, InstallLayout.Json), cancellationToken).ConfigureAwait(false);
        File.Move(target + ".tmp", target, overwrite: true);
        log.Info(report.CanInstall ? $"{request.Package}: version {report.Version}, can be installed." : $"{request.Package}: cannot be installed ({report.Blocking}: {report.Detail}).");
    }

    // The manifest the running version came from (releases/<version>/release.json): what schema the database is at, to count the migrations a package would add.
    private PackageManifest? RunningManifest(string? running)
    {
        try
        {
            return running is not null && File.Exists(layout.ManifestFile(running))
                ? JsonSerializer.Deserialize<PackageManifest>(File.ReadAllText(layout.ManifestFile(running)), PackageManifest.Json) : null;
        }
        catch (Exception exception) when (exception is JsonException or IOException) { return null; }
    }

    // ---- apply ---------------------------------------------------------------------------------------------------------------------------------------

    private async Task ApplyAsync(UpdateRequestFile request, string path, CancellationToken cancellationToken)
    {
        var sha = await HashAsync(path, cancellationToken).ConfigureAwait(false);
        var install = new InstallRequest(path, request.Actor.Trim(), request.Reason.Trim(), Via: UpdateVia.Application, PackageSha256: sha);
        if (!string.Equals(sha, request.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            log.Warn($"{request.Package} is not the file the administrator confirmed (SHA-256 {sha}, confirmed {request.Sha256}).");
            engine.Reject(install, "The package in updates/staged is not the file that was checked and confirmed (its SHA-256 changed). Upload it again.");
            return;
        }
        log.Info($"Installing {request.Package} for {install.Actor} (from the application): {install.Reason}");
        var result = await engine.InstallAsync(install, cancellationToken).ConfigureAwait(false);
        log.Info($"Result: {result.Outcome} - {result.Message}");
        if (result.Outcome == UpdateOutcome.Succeeded) KeepApplied(path, result.To, sha);
    }

    // The package of an update that worked is kept with its hash (also the source for a repair by hand); the last three stay.
    private void KeepApplied(string path, string version, string sha)
    {
        try
        {
            Directory.CreateDirectory(layout.AppliedFolder);
            File.Move(path, Path.Combine(layout.AppliedFolder, $"BlazorStoc-{version}-{sha[..12]}.bsu"), overwrite: true);
            foreach (var old in new DirectoryInfo(layout.AppliedFolder).GetFiles("*.bsu").OrderByDescending(item => item.LastWriteTimeUtc).Skip(3)) TryDelete(old.FullName);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { log.Warn($"The package could not be moved to updates/applied: {exception.Message}"); }
    }

    // ---- housekeeping --------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Uploads, requests and reports nobody came back for are removed after two days.</summary>
    private void Cleanup()
    {
        var limit = Now - Leftover;
        foreach (var (folder, pattern) in new[] { (layout.StagedFolder, "*.bsu"), (layout.StagedFolder, "*.partial"), (layout.StagedFolder, "request-*.json"), (layout.StagedFolder, "trust-*.bst"), (layout.StateFolder, "check-*.json"), (layout.StateFolder, "trust-*.json") })
        {
            if (!Directory.Exists(folder)) continue;
            foreach (var file in new DirectoryInfo(folder).GetFiles(pattern).Where(item => item.LastWriteTimeUtc < limit)) TryDelete(file.FullName);
        }
    }

    private static async Task<string> HashAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false)).ToLowerInvariant();
    }

    private static void TryDelete(string file)
    {
        try { if (File.Exists(file)) File.Delete(file); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
    }

    [GeneratedRegex("^[0-9a-f]{32}$")] private static partial Regex IdShape();
    [GeneratedRegex("^[0-9a-fA-F]{64}$")] private static partial Regex HashShape();
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,99}\.bsu$")] private static partial Regex PackageName();
}
