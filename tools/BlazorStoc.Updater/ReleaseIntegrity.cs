using System.Security.Cryptography;
using System.Text.Json;

namespace BlazorStoc.Updater;

public enum IntegrityState { Ok, Unsigned, MissingManifest, Untrusted, Tampered, Unreadable }

public sealed record IntegrityResult(IntegrityState State, string Version, string? SignerFingerprint, IReadOnlyList<string> Problems, IReadOnlyList<string> BadFiles)
{
    /// <summary>A state that is a real mismatch (the files are not the ones that were signed); an unreadable file and a version without signature are not.</summary>
    public bool Mismatch => State is IntegrityState.Tampered or IntegrityState.Untrusted or IntegrityState.MissingManifest;
}

/// <summary>
/// The check of an installed version made OUTSIDE the application, by the updater that the supervisor calls before it starts the application (stage 2 of the protection of the
/// installation, docs/PLAN_CONTINGENTA_VERIFICARE_INTEGRITATE.md). It does not depend on anything in the application folder: the manifest is the one the updater stored beside the
/// version (release.json with release.sig and release.pub), the signers it trusts are the ones in updater\trusted-keys.json (administrators only), and every file under releases\&lt;version&gt;\app
/// is hashed. Not covered, because the application may write there while it runs and none of it is loaded as code: logs\, data\ and keys\ at the top of the application folder.
/// A read that fails is tried again after 2, 5 and 10 seconds (a virus scanner or a backup may hold the file); "access denied" is reported as such, never as a change.
/// </summary>
public static class ReleaseIntegrity
{
    /// <summary>From this date a mismatch makes the supervisor act (repair, previous version, safe mode); before it, a mismatch is only reported (two weeks of warnings, decided 04.12.2026).</summary>
    public static readonly DateTime EnforceFromUtc = new(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc);
    public static readonly TimeSpan[] ReadRetries = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)];
    private static readonly string[] RuntimeFolders = ["logs", "data", "keys"];

    public static Task<IntegrityResult> VerifyAsync(InstallLayout layout, string version, IReadOnlyCollection<string> trusted, TimeSpan[]? retries = null, CancellationToken cancellationToken = default) =>
        VerifyFolderAsync(layout.ReleaseFolder(version), version, trusted, retries, cancellationToken);

    /// <summary>The same check on a folder that has the shape of a release (release.json, release.sig, release.pub and app\): a version on its way into place is verified before it replaces anything.</summary>
    public static async Task<IntegrityResult> VerifyFolderAsync(string releaseFolder, string version, IReadOnlyCollection<string> trusted, TimeSpan[]? retries = null, CancellationToken cancellationToken = default)
    {
        retries ??= ReadRetries;
        var manifestPath = Path.Combine(releaseFolder, "release.json");
        var signaturePath = Path.Combine(releaseFolder, "release.sig");
        var signerPath = Path.Combine(releaseFolder, "release.pub");
        var app = Path.GetFullPath(Path.Combine(releaseFolder, "app")).TrimEnd(Path.DirectorySeparatorChar);
        IntegrityResult Result(IntegrityState state, string? signer, params string[] problems) => new(state, version, signer, problems, []);
        if (!Directory.Exists(app)) return Result(IntegrityState.Tampered, null, $"The folder of version {version} is not there.");
        if (!File.Exists(manifestPath)) return Result(IntegrityState.MissingManifest, null, "release.json is missing: the files of this version cannot be checked.");
        if (!File.Exists(signaturePath) || !File.Exists(signerPath)) return Result(IntegrityState.Unsigned, null, "This version was installed without a signature of its manifest (an older updater): its files cannot be checked.");
        try
        {
            var manifestBytes = await File.ReadAllBytesAsync(manifestPath, cancellationToken).ConfigureAwait(false);
            var signer = Convert.FromBase64String((await File.ReadAllTextAsync(signerPath, cancellationToken).ConfigureAwait(false)).Trim());
            var signature = Convert.FromBase64String((await File.ReadAllTextAsync(signaturePath, cancellationToken).ConfigureAwait(false)).Trim());
            var fingerprint = SigningKeyStore.Fingerprint(signer);
            using (var key = ECDsa.Create())
            {
                key.ImportSubjectPublicKeyInfo(signer, out _);
                if (!key.VerifyData(manifestBytes, signature, HashAlgorithmName.SHA256)) return Result(IntegrityState.MissingManifest, fingerprint, "The signature of release.json does not match it (the manifest was changed or damaged).");
            }
            var manifest = JsonSerializer.Deserialize<PackageManifest>(manifestBytes, PackageManifest.Json);
            if (manifest is null || manifest.Files.Count == 0) return Result(IntegrityState.MissingManifest, fingerprint, "release.json cannot be read.");
            var problems = new List<string>();
            var bad = new List<string>();
            var unreadable = new List<string>();
            var untrusted = !trusted.Contains(fingerprint, StringComparer.OrdinalIgnoreCase);
            if (untrusted) problems.Add("The manifest is signed with a key that is not in the trusted keys of this server.");
            await CheckFilesAsync(app, manifest, problems, bad, unreadable, retries, cancellationToken).ConfigureAwait(false);
            if (unreadable.Count > 0) return new(IntegrityState.Unreadable, version, fingerprint, [.. unreadable, .. problems], bad);
            if (bad.Count > 0) return new(IntegrityState.Tampered, version, fingerprint, problems, bad);
            return untrusted ? new(IntegrityState.Untrusted, version, fingerprint, problems, bad) : new(IntegrityState.Ok, version, fingerprint, [], []);
        }
        catch (UnauthorizedAccessException) { return Result(IntegrityState.Unreadable, null, "Access to the files of the version is refused to this account (check the ACLs)."); }
        catch (Exception exception) when (exception is FormatException or CryptographicException or JsonException or ArgumentException)
        {
            return Result(IntegrityState.MissingManifest, null, $"The manifest, its signature or its public key cannot be read ({exception.GetType().Name}).");
        }
    }

    private static async Task CheckFilesAsync(string app, PackageManifest manifest, List<string> problems, List<string> bad, List<string> unreadable, TimeSpan[] retries, CancellationToken cancellationToken)
    {
        var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in manifest.Files)
        {
            listed.Add(file.Path);
            if (!PackageLayout.IsSafeRelativePath(file.Path)) { problems.Add($"The path \"{file.Path}\" of the manifest is not safe."); bad.Add(file.Path); continue; }
            var path = Path.GetFullPath(Path.Combine(app, file.Path.Replace('/', Path.DirectorySeparatorChar)));
            if (!File.Exists(path)) { problems.Add($"\"{file.Path}\" is missing."); bad.Add(file.Path); continue; }
            string? hash = null;
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, useAsync: true);
                    if (stream.Length != file.Size) { problems.Add($"\"{file.Path}\" has another size than the manifest says (expected {file.Size}, found {stream.Length})."); bad.Add(file.Path); break; }
                    hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
                    break;
                }
                catch (UnauthorizedAccessException) { unreadable.Add($"Access to \"{file.Path}\" is refused to this account."); break; }
                catch (IOException) when (attempt < retries.Length) { await Task.Delay(retries[attempt], cancellationToken).ConfigureAwait(false); }
                catch (IOException) { unreadable.Add($"\"{file.Path}\" cannot be read (held by another process?) even after {retries.Length} more tries."); break; }
            }
            if (hash is not null && !string.Equals(hash, file.Sha256, StringComparison.OrdinalIgnoreCase)) { problems.Add($"\"{file.Path}\" was changed (expected SHA-256 {file.Sha256[..12]}…, found {hash.ToLowerInvariant()[..12]}…)."); bad.Add(file.Path); }
        }
        foreach (var path in Directory.EnumerateFiles(app, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(app, path).Replace('\\', '/');
            if (RuntimeFolders.Any(folder => relative.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase))) continue;
            if (!listed.Contains(relative)) { problems.Add($"\"{relative}\" is not in the manifest."); bad.Add(relative); }
        }
    }
}
