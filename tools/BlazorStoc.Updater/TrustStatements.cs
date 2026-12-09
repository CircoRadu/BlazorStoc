using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

// The application compiles this same file (BlazorStoc.csproj, Setari -> Dezvoltare -> Chei de amprentare) under its own namespace so a project that references both has no clash.
#if BLAZORSTOC_APP
namespace BlazorStoc.Modules.PackageServer.Keys;
#else
namespace BlazorStoc.Updater;
#endif

/// <summary>The request of a development machine to be trusted (.bsr): its public key, fingerprint and name, signed with its own private key (proof that whoever made the file holds the key).</summary>
public sealed record TrustRequestDocument(string Format, string Fingerprint, string PublicKey, string Name, DateTime CreatedUtc, string Signature);

/// <summary>
/// The statement (.bst) a machine that is already trusted signs for another machine: "trust this fingerprint on THIS server, until this time, once". It names the server (its identifier, made by the
/// updater at install and never kept in the database), expires, and carries a number that works once, so a copy of it does nothing on another server, after the time, or twice. The signer is
/// whoever holds a key already in the list of the server; the web application can write the file but cannot make a valid one without such a key (docs/PROPUNERE_CHEI_AMPRENTARE.md, sections 7-8).
/// </summary>
public sealed record TrustStatementDocument(string Format, string SubjectFingerprint, string SubjectName, string ServerId, DateTime IssuedUtc, DateTime ExpiresUtc, string Nonce, string SignerFingerprint, string SignerPublicKey, string Signature);

public sealed record TrustStatementCheck(bool Ok, string? Problem, TrustStatementDocument? Statement);

public static class TrustStatements
{
    public const string RequestFormat = "bsr1", StatementFormat = "bst1";
    public const int MaximumBytes = 8 * 1024, MaximumNameLength = 60;
    public static readonly TimeSpan DefaultValidity = TimeSpan.FromHours(48), MaximumValidity = TimeSpan.FromDays(7);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static string Normalise(string fingerprint) => new string(fingerprint.Where(character => !char.IsWhiteSpace(character) && character != ':').ToArray()).ToLowerInvariant();

    /// <summary>A server identifier: 32 lower-case hexadecimal characters.</summary>
    public static bool IsServerId(string? text) => text is { Length: 32 } && text.All(character => character is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    /// <summary>A name for a machine: letters, digits and a few separators, so it is safe in a file, a journal and a page.</summary>
    public static string? CheckName(string? name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0 || name.Length > MaximumNameLength) return $"Numele calculatorului are între 1 și {MaximumNameLength} caractere.";
        if (name.Any(character => !(char.IsLetterOrDigit(character) || character is ' ' or '-' or '_' or '.'))) return "Numele calculatorului poate avea litere, cifre, spații, cratime, punct și liniuță de subliniere.";
        return null;
    }

    private static string RequestPayload(string fingerprint, string publicKey, string name, DateTime createdUtc) =>
        string.Join('\n', RequestFormat, fingerprint, publicKey, name, createdUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));

    private static string StatementPayload(string subject, string name, string serverId, DateTime issued, DateTime expires, string nonce, string signer) =>
        string.Join('\n', StatementFormat, subject, name, serverId, issued.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture), expires.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture), nonce, signer);

    private static string Sign(SigningKeyStore store, string payload)
    {
        using var key = store.LoadPrivate();
        return Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes(payload), HashAlgorithmName.SHA256));
    }

    private static bool Verify(string publicKeyBase64, string payload, string signatureBase64)
    {
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKeyBase64), out _);
            return key.VerifyData(Encoding.UTF8.GetBytes(payload), Convert.FromBase64String(signatureBase64), HashAlgorithmName.SHA256);
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException) { return false; }
    }

    /// <summary>The request file (.bsr) of the machine that owns <paramref name="store"/>.</summary>
    public static string CreateRequest(SigningKeyStore store, string name, DateTime nowUtc)
    {
        if (CheckName(name) is { } problem) throw new ArgumentException(problem);
        var publicKey = Convert.ToBase64String(store.LoadPublic());
        var fingerprint = SigningKeyStore.Fingerprint(store.LoadPublic());
        name = name.Trim();
        var document = new TrustRequestDocument(RequestFormat, fingerprint, publicKey, name, nowUtc, Sign(store, RequestPayload(fingerprint, publicKey, name, nowUtc)));
        return JsonSerializer.Serialize(document, Json);
    }

    /// <summary>Reads a request file: the format, the fingerprint against the public key and the signature of the machine itself must be right.</summary>
    public static (TrustRequestDocument? Request, string? Problem) ReadRequest(string text)
    {
        if (text.Length > MaximumBytes) return (null, "Fișierul este prea mare pentru o cerere de încredere.");
        TrustRequestDocument? document;
        try { document = JsonSerializer.Deserialize<TrustRequestDocument>(text, Json); }
        catch (JsonException) { return (null, "Fișierul nu este o cerere de încredere (format necunoscut)."); }
        if (document is null || document.Format != RequestFormat || document.Fingerprint is null || document.PublicKey is null || document.Signature is null) return (null, "Fișierul nu este o cerere de încredere (format necunoscut).");
        if (CheckName(document.Name) is { } nameProblem) return (null, nameProblem);
        try
        {
            if (!string.Equals(SigningKeyStore.Fingerprint(Convert.FromBase64String(document.PublicKey)), Normalise(document.Fingerprint), StringComparison.Ordinal)) return (null, "Amprenta din cerere nu corespunde cheii publice.");
        }
        catch (FormatException) { return (null, "Cheia publică din cerere este invalidă."); }
        if (!Verify(document.PublicKey, RequestPayload(document.Fingerprint, document.PublicKey, document.Name, document.CreatedUtc), document.Signature)) return (null, "Semnătura cererii nu se potrivește: fișierul a fost modificat.");
        return (document with { Fingerprint = Normalise(document.Fingerprint) }, null);
    }

    /// <summary>The statement (.bst): this machine (<paramref name="signer"/>, already trusted by the server) asks the server to trust <paramref name="subjectFingerprint"/>.</summary>
    public static string Issue(SigningKeyStore signer, string subjectFingerprint, string subjectName, string serverId, DateTime nowUtc, TimeSpan? validity = null)
    {
        subjectFingerprint = Normalise(subjectFingerprint);
        if (subjectFingerprint.Length != 64 || !subjectFingerprint.All(Uri.IsHexDigit)) throw new ArgumentException("Amprenta are 64 de caractere hexazecimale.");
        if (CheckName(subjectName) is { } problem) throw new ArgumentException(problem);
        if (!IsServerId(serverId)) throw new ArgumentException("Identificatorul serverului are 32 de caractere hexazecimale (se vede în Setări → Dezvoltare → Chei de amprentare, pe server).");
        var period = validity ?? DefaultValidity;
        if (period <= TimeSpan.Zero || period > MaximumValidity) throw new ArgumentException("Valabilitatea este între o clipă și 7 zile.");
        var publicKey = Convert.ToBase64String(signer.LoadPublic());
        var signerFingerprint = SigningKeyStore.Fingerprint(signer.LoadPublic());
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var expires = nowUtc + period;
        var document = new TrustStatementDocument(StatementFormat, subjectFingerprint, subjectName.Trim(), serverId, nowUtc, expires, nonce, signerFingerprint, publicKey,
            Sign(signer, StatementPayload(subjectFingerprint, subjectName.Trim(), serverId, nowUtc, expires, nonce, signerFingerprint)));
        return JsonSerializer.Serialize(document, Json);
    }

    /// <summary>Checks a statement for THIS server: the format, the signature, a signer the server trusts, this server's identifier, the time, and that the subject is not already trusted. The number that works once is checked by the caller.</summary>
    public static TrustStatementCheck Verify(string text, IReadOnlyCollection<string> trusted, string serverId, DateTime nowUtc)
    {
        if (text.Length > MaximumBytes) return new(false, "Fișierul este prea mare pentru o declarație de încredere.", null);
        TrustStatementDocument? document;
        try { document = JsonSerializer.Deserialize<TrustStatementDocument>(text, Json); }
        catch (JsonException) { return new(false, "Fișierul nu este o declarație de încredere (format necunoscut).", null); }
        if (document is null || document.Format != StatementFormat || document.SubjectFingerprint is null || document.SignerPublicKey is null || document.Signature is null || document.Nonce is null || document.ServerId is null)
            return new(false, "Fișierul nu este o declarație de încredere (format necunoscut).", null);
        if (CheckName(document.SubjectName) is { } nameProblem) return new(false, nameProblem, null);
        var subject = Normalise(document.SubjectFingerprint);
        if (subject.Length != 64 || !subject.All(Uri.IsHexDigit)) return new(false, "Amprenta din declarație este invalidă.", null);
        if (document.Nonce.Length != 32 || !document.Nonce.All(Uri.IsHexDigit)) return new(false, "Numărul declarației este invalid.", null);
        string signer;
        try { signer = SigningKeyStore.Fingerprint(Convert.FromBase64String(document.SignerPublicKey)); }
        catch (FormatException) { return new(false, "Cheia semnatarului este invalidă.", null); }
        if (!string.Equals(signer, Normalise(document.SignerFingerprint ?? ""), StringComparison.Ordinal)) return new(false, "Amprenta semnatarului nu corespunde cheii lui publice.", null);
        if (!Verify(document.SignerPublicKey, StatementPayload(subject, document.SubjectName, document.ServerId, document.IssuedUtc, document.ExpiresUtc, document.Nonce, signer), document.Signature))
            return new(false, "Semnătura declarației nu se potrivește: fișierul a fost modificat.", null);
        if (!trusted.Contains(signer, StringComparer.Ordinal)) return new(false, $"Declarația este semnată de o cheie în care acest server nu are încredere ({SigningKeyStore.Display(signer)}).", null);
        if (!string.Equals(document.ServerId, serverId, StringComparison.Ordinal)) return new(false, "Declarația a fost făcută pentru alt server.", null);
        if (nowUtc >= document.ExpiresUtc) return new(false, "Declarația a expirat; cere una nouă.", null);
        if (document.IssuedUtc > nowUtc + TimeSpan.FromMinutes(10)) return new(false, "Declarația are o dată de emitere din viitor (ceasurile calculatoarelor diferă).", null);
        if (document.ExpiresUtc - document.IssuedUtc > MaximumValidity) return new(false, "Declarația are o valabilitate prea mare.", null);
        if (trusted.Contains(subject, StringComparer.Ordinal)) return new(false, "Această cheie este deja de încredere pe acest server.", null);
        return new(true, null, document with { SubjectFingerprint = subject, SignerFingerprint = signer });
    }
}
