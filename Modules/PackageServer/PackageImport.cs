using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using BlazorStoc.Services;
using BlazorStoc.Services.Update;

namespace BlazorStoc.Modules.PackageServer;

// Taking a package of a proposal or of a bug report from the server into this database (a developer, "Preia"): the package is downloaded and given to the importer of the module that owns the
// items (IReportPackageImporter), which makes a new item with the text and the pictures of the package; its description starts with a line that names the package, and a package already taken is refused.
public sealed class PackageImportService(PackageServerClient client, IEnumerable<IReportPackageImporter> importers, IAccessControl access, IAuditTrail audit)
{
    public async Task<string> ImportAsync(string folder, string packageName, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(PackageServerSettingsService.RunPermission, cancellationToken).ConfigureAwait(false);
        var importer = importers.FirstOrDefault(item => item.Folder == folder) ?? throw new PackageServerOperationException("Se pot prelua doar pachete de propuneri și de bug-uri (modulul lor este oprit sau lipsește).");
        var bytes = await client.ReadAllAsync(folder, packageName, cancellationToken).ConfigureAwait(false);
        var number = await importer.ImportAsync(bytes, packageName, cancellationToken).ConfigureAwait(false);
        await AuditRecorder.RecordActionAsync(audit, access, AuditEntities.PackageServer, AuditActions.PackageImported, "", number, $"{folder}/{packageName} → {number}", "", cancellationToken).ConfigureAwait(false);
        return $"Pachetul {packageName} a fost preluat ca {number}.";
    }
}

/// <summary>An update package of the server with its description (the file BlazorStoc-x.y.z.json next to it) and how it compares with the installed version.</summary>
public sealed record ServerUpdate(string Name, string Version, long Size, DateTime ModifiedUtc, string Sha256, string Notes, string State)
{
    public const string Newer = "mai nouă", Installed = "instalată", Older = "mai veche", Unknown = "necunoscută";
}

// Setari -> Actualizare -> "Pachete de pe server": the manual check of the server for a newer version and the download of the chosen package into the existing procedure (the check of the
// updater, then the update with notice or at once). Nothing here changes the installation: the package is handed to ApplicationUpdateService.UploadAndCheckAsync like a file chosen by hand.
public sealed partial class ServerUpdateService(PackageServerClient client, IUpdatePackageChecker checker, IAccessControl access, IAuditTrail audit)
{
    [GeneratedRegex(@"^BlazorStoc-(\d+\.\d+\.\d+)\.bsu$", RegexOptions.CultureInvariant)] private static partial Regex NamePattern();

    public static string StateOf(string version, string installed) =>
        Version.TryParse(version, out var candidate) && Version.TryParse(installed, out var current) ? candidate > current ? ServerUpdate.Newer : candidate == current ? ServerUpdate.Installed : ServerUpdate.Older : ServerUpdate.Unknown;

    public async Task<IReadOnlyList<ServerUpdate>> ListAsync(CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(ApplicationUpdateService.ApplyPermission, cancellationToken).ConfigureAwait(false);
        var files = await client.ListAsync(PackageServerClient.UpdateFolder, cancellationToken).ConfigureAwait(false);
        var result = new List<ServerUpdate>();
        foreach (var package in files.Where(item => NamePattern().IsMatch(item.Name)).OrderByDescending(item => Version.TryParse(NamePattern().Match(item.Name).Groups[1].Value, out var number) ? number : new Version(0, 0, 0)))
        {
            var version = NamePattern().Match(package.Name).Groups[1].Value;
            var notes = "";
            if (files.Any(item => item.Name == $"BlazorStoc-{version}.json"))
            {
                try
                {
                    using var description = JsonDocument.Parse(await client.ReadAllAsync(PackageServerClient.UpdateFolder, $"BlazorStoc-{version}.json", cancellationToken).ConfigureAwait(false));
                    if (description.RootElement.TryGetProperty("notes", out var value) && value.ValueKind == JsonValueKind.String) notes = value.GetString() ?? "";
                }
                catch (JsonException) { }
            }
            result.Add(new ServerUpdate(package.Name, version, package.Size, package.ModifiedUtc, package.Sha256, notes, StateOf(version, AppVersion.Current)));
        }
        return result;
    }

    /// <summary>Downloads the package (its SHA-256 must be the one the server lists), then gives it to the check of the updater; returns the report of the check, which the page shows like for a chosen file.</summary>
    public async Task<PackageCheckDocument> DownloadAndCheckAsync(string name, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(ApplicationUpdateService.ApplyPermission, cancellationToken).ConfigureAwait(false);
        if (!NamePattern().IsMatch(name)) throw new PackageServerOperationException("Alege un pachet de actualizare (BlazorStoc-x.y.z.bsu).");
        var listed = (await client.ListAsync(PackageServerClient.UpdateFolder, cancellationToken).ConfigureAwait(false)).FirstOrDefault(item => item.Name == name)
            ?? throw new PackageServerOperationException("Pachetul nu mai este pe server.");
        var temporary = Path.Combine(Path.GetTempPath(), "bsu-" + Guid.NewGuid().ToString("N") + ".bsu");
        try
        {
            string sha;
            await using (var source = await client.OpenReadAsync(PackageServerClient.UpdateFolder, name, cancellationToken).ConfigureAwait(false))
            await using (var target = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    total += read;
                    if (total > ApplicationUpdateService.MaximumPackageBytes) throw new PackageServerOperationException("Pachetul depășește 1 GB.");
                    hash.AppendData(buffer, 0, read);
                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                }
                sha = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            }
            if (!string.Equals(sha, listed.Sha256, StringComparison.OrdinalIgnoreCase)) throw new PackageServerOperationException("Pachetul descărcat nu are SHA-256 anunțat de server: descărcarea a fost refuzată. Încearcă din nou.");
            await AuditRecorder.RecordActionAsync(audit, access, AuditEntities.PackageServer, AuditActions.UpdatePackageDownloaded, "", name,
                $"{name}; {listed.Size:N0} B; SHA-256 {sha}", "", cancellationToken).ConfigureAwait(false);
            await using var file = new FileStream(temporary, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            return await checker.UploadAndCheckAsync(file, name, cancellationToken).ConfigureAwait(false);
        }
        finally { try { if (File.Exists(temporary)) File.Delete(temporary); } catch (IOException) { } }
    }
}

/// <summary>The check of an update package by the updater (what ApplicationUpdateService does for a file chosen by hand); a seam so the download from the server can be tested without an installation.</summary>
public interface IUpdatePackageChecker
{
    Task<PackageCheckDocument> UploadAndCheckAsync(Stream package, string fileName, CancellationToken cancellationToken = default);
}

public sealed class ApplicationUpdateChecker(ApplicationUpdateService updates) : IUpdatePackageChecker
{
    public Task<PackageCheckDocument> UploadAndCheckAsync(Stream package, string fileName, CancellationToken cancellationToken = default) => updates.UploadAndCheckAsync(package, fileName, cancellationToken);
}
