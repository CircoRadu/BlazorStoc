using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BlazorStoc.Modules;
using BlazorStoc.Services;

namespace BlazorStoc.Startup;

// The integrity of the application's own files (stage 2 of the protection of the installation). The package of a release carries a manifest with the SHA-256 of every file of the
// application, signed with the key of the build machine; the updater keeps it beside the installed version (releases/<version>/release.json, release.sig, release.pub) and publishes
// the signers it trusts in trust/signers.json, a folder only an administrator can change. At start, and again every half hour, the application checks that
//   - the signature of the manifest is right and the signer is one the server trusts (a manifest re-signed with another key is refused),
//   - every file of the manifest is there with the size and the hash it says, and the folder holds no file the manifest does not list.
// This check inside the application is the WATCH, not the guard: it reports (log + journal "Integritate aplicatie: nepotrivire detectata") and never stops or blocks the process. The guard is the
// supervisor, which calls the updater's `verify-install` before every start (BlazorStoc.Updater/ReleaseIntegrity.cs) and, after the warning period, repairs from the signed package, goes back to
// the previous verified version, or starts the safe mode (Startup/SafeMode.cs). A file that cannot be read at the moment (locked by an antivirus or a backup) is read again after 2, 5 and 10
// seconds; "access denied" is a state of its own (AccessDenied: an ACL problem, not a change). A version installed before this check (no release.sig) or a run from a development folder is not
// checked. There is no switch to turn the check off: a file anyone can edit would void it; the way out is to install a signed package again.
// Not checked, because the application may create them while it runs and none is ever loaded as code: the folders logs/, data/ and keys/ at the top of the application folder.

public enum AppIntegrityState { NotInstalled, Unsigned, Untrusted, Tampered, AccessDenied, Ok }

public sealed record AppIntegrityReport(AppIntegrityState State, string Version, string SignerFingerprint, IReadOnlyList<string> Problems, DateTime CheckedUtc)
{
    public bool Blocked => State is AppIntegrityState.Tampered or AppIntegrityState.Untrusted;
}

public static class AppIntegrity
{
    public static readonly TimeSpan[] ReadRetries = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)];

    private static readonly string[] RuntimeFolders = ["logs", "data", "keys"];

    private sealed record ManifestFile(string Path, string Sha256, long Size);
    private sealed record Manifest(string Version, List<ManifestFile> Files);
    private sealed record Anchor(List<string>? Signers);

    public static async Task<AppIntegrityReport> VerifyAsync(string appFolder, string? trustAnchorFile = null, CancellationToken cancellationToken = default, TimeSpan[]? retries = null)
    {
        var app = Path.GetFullPath(appFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var release = Path.GetDirectoryName(app);
        AppIntegrityReport Report(AppIntegrityState state, string version, string signer, params string[] problems) => new(state, version, signer, problems, DateTime.UtcNow);
        if (release is null || !File.Exists(Path.Combine(release, "release.json"))) return Report(AppIntegrityState.NotInstalled, "", "");
        var manifestPath = Path.Combine(release, "release.json");
        var signaturePath = Path.Combine(release, "release.sig");
        var signerPath = Path.Combine(release, "release.pub");
        if (!File.Exists(signaturePath) || !File.Exists(signerPath)) return Report(AppIntegrityState.Unsigned, "", "", "Versiunea a fost instalată fără semnătură a manifestului; fișierele ei nu pot fi verificate.");
        try
        {
            var manifestBytes = await File.ReadAllBytesAsync(manifestPath, cancellationToken).ConfigureAwait(false);
            var signer = Convert.FromBase64String((await File.ReadAllTextAsync(signerPath, cancellationToken).ConfigureAwait(false)).Trim());
            var signature = Convert.FromBase64String((await File.ReadAllTextAsync(signaturePath, cancellationToken).ConfigureAwait(false)).Trim());
            var fingerprint = Convert.ToHexString(SHA256.HashData(signer)).ToLowerInvariant();
            using (var key = ECDsa.Create())
            {
                key.ImportSubjectPublicKeyInfo(signer, out _);
                if (!key.VerifyData(manifestBytes, signature, HashAlgorithmName.SHA256)) return Report(AppIntegrityState.Tampered, "", fingerprint, "Semnătura manifestului nu corespunde conținutului lui.");
            }
            var manifest = JsonSerializer.Deserialize<Manifest>(manifestBytes, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (manifest is null || manifest.Files.Count == 0) return Report(AppIntegrityState.Tampered, "", fingerprint, "Manifestul nu poate fi citit.");

            var problems = new List<string>();
            var anchor = trustAnchorFile ?? Path.Combine(Path.GetDirectoryName(release)!, "..", "trust", "signers.json");
            anchor = Path.GetFullPath(anchor);
            var trusted = false;
            if (!File.Exists(anchor)) problems.Add("Lista semnatarilor de încredere (trust/signers.json) lipsește.");
            else
            {
                var list = JsonSerializer.Deserialize<Anchor>(await File.ReadAllTextAsync(anchor, cancellationToken).ConfigureAwait(false), new JsonSerializerOptions(JsonSerializerDefaults.Web));
                trusted = list?.Signers?.Any(item => string.Equals(item, fingerprint, StringComparison.OrdinalIgnoreCase)) == true;
                if (!trusted) problems.Add("Manifestul este semnat cu o cheie care nu este în lista de încredere a serverului.");
            }
            var untrustedProblems = problems.Count;
            var denied = new List<string>();
            await CheckFilesAsync(app, manifest, problems, denied, retries ?? ReadRetries, cancellationToken).ConfigureAwait(false);
            if (denied.Count > 0) return new(AppIntegrityState.AccessDenied, manifest.Version, fingerprint, denied, DateTime.UtcNow);
            if (problems.Count > untrustedProblems) return new(AppIntegrityState.Tampered, manifest.Version, fingerprint, problems, DateTime.UtcNow);
            if (!trusted) return new(AppIntegrityState.Untrusted, manifest.Version, fingerprint, problems, DateTime.UtcNow);
            return new(AppIntegrityState.Ok, manifest.Version, fingerprint, [], DateTime.UtcNow);
        }
        catch (UnauthorizedAccessException) { return Report(AppIntegrityState.AccessDenied, "", "", "Accesul la fișierele versiunii este refuzat contului aplicației (verifică ACL-urile)."); }
        catch (Exception exception) when (exception is FormatException or CryptographicException or JsonException or ArgumentException)
        {
            return Report(AppIntegrityState.Tampered, "", "", $"Manifestul, semnătura sau cheia publică nu pot fi citite ({exception.GetType().Name}).");
        }
    }

    private static async Task CheckFilesAsync(string app, Manifest manifest, List<string> problems, List<string> denied, TimeSpan[] retries, CancellationToken cancellationToken)
    {
        var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in manifest.Files)
        {
            listed.Add(file.Path);
            var path = Path.GetFullPath(Path.Combine(app, file.Path.Replace('/', Path.DirectorySeparatorChar)));
            if (!path.StartsWith(app + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) { problems.Add($"Calea \"{file.Path}\" iese din folderul aplicației."); continue; }
            if (!File.Exists(path)) { problems.Add($"Lipsește fișierul \"{file.Path}\"."); continue; }
            if (new FileInfo(path).Length != file.Size) { problems.Add($"Fișierul \"{file.Path}\" are altă mărime decât în manifest."); continue; }
            string? hash = null;
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, useAsync: true);
                    hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
                    break;
                }
                catch (UnauthorizedAccessException) { denied.Add($"Accesul la fișierul \"{file.Path}\" este refuzat contului aplicației."); break; }
                catch (IOException) when (attempt < retries.Length) { await Task.Delay(retries[attempt], cancellationToken).ConfigureAwait(false); }
                catch (IOException) { denied.Add($"Fișierul \"{file.Path}\" nu poate fi citit (blocat de alt proces?) nici după {retries.Length} reîncercări."); break; }
            }
            if (hash is not null && !string.Equals(hash, file.Sha256, StringComparison.OrdinalIgnoreCase)) problems.Add($"Fișierul \"{file.Path}\" a fost modificat (SHA-256 diferit).");
        }
        foreach (var path in Directory.EnumerateFiles(app, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(app, path).Replace('\\', '/');
            if (RuntimeFolders.Any(folder => relative.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase))) continue;
            if (!listed.Contains(relative)) problems.Add($"Fișierul \"{relative}\" nu este în manifest.");
        }
    }
}

/// <summary>The last result of the check, read by the request pipeline. Starts with the result of the check made while the application starts.</summary>
public sealed class AppIntegrityStatus(AppIntegrityReport initial)
{
    private volatile AppIntegrityReport current = initial;
    public AppIntegrityReport Current { get => current; set => current = value; }
}

/// <summary>Checks the files again every half hour and writes to the journal when the state changes (a violation, a check that cannot be made, and the return to normal).</summary>
public sealed class AppIntegrityService(AppIntegrityStatus status, IAuditTrail audit, IConfiguration configuration, ILogger<AppIntegrityService> logger) : BackgroundService
{
    public static readonly TimeSpan CheckEvery = TimeSpan.FromMinutes(30);

    public static AuditWrite Entry(AppIntegrityReport report, AppIntegrityState previous)
    {
        var action = report.State switch
        {
            AppIntegrityState.Tampered or AppIntegrityState.Untrusted => AuditActions.IntegrityViolation,
            AppIntegrityState.Ok => AuditActions.IntegrityRestored,
            _ => AuditActions.IntegrityUnverified
        };
        var parts = new List<(string, string)> { ("Versiune", report.Version.Length == 0 ? "-" : report.Version), ("Stare", report.State.ToString()), ("Înainte", previous.ToString()) };
        if (report.SignerFingerprint.Length > 0) parts.Add(("Semnatar", report.SignerFingerprint[..16]));
        foreach (var (problem, index) in report.Problems.Take(5).Select((problem, index) => (problem, index))) parts.Add(($"Problemă {index + 1}", problem));
        if (report.Problems.Count > 5) parts.Add(("Alte probleme", (report.Problems.Count - 5).ToString(CultureInfo.InvariantCulture)));
        if (report.Blocked) parts.Add(("Efect", "doar alertă: procesul în viață nu este oprit; supervizorul repară sau revine la versiunea anterioară la următoarea pornire (după perioada de probă)"));
        return new AuditWrite(ModuleJournal.SystemUser, ModuleJournal.SystemRole, AuditEntities.Application, action, "Aplicația BlazorStoc", AuditDetails.Identification([.. parts]), string.Empty, string.Empty);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _ = Task.Run(() => IngestSupervisorEventsAsync(stoppingToken), stoppingToken);
        var report = status.Current;
        if (report.State == AppIntegrityState.NotInstalled) logger.LogInformation("The files of the application are not checked: it does not run from an installed release.");
        else Announce(report, AppIntegrityState.Ok, first: true, stoppingToken);
        var minutes = int.TryParse(configuration["Integrity:CheckMinutes"], out var configured) && configured is >= 1 and <= 1440 ? configured : (int)CheckEvery.TotalMinutes;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(minutes));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                if (report.State == AppIntegrityState.NotInstalled) continue;
                var next = await AppIntegrity.VerifyAsync(AppContext.BaseDirectory, cancellationToken: stoppingToken).ConfigureAwait(false);
                status.Current = next;
                if (next.State != report.State) Announce(next, report.State, first: false, stoppingToken);
                report = next;
            }
        }
        catch (OperationCanceledException) { }
    }

    private static readonly HashSet<string> KnownOperations = new(StringComparer.Ordinal)
    {
        AuditActions.IntegrityViolation, AuditActions.IntegrityUnverified, AuditActions.IntegrityWarningOnly, AuditActions.IntegrityRepaired, AuditActions.IntegrityRolledBack, AuditActions.IntegritySafeMode
    };

    /// <summary>What the supervisor and the updater did before this start (checked the files, repaired them, went back a version, started the safe mode) is left in a file of the state folder; every line becomes an entry of the journal under its exact operation, then the file is removed. Only the operations known here are accepted.</summary>
    private async Task IngestSupervisorEventsAsync(CancellationToken stoppingToken)
    {
        try
        {
            if (configuration["App:RunMarkerPath"] is not { Length: > 0 } marker) return;
            var file = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(marker))!, "integrity-events.jsonl");
            if (!File.Exists(file)) return;
            var taken = file + ".taken";
            File.Move(file, taken, overwrite: true);
            foreach (var line in await File.ReadAllLinesAsync(taken, stoppingToken).ConfigureAwait(false))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    using var document = System.Text.Json.JsonDocument.Parse(line);
                    var operation = document.RootElement.GetProperty("operation").GetString() ?? "";
                    if (!KnownOperations.Contains(operation)) continue;
                    var at = document.RootElement.TryGetProperty("atUtc", out var atText) && DateTime.TryParse(atText.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed) ? parsed.ToLocalTime() : DateTime.Now;
                    var details = AuditDetails.Identification(("Versiune", document.RootElement.GetProperty("version").GetString() ?? "-"), ("Moment", at.ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.InvariantCulture)),
                        ("Detalii", document.RootElement.GetProperty("details").GetString() ?? "-"), ("Sursă", "supervizor/updater"));
                    await JournalWithRetry.WriteAsync(audit, new AuditWrite(ModuleJournal.SystemUser, ModuleJournal.SystemRole, AuditEntities.Application, operation, "Aplicația BlazorStoc", details, string.Empty, string.Empty), logger, cancellationToken: stoppingToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException) { logger.LogWarning("A line of the integrity events was not understood ({ErrorType}).", exception.GetType().Name); }
            }
            File.Delete(taken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { logger.LogWarning("The integrity events of the supervisor could not be read ({ErrorType}).", exception.GetType().Name); }
    }

    // At start only a problem is written (Ok is the normal case); later every change of state is.
    private void Announce(AppIntegrityReport report, AppIntegrityState previous, bool first, CancellationToken stoppingToken)
    {
        if (report.State == AppIntegrityState.Ok && first) { logger.LogInformation("The files of the application match the signed manifest of version {Version}.", report.Version); return; }
        if (report.Blocked) logger.LogCritical("INTEGRITY: mismatch ({State}), reported; the supervisor repairs it at the next start: {Problems}", report.State, string.Join(" | ", report.Problems.Take(10)));
        else logger.LogWarning("Integrity check: {State} {Problems}", report.State, string.Join(" | ", report.Problems));
        _ = Task.Run(() => JournalWithRetry.WriteAsync(audit, Entry(report, previous), logger, cancellationToken: stoppingToken), stoppingToken);
    }
}

public static class AppIntegrityRegistration
{
    public static IServiceCollection AddAppIntegrity(this IServiceCollection services)
    {
        // The first check runs now, before the first request: a tampered application never serves one.
        var initial = AppIntegrity.VerifyAsync(AppContext.BaseDirectory).GetAwaiter().GetResult();
        services.AddSingleton(new AppIntegrityStatus(initial));
        services.AddHostedService<AppIntegrityService>();
        return services;
    }
}
