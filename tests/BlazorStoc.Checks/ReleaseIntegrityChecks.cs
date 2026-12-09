using System.Text.Json;
using BlazorStoc.Updater;

namespace BlazorStoc.Checks;

// The integrity guard outside the application (tools/BlazorStoc.Updater: verify-install, repair, fallback; the supervisor calls them before every start). Each case is a scenario of
// docs/PLAN_CONTINGENTA_VERIFICARE_INTEGRITATE.md run on a temporary installation with a temporary signing key; nothing outside the temporary folder is touched.
public static class ReleaseIntegrityChecks
{
    private static readonly DateTime Before = new(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime After = new(2026, 12, 30, 0, 0, 0, DateTimeKind.Utc);

    private static async Task<int> Run(InstallLayout layout, string command, params string[] more)
    {
        var args = new List<string> { command, "--install-root", layout.Root };
        args.AddRange(more);
        var output = Console.Out; var error = Console.Error;
        var capture = new StringWriter(); Console.SetOut(capture); Console.SetError(capture);
        try { return await global::Cli.RunAsync([.. args], location: new FixedLocation(layout.Root)); }
        finally { Console.SetOut(output); Console.SetError(error); if (Environment.GetEnvironmentVariable("BS_DEBUG") == "1") Console.WriteLine("[" + command + "] " + capture); }
    }

    private sealed class FixedLocation(string root) : IInstallLocationStore
    {
        public string? Read() => root;
        public void Write(string installRoot) { }
        public void Clear() { }
    }

    private static async Task<InstallLayout> InstallAsync(string folder, SigningKeyStore keys, params (string Version, int Schema)[] versions)
    {
        var layout = new InstallLayout(Path.Combine(folder, "root"));
        layout.EnsureFolders();
        Directory.CreateDirectory(layout.AppliedFolder);
        var fingerprint = SigningKeyStore.Fingerprint(keys.LoadPublic());
        new TrustedKeys(layout.TrustedKeysFile, layout.TrustAnchorFile).Add(fingerprint, "test", "test", DateTime.UtcNow);
        foreach (var (version, schema) in versions)
        {
            var app = Path.Combine(folder, "published-" + version);
            Directory.CreateDirectory(Path.Combine(app, "wwwroot"));
            await File.WriteAllTextAsync(Path.Combine(app, "BlazorStoc.dll"), "dll of " + version + new string('x', 5000));
            await File.WriteAllTextAsync(Path.Combine(app, "Other.dll"), "other " + version);
            await File.WriteAllTextAsync(Path.Combine(app, "wwwroot", "app.css"), "body{}");
            var describe = JsonSerializer.Serialize(new { version, schemaVersion = schema, migrations = new[] { new { version = schema, description = "first", checksum = new string('1', 64) } } });
            var package = Path.Combine(layout.AppliedFolder, $"BlazorStoc-{version}.bsu");
            var manifest = await PackageBuilder.PackAsync(app, describe, package, keys, "win-x64", "net9.0", null, DateTime.UtcNow);
            await PackageExtractor.ExtractAsync(package, manifest, layout.ReleaseFolder(version));
        }
        layout.SetCurrent(versions[^1].Version);
        if (versions.Length > 1) layout.SetPrevious(versions[^2].Version);
        return layout;
    }

    public static async Task RunAsync(Action<bool, string> check)
    {
        var folder = Path.Combine(Path.GetTempPath(), "bs-relint-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var keys = new SigningKeyStore(Path.Combine(folder, "keys"));
            keys.Generate();
            var layout = await InstallAsync(folder, keys, ("1.0.1", 5), ("1.0.2", 5));
            string Dll(string version) => Path.Combine(layout.AppFolder(version), "BlazorStoc.dll");
            var dataFile = Path.Combine(folder, "root", "data-stays.txt");
            await File.WriteAllTextAsync(dataFile, "data");
            var now = After.ToString("o");

            check(await Run(layout, "verify-install", "--no-retries", "--now", now) == 0, "Integrity guard: untouched version matches (exit 0)");

            await File.AppendAllTextAsync(Dll("1.0.2"), "x");
            check(await Run(layout, "verify-install", "--no-retries", "--now", Before.ToString("o")) == 10, "Integrity guard: a changed file in the warning period is only reported (exit 10)");
            check(await Run(layout, "verify-install", "--no-retries", "--now", now) == 20, "Integrity guard: after the warning period a changed file asks for action (exit 20)");
            check(await Run(layout, "repair") == 0 && await Run(layout, "verify-install", "--no-retries", "--now", now) == 0, "Integrity guard: repair puts the file back from the signed package and the version matches");
            check(Directory.EnumerateDirectories(layout.ReleasesFolder).Any(path => Path.GetFileName(path).StartsWith("1.0.2.old-")) && !Directory.Exists(layout.ReleaseFolder("1.0.2") + ".partial"), "Integrity guard: repair extracts aside and keeps the replaced folder, no partial folder is left");
            check(await Run(layout, "repair") == 0, "Integrity guard: repair on a matching version changes nothing");

            File.Delete(layout.ManifestFile("1.0.2"));
            check(await Run(layout, "verify-install", "--no-retries", "--now", now) == 20 && await Run(layout, "repair") == 0 && await Run(layout, "verify-install", "--no-retries", "--now", now) == 0,
                "Integrity guard: a missing manifest is a mismatch and the repair brings it back (scenario 7)");

            await File.WriteAllTextAsync(Path.Combine(layout.AppFolder("1.0.2"), "planted.dll"), "evil");
            check(await Run(layout, "verify-install", "--no-retries", "--now", now) == 20, "Integrity guard: a file that is not in the manifest is a mismatch");
            await Run(layout, "repair");
            Directory.CreateDirectory(Path.Combine(layout.AppFolder("1.0.2"), "logs"));
            await File.WriteAllTextAsync(Path.Combine(layout.AppFolder("1.0.2"), "logs", "today.log"), "log");
            check(await Run(layout, "verify-install", "--no-retries", "--now", now) == 0, "Integrity guard: files the application writes (logs, data, keys) are not part of the check");

            using (var held = new FileStream(Dll("1.0.2"), FileMode.Open, FileAccess.Read, FileShare.None))
                check(await Run(layout, "verify-install", "--no-retries", "--now", now) == 30, "Integrity guard: a file that cannot be read is reported as unreadable, not as a change (exit 30)");

            File.Delete(Path.Combine(layout.ReleaseFolder("1.0.2"), "release.sig"));
            check(await Run(layout, "verify-install", "--no-retries", "--now", now) == 0, "Integrity guard: a version installed without a signature is not checked and does not stop the start");
            await Run(layout, "repair", "--version", "1.0.2");
            if (!File.Exists(Path.Combine(layout.ReleaseFolder("1.0.2"), "release.sig"))) { /* repair of an unsigned version is a no-op by design; restore it the same way an update would */ }

            // A key the server does not trust (scenario 6): the check refuses, and the repair does not take a package of that signer either.
            var stranger = new SigningKeyStore(Path.Combine(folder, "stranger-keys")); stranger.Generate();
            var other = await InstallAsync(Path.Combine(folder, "other"), stranger, ("2.0.1", 5));
            new TrustedKeys(other.TrustedKeysFile, other.TrustAnchorFile).Remove(SigningKeyStore.Fingerprint(stranger.LoadPublic()));
            new TrustedKeys(other.TrustedKeysFile, other.TrustAnchorFile).Add(SigningKeyStore.Fingerprint(keys.LoadPublic()), "test", "test", DateTime.UtcNow);
            check(await Run(other, "verify-install", "--no-retries", "--now", now) == 20 && await Run(other, "repair") == 21, "Integrity guard: a manifest of an unknown signer is a mismatch and its package is not used to repair (scenario 6)");

            // Fallback: the current version is damaged, there is no package to repair it from (scenario 8): the previous version, checked the same way, takes over when the schema is the same.
            var two = await InstallAsync(Path.Combine(folder, "two"), keys, ("3.0.1", 7), ("3.0.2", 7));
            await File.AppendAllTextAsync(Path.Combine(two.AppFolder("3.0.2"), "BlazorStoc.dll"), "x");
            foreach (var package in Directory.GetFiles(two.AppliedFolder)) File.Delete(package);
            check(await Run(two, "repair") == 21, "Integrity guard: with no signed package the repair says so and changes nothing");
            check(await Run(two, "fallback") == 0 && two.Current == "3.0.1" && two.Previous is null && await Run(two, "verify-install", "--no-retries", "--now", now) == 0, "Integrity guard: the previous verified version takes over (rollback)");
            check(File.Exists(IntegrityEvents.FileFor(two)) && (await File.ReadAllTextAsync(IntegrityEvents.FileFor(two), System.Text.Encoding.UTF8)).Contains(IntegrityEvents.RolledBack), "Integrity guard: every action leaves an event with its exact operation name for the journal");

            var lines = (await File.ReadAllLinesAsync(IntegrityEvents.FileFor(two), System.Text.Encoding.UTF8)).Length;
            await Run(two, "fallback");
            await Run(two, "verify-install", "--no-retries", "--now", now);
            IntegrityEvents.Append(two, "x", "1.0.0", "same"); IntegrityEvents.Append(two, "x", "1.0.0", "same");
            check((await File.ReadAllLinesAsync(IntegrityEvents.FileFor(two), System.Text.Encoding.UTF8)).Length == lines + 1, "Integrity guard: the same event repeated is written once");

            var schema = await InstallAsync(Path.Combine(folder, "schema"), keys, ("4.0.1", 7), ("4.0.2", 8));
            await File.AppendAllTextAsync(Path.Combine(schema.AppFolder("4.0.2"), "BlazorStoc.dll"), "x");
            foreach (var package in Directory.GetFiles(schema.AppliedFolder)) File.Delete(package);
            check(await Run(schema, "fallback") == 22 && schema.Current == "4.0.2", "Integrity guard: an earlier version with another database schema is not used (safe mode instead)");
            var damagedBoth = await InstallAsync(Path.Combine(folder, "both"), keys, ("5.0.1", 7), ("5.0.2", 7));
            await File.AppendAllTextAsync(Path.Combine(damagedBoth.AppFolder("5.0.1"), "BlazorStoc.dll"), "x");
            await File.AppendAllTextAsync(Path.Combine(damagedBoth.AppFolder("5.0.2"), "BlazorStoc.dll"), "x");
            foreach (var package in Directory.GetFiles(damagedBoth.AppliedFolder)) File.Delete(package);
            check(await Run(damagedBoth, "fallback") == 22 && damagedBoth.Current == "5.0.2", "Integrity guard: no valid version left means no switch (the supervisor starts the safe mode)");

            // The offline copy of the signing key (key-export / key-import): encrypted with a passphrase, restorable on another folder (another machine, in real life), wrong passphrase or a changed file refused.
            var exported = keys.ExportEncrypted("o parola lunga si buna 2026");
            var restoredKeys = new SigningKeyStore(Path.Combine(folder, "restored-keys"));
            var restoredFingerprint = restoredKeys.ImportEncrypted(exported, "o parola lunga si buna 2026");
            var sample = System.Text.Encoding.UTF8.GetBytes("manifest");
            using (var original = keys.LoadPrivate())
            using (var restored = restoredKeys.LoadPrivate())
            {
                var signature = restored.SignData(sample, System.Security.Cryptography.HashAlgorithmName.SHA256);
                using var verifier = System.Security.Cryptography.ECDsa.Create();
                verifier.ImportSubjectPublicKeyInfo(keys.LoadPublic(), out _);
                check(restoredFingerprint == SigningKeyStore.Fingerprint(keys.LoadPublic()) && verifier.VerifyData(sample, signature, System.Security.Cryptography.HashAlgorithmName.SHA256),
                    "Key copy: a key exported with a passphrase and imported again has the same fingerprint and signs what the original public key accepts");
            }
            check(!exported.Contains("PRIVATE", StringComparison.OrdinalIgnoreCase) && exported.Contains(SigningKeyStore.Fingerprint(keys.LoadPublic())), "Key copy: the file holds the key encrypted (nothing readable) and the public fingerprint");
            bool Refused(Action action) { try { action(); return false; } catch (Exception exception) when (exception is ArgumentException or InvalidOperationException) { return true; } }
            check(Refused(() => new SigningKeyStore(Path.Combine(folder, "other-keys")).ImportEncrypted(exported, "parola gresita, de asemenea lunga")), "Key copy: a wrong passphrase is refused");
            check(Refused(() => new SigningKeyStore(Path.Combine(folder, "other-keys2")).ImportEncrypted(exported.Replace("\"Data\": \"", "\"Data\": \"AAAA"), "o parola lunga si buna 2026")), "Key copy: a changed file is refused");
            check(Refused(() => keys.ExportEncrypted("scurta")) && Refused(() => restoredKeys.ImportEncrypted(exported, "o parola lunga si buna 2026")), "Key copy: a short passphrase is refused and an existing key is not replaced without being asked");
            check(!(await File.ReadAllTextAsync(Path.Combine(restoredKeys.Folder, "signing-key.private"))).Contains("PRIVATE", StringComparison.OrdinalIgnoreCase), "Key copy: the imported key is stored protected for the Windows user, not as text");

            check(File.ReadAllText(dataFile) == "data", "Integrity guard: data outside the release folders is untouched by repair and rollback");
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }
}
