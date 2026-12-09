using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace BlazorStoc.Updater;

/// <summary>
/// The identifier of THIS server for the trust statements (docs/PROPUNERE_CHEI_AMPRENTARE.md, section 9): made once by the updater, kept in the updater folder (administrators only) and copied to the
/// trust folder, which the application may read, so the page can show it. It is never in the database: restoring a backup on another server must not bring the identifier of the old one.
/// </summary>
public static class ServerIdentity
{
    public static string File(InstallLayout layout) => Path.Combine(layout.UpdaterFolder, "server-id.txt");
    public static string AnchorFile(InstallLayout layout) => Path.Combine(layout.TrustFolder, "server-id.txt");

    public static string Ensure(InstallLayout layout)
    {
        Directory.CreateDirectory(layout.UpdaterFolder); Directory.CreateDirectory(layout.TrustFolder);
        var path = File(layout);
        var id = System.IO.File.Exists(path) ? System.IO.File.ReadAllText(path).Trim() : "";
        if (!TrustStatements.IsServerId(id))
        {
            id = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            System.IO.File.WriteAllText(path + ".tmp", id);
            System.IO.File.Move(path + ".tmp", path, overwrite: true);
        }
        var anchor = AnchorFile(layout);
        if (!System.IO.File.Exists(anchor) || System.IO.File.ReadAllText(anchor).Trim() != id)
        {
            System.IO.File.WriteAllText(anchor + ".tmp", id);
            System.IO.File.Move(anchor + ".tmp", anchor, overwrite: true);
        }
        return id;
    }
}

/// <summary>The numbers of the statements already used (updater\used-statements.json): a statement works once. Entries are kept until the statement would have expired anyway.</summary>
public sealed class UsedStatements(string file)
{
    private sealed record Entry(string Nonce, DateTime ExpiresUtc);
    private sealed record Document(List<Entry> Used);

    private List<Entry> Load()
    {
        if (!System.IO.File.Exists(file)) return [];
        try { return JsonSerializer.Deserialize<Document>(System.IO.File.ReadAllText(file), InstallLayout.Json)?.Used ?? []; }
        catch (JsonException) { return []; }
    }

    public bool WasUsed(string nonce) => Load().Any(entry => entry.Nonce == nonce);

    public void MarkUsed(string nonce, DateTime expiresUtc, DateTime nowUtc)
    {
        var used = Load().Where(entry => entry.ExpiresUtc > nowUtc && entry.Nonce != nonce).ToList();
        used.Add(new Entry(nonce, expiresUtc));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        System.IO.File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(new Document(used), InstallLayout.Json));
        System.IO.File.Move(file + ".tmp", file, overwrite: true);
    }
}

/// <summary>What the updater did with a trust statement (state/trust-&lt;id&gt;.json), for the application to show.</summary>
public sealed record TrustResultDocument(string Id, bool Ok, string Message, string? Fingerprint, string? Name, string? Signer, string Actor, DateTime DoneUtc);
