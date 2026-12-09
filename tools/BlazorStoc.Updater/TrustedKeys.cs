using System.Text.Json;

namespace BlazorStoc.Updater;

public sealed record TrustedKey(string Fingerprint, DateTime AddedUtc, string AddedBy, string Note, string? Name = null);

/// <summary>
/// The signers this server trusts (trusted-keys.json in the updater folder, kept for administrators, see <see cref="Acl"/>): the fingerprints of public keys. A package is
/// installed only when its signer is here. A key is added by an administrator at the installer, who compares the fingerprint with the one printed on the build machine
/// (docs/PROPUNERE_ACTUALIZARE.md, section 7); the web application cannot add one by itself: it can only hand the updater a statement signed by a key that is already trusted, see TrustStatements).
/// </summary>
public sealed class TrustedKeys(string file, string? anchorFile = null)
{
    private sealed record Document(List<TrustedKey> Keys);

    public IReadOnlyList<TrustedKey> Load()
    {
        if (!File.Exists(file)) return [];
        try { return JsonSerializer.Deserialize<Document>(File.ReadAllText(file), InstallLayout.Json)?.Keys ?? []; }
        catch (JsonException) { throw new InvalidOperationException($"{file} cannot be read; no signer is trusted until it is repaired (or removed, which starts a new list)."); }
    }

    public IReadOnlyList<string> Fingerprints() => [.. Load().Select(key => key.Fingerprint)];

    public bool Contains(string fingerprint) => Load().Any(key => string.Equals(key.Fingerprint, Normalise(fingerprint), StringComparison.Ordinal));

    /// <summary>Adds a fingerprint (64 hex characters; spaces are ignored). Adding one that is already there changes nothing.</summary>
    public TrustedKey Add(string fingerprint, string addedBy, string note, DateTime nowUtc, string? name = null)
    {
        var normal = Normalise(fingerprint);
        if (normal.Length != 64 || !normal.All(Uri.IsHexDigit)) throw new ArgumentException("A fingerprint is 64 hexadecimal characters (spaces are ignored).");
        var keys = Load().ToList();
        if (keys.FirstOrDefault(key => key.Fingerprint == normal) is { } existing) return existing;
        var added = new TrustedKey(normal, nowUtc, addedBy, note, CleanName(name));
        keys.Add(added);
        Save(keys);
        return added;
    }

    /// <summary>The name of the machine of a trusted key (a label for people, shown by the application next to the fingerprint). False when the key is not trusted.</summary>
    public bool SetName(string fingerprint, string? name)
    {
        var normal = Normalise(fingerprint);
        var keys = Load().ToList();
        var index = keys.FindIndex(key => key.Fingerprint == normal);
        if (index < 0) return false;
        keys[index] = keys[index] with { Name = CleanName(name) };
        Save(keys);
        return true;
    }

    private static string? CleanName(string? name) => string.IsNullOrWhiteSpace(name) ? null : new string(name.Where(character => !char.IsControl(character)).ToArray()).Trim() is { Length: > 0 } text ? text[..Math.Min(text.Length, 60)] : null;

    public bool Remove(string fingerprint)
    {
        var normal = Normalise(fingerprint);
        var keys = Load().ToList();
        if (keys.RemoveAll(key => key.Fingerprint == normal) == 0) return false;
        Save(keys);
        return true;
    }

    public static string Normalise(string fingerprint) => new string(fingerprint.Where(character => !char.IsWhiteSpace(character) && character != ':').ToArray()).ToLowerInvariant();

    private void Save(List<TrustedKey> keys)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temporary = file + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(new Document(keys), InstallLayout.Json));
        File.Move(temporary, file, overwrite: true);
        PublishAnchor(keys);
    }

    /// <summary>The fingerprints this server trusts, as a file the application can READ (the folder trust/ is changeable by administrators only): the application checks the signature of
    /// its own release against it (see AppIntegrity in the application). Written whenever the list changes and at every installation.</summary>
    public void PublishAnchor() => PublishAnchor(Load());

    private void PublishAnchor(IReadOnlyList<TrustedKey> keys)
    {
        if (anchorFile is null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(anchorFile)!);
        var temporary = anchorFile + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(new { signers = keys.Select(key => key.Fingerprint).ToArray(), names = keys.Where(key => key.Name is not null).ToDictionary(key => key.Fingerprint, key => key.Name!) }, InstallLayout.Json));
        File.Move(temporary, anchorFile, overwrite: true);
    }
}
