using System.Security.Cryptography;
using System.Text;

// The application compiles this same file (BlazorStoc.csproj, Setari -> Dezvoltare -> Chei de amprentare) under its own namespace so a project that references both has no clash.
#if BLAZORSTOC_APP
namespace BlazorStoc.Modules.PackageServer.Keys;
#else
namespace BlazorStoc.Updater;
#endif

/// <summary>
/// The signing key of the machine that builds a release (docs/PROPUNERE_ACTUALIZARE.md, section 7): ECDSA P-256 / SHA-256. The private key stays on the machine that
/// generated it, protected with DPAPI for the Windows user, outside the repository; the public key goes into every package it signs (signer.pub) and its fingerprint
/// is what the server trusts. Any machine that builds releases can have its own key; the server learns the fingerprint once (see PackageVerifier).
/// </summary>
public sealed class SigningKeyStore(string folder)
{
    private const string PrivateFile = "signing-key.private";
    private const string PublicFile = "signing-key.public";
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("BlazorStoc release signing key v1");

    public string Folder { get; } = folder;

    /// <summary>The folder of the current user: %LOCALAPPDATA%\BlazorStoc-release (not in the repository, not shared with other users of the machine).</summary>
    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BlazorStoc-release");

    public bool Exists => File.Exists(Path.Combine(Folder, PrivateFile)) && File.Exists(Path.Combine(Folder, PublicFile));

    /// <summary>Makes a new key. An existing key is never replaced without <paramref name="replace"/> (every server that trusts it would refuse the next release).</summary>
    public string Generate(bool replace = false)
    {
        if (Exists && !replace) throw new InvalidOperationException($"A signing key already exists in {Folder}; keep it (the servers trust its fingerprint) or ask for a new one explicitly.");
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Directory.CreateDirectory(Folder);
        var secret = key.ExportPkcs8PrivateKey();
        try
        {
            File.WriteAllBytes(Path.Combine(Folder, PrivateFile), ProtectedData.Protect(secret, Entropy, DataProtectionScope.CurrentUser));
        }
        finally { CryptographicOperations.ZeroMemory(secret); }
        var publicKey = key.ExportSubjectPublicKeyInfo();
        File.WriteAllText(Path.Combine(Folder, PublicFile), Convert.ToBase64String(publicKey));
        return Fingerprint(publicKey);
    }

    /// <summary>The private key (opened for signing); throws when there is none or when it belongs to another Windows user.</summary>
    public ECDsa LoadPrivate()
    {
        var path = Path.Combine(Folder, PrivateFile);
        if (!File.Exists(path)) throw new FileNotFoundException($"There is no signing key in {Folder}; make one with: BlazorStoc.Updater keygen", path);
        var secret = ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser);
        try
        {
            var key = ECDsa.Create();
            key.ImportPkcs8PrivateKey(secret, out _);
            return key;
        }
        finally { CryptographicOperations.ZeroMemory(secret); }
    }

    // ---- a copy of the key that can be kept offline (docs/RUNBOOK_RECUPERARE_BLAZORSTOC.md) ----
    // The key on disk is protected with DPAPI for ONE Windows user of ONE machine: a copy of that file is useless anywhere else. For a backup the key is exported as a file encrypted with a
    // passphrase (AES-256-GCM, key from PBKDF2-SHA256 with 600,000 rounds and a random salt); the passphrase is typed at the console of the person who exports and never stored. Whoever has the
    // file AND the passphrase can sign packages the servers trust: keep the file offline and the passphrase apart from it.
    private const int ExportIterations = 600_000;
    private const string ExportFormat = "blazorstoc-signing-key-v1";
    private static readonly byte[] ExportAssociatedData = Encoding.UTF8.GetBytes(ExportFormat);

    private sealed record ExportedKey(string Format, int Iterations, string Salt, string Nonce, string Tag, string Data, string Fingerprint);

    public const int MinimumPassphraseLength = 12;

    /// <summary>The private key as a text file (JSON) encrypted with the passphrase. The fingerprint inside is public and lets the importer check what it got.</summary>
    public string ExportEncrypted(string passphrase)
    {
        if (passphrase.Length < MinimumPassphraseLength) throw new ArgumentException($"The passphrase needs at least {MinimumPassphraseLength} characters.");
        using var key = LoadPrivate();
        var secret = key.ExportPkcs8PrivateKey();
        try
        {
            var salt = RandomNumberGenerator.GetBytes(16);
            var nonce = RandomNumberGenerator.GetBytes(12);
            var aesKey = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(passphrase), salt, ExportIterations, HashAlgorithmName.SHA256, 32);
            var cipher = new byte[secret.Length];
            var tag = new byte[16];
            using (var aes = new AesGcm(aesKey, 16)) aes.Encrypt(nonce, secret, cipher, tag, ExportAssociatedData);
            CryptographicOperations.ZeroMemory(aesKey);
            return System.Text.Json.JsonSerializer.Serialize(new ExportedKey(ExportFormat, ExportIterations, Convert.ToBase64String(salt), Convert.ToBase64String(nonce), Convert.ToBase64String(tag), Convert.ToBase64String(cipher),
                Fingerprint(LoadPublic())), new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        }
        finally { CryptographicOperations.ZeroMemory(secret); }
    }

    /// <summary>Puts a key exported with <see cref="ExportEncrypted"/> into this folder, protected for the current Windows user. An existing key is replaced only with <paramref name="replace"/>. Returns the fingerprint.</summary>
    public string ImportEncrypted(string exported, string passphrase, bool replace = false)
    {
        if (Exists && !replace) throw new InvalidOperationException($"A signing key already exists in {Folder}; it is not replaced without being asked.");
        var file = System.Text.Json.JsonSerializer.Deserialize<ExportedKey>(exported, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))
            ?? throw new ArgumentException("The file is not an exported signing key.");
        if (file.Format != ExportFormat || file.Iterations < 100_000) throw new ArgumentException("The file is not an exported signing key (or of a format this version does not know).");
        var aesKey = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(passphrase), Convert.FromBase64String(file.Salt), file.Iterations, HashAlgorithmName.SHA256, 32);
        var cipher = Convert.FromBase64String(file.Data);
        var secret = new byte[cipher.Length];
        try
        {
            try { using var aes = new AesGcm(aesKey, 16); aes.Decrypt(Convert.FromBase64String(file.Nonce), cipher, Convert.FromBase64String(file.Tag), secret, ExportAssociatedData); }
            catch (CryptographicException) { throw new ArgumentException("Wrong passphrase, or the file was changed."); }
            using var key = ECDsa.Create();
            key.ImportPkcs8PrivateKey(secret, out _);
            var publicKey = key.ExportSubjectPublicKeyInfo();
            var fingerprint = Fingerprint(publicKey);
            if (!string.Equals(fingerprint, file.Fingerprint, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("The key inside does not match the fingerprint written in the file.");
            Directory.CreateDirectory(Folder);
            File.WriteAllBytes(Path.Combine(Folder, PrivateFile), ProtectedData.Protect(secret, Entropy, DataProtectionScope.CurrentUser));
            File.WriteAllText(Path.Combine(Folder, PublicFile), Convert.ToBase64String(publicKey));
            return fingerprint;
        }
        finally { CryptographicOperations.ZeroMemory(secret); CryptographicOperations.ZeroMemory(aesKey); }
    }

    public byte[] LoadPublic() => Convert.FromBase64String(File.ReadAllText(Path.Combine(Folder, PublicFile)).Trim());

    /// <summary>SHA-256 of the public key (SubjectPublicKeyInfo), lower case hex: what a server trusts and what the person who installs compares with the release output.</summary>
    public static string Fingerprint(byte[] publicKey) => Convert.ToHexString(SHA256.HashData(publicKey)).ToLowerInvariant();

    /// <summary>The fingerprint in groups of eight characters for reading aloud or comparing by eye.</summary>
    public static string Display(string fingerprint) =>
        string.Join(' ', Enumerable.Range(0, (fingerprint.Length + 7) / 8).Select(index => fingerprint.Substring(index * 8, Math.Min(8, fingerprint.Length - index * 8))));
}
