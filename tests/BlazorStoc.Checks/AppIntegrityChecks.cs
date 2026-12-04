using System.Security.Cryptography;
using System.Text;
using BlazorStoc.Modules;
using BlazorStoc.Services;
using BlazorStoc.Startup;
using BlazorStoc.Updater;

namespace BlazorStoc.Checks;

// Stage 2 of the protection of the installation: the application checks its own files against the signed manifest of its release (Startup/AppIntegrity.cs).
public static class AppIntegrityChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "bs-integrity-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var good = Release(root, "good", key, key, trust: key);
            check((await AppIntegrity.VerifyAsync(good.App, good.Anchor)).State == AppIntegrityState.Ok, "Integrity: untouched release is Ok");

            var tampered = Release(root, "tampered", key, key, trust: key);
            File.AppendAllText(Path.Combine(tampered.App, "BlazorStoc.dll"), "x");
            var report = await AppIntegrity.VerifyAsync(tampered.App, tampered.Anchor);
            check(report.State == AppIntegrityState.Tampered && report.Blocked && report.Problems.Any(p => p.Contains("BlazorStoc.dll")), "Integrity: a changed file blocks and is named");

            var extra = Release(root, "extra", key, key, trust: key);
            File.WriteAllText(Path.Combine(extra.App, "planted.dll"), "evil");
            check((await AppIntegrity.VerifyAsync(extra.App, extra.Anchor)).Problems.Any(p => p.Contains("planted.dll")), "Integrity: a file not in the manifest is reported");

            var runtime = Release(root, "runtime", key, key, trust: key);
            Directory.CreateDirectory(Path.Combine(runtime.App, "logs"));
            File.WriteAllText(Path.Combine(runtime.App, "logs", "today.log"), "log");
            check((await AppIntegrity.VerifyAsync(runtime.App, runtime.Anchor)).State == AppIntegrityState.Ok, "Integrity: runtime folders (logs) are not checked");

            var missing = Release(root, "missing", key, key, trust: key);
            File.Delete(Path.Combine(missing.App, "BlazorStoc.dll"));
            check((await AppIntegrity.VerifyAsync(missing.App, missing.Anchor)).State == AppIntegrityState.Tampered, "Integrity: a missing file blocks");

            var resigned = Release(root, "resigned", other, other, trust: key);
            var untrusted = await AppIntegrity.VerifyAsync(resigned.App, resigned.Anchor);
            check(untrusted.State == AppIntegrityState.Untrusted && untrusted.Blocked, "Integrity: a manifest signed by an unknown key blocks");

            var forged = Release(root, "forged", key, key, trust: key);
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(forged.App)!, "release.json"), File.ReadAllText(Path.Combine(Path.GetDirectoryName(forged.App)!, "release.json")).Replace("BlazorStoc.dll", "BlazorStoc.dlx"));
            check((await AppIntegrity.VerifyAsync(forged.App, forged.Anchor)).State == AppIntegrityState.Tampered, "Integrity: an edited manifest fails its signature");

            var unsigned = Release(root, "unsigned", key, key, trust: key);
            File.Delete(Path.Combine(Path.GetDirectoryName(unsigned.App)!, "release.sig"));
            var old = await AppIntegrity.VerifyAsync(unsigned.App, unsigned.Anchor);
            check(old.State == AppIntegrityState.Unsigned && !old.Blocked, "Integrity: a version without signature is reported, not blocked");

            var dev = Path.Combine(root, "dev", "app");
            Directory.CreateDirectory(dev);
            var notInstalled = await AppIntegrity.VerifyAsync(dev);
            check(notInstalled.State == AppIntegrityState.NotInstalled && !notInstalled.Blocked, "Integrity: a development folder is not checked");

            // A file locked for a moment (antivirus, backup) is read again before it counts; a file locked for good is reported as unreadable, not as changed.
            var locked = Release(root, "locked", key, key, trust: key);
            var lockFile = Path.Combine(locked.App, "BlazorStoc.dll");
            var hold = new FileStream(lockFile, FileMode.Open, FileAccess.Read, FileShare.None);
            _ = Task.Run(async () => { await Task.Delay(300); hold.Dispose(); });
            check((await AppIntegrity.VerifyAsync(locked.App, locked.Anchor, retries: [TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(600)])).State == AppIntegrityState.Ok, "Integrity: a file locked for a moment is read again and matches");
            using (new FileStream(lockFile, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var stuck = await AppIntegrity.VerifyAsync(locked.App, locked.Anchor, retries: [TimeSpan.FromMilliseconds(10)]);
                check(stuck.State == AppIntegrityState.AccessDenied && !stuck.Blocked, "Integrity: a file that stays locked is reported as unreadable, not as changed, and does not block");
            }

            var entry = AppIntegrityService.Entry(report, AppIntegrityState.Ok);
            check(entry.Action == AuditActions.IntegrityViolation && entry.Action.StartsWith("Integritate"), "Integrity: the journal entry names the exact operation");
            check(AppIntegrityService.Entry(await AppIntegrity.VerifyAsync(good.App, good.Anchor), AppIntegrityState.Tampered).Action == AuditActions.IntegrityRestored, "Integrity: return to normal has its own operation");
        }
        finally { try { Directory.Delete(root, true); } catch (IOException) { } }
    }

    private static (string App, string Anchor, AppIntegrityReport Report) Release(string root, string name, ECDsa signer, ECDsa publicKeyOwner, ECDsa trust)
    {
        var release = Path.Combine(root, "releases", name);
        var app = Path.Combine(release, "app");
        Directory.CreateDirectory(app);
        File.WriteAllText(Path.Combine(app, "BlazorStoc.dll"), "dll-" + name);
        File.WriteAllText(Path.Combine(app, "appsettings.json"), "{}");
        var files = Directory.EnumerateFiles(app).Select(path => new PackageFile(Path.GetFileName(path), Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant(), new FileInfo(path).Length)).ToList();
        var manifest = new PackageManifest(PackageManifest.CurrentFormat, PackageManifest.ProductName, "9.9.9", null, "win", "win-x64", DateTime.UtcNow, 1, [], files, null);
        var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(manifest, PackageManifest.Json);
        File.WriteAllBytes(Path.Combine(release, "release.json"), bytes);
        File.WriteAllText(Path.Combine(release, "release.sig"), Convert.ToBase64String(signer.SignData(bytes, HashAlgorithmName.SHA256)));
        var publicKey = publicKeyOwner.ExportSubjectPublicKeyInfo();
        File.WriteAllText(Path.Combine(release, "release.pub"), Convert.ToBase64String(publicKey));
        var anchor = Path.Combine(root, "trust-" + name, "signers.json");
        Directory.CreateDirectory(Path.GetDirectoryName(anchor)!);
        File.WriteAllText(anchor, System.Text.Json.JsonSerializer.Serialize(new { signers = new[] { SigningKeyStore.Fingerprint(trust.ExportSubjectPublicKeyInfo()) } }));
        return (app, anchor, new AppIntegrityReport(AppIntegrityState.Ok, "9.9.9", "", [], DateTime.UtcNow));
    }
}
