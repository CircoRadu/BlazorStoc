using System.IO.Enumeration;
using Microsoft.Extensions.Hosting;

namespace BlazorStoc.Services;

// Setari -> Baza de date -> Spatiu: how much room the application takes on disk, by kind of file, and how much the partitions still have free.
// Read-only; administrators only. Every figure is measured from the folders the application itself uses, so the table closes to the whole.

/// <summary>One kind of file: what it is, where it lives, how much it takes. <see cref="Bytes"/> is null when the place is not readable from here.</summary>
/// <summary><see cref="InDatabase"/>: the figure is the size of database tables (Files is then their count): it is already inside the "Baza de date" row, so it is shown but not added to the total.</summary>
public sealed record DiskUsageCategory(string Id, string Title, string Note, IReadOnlyList<string> Paths, long? Bytes, int Files, IReadOnlyList<long>? PathBytes = null, bool InDatabase = false);

/// <summary>A partition used by the application: its size and its free space.</summary>
public sealed record DiskUsageDrive(string Name, long TotalBytes, long FreeBytes, long ApplicationBytes);

public sealed record DiskUsageReport(DateTime MeasuredUtc, IReadOnlyList<DiskUsageCategory> Categories, IReadOnlyList<DiskUsageDrive> Drives, string? Note)
{
    public long TotalBytes => Categories.Where(category => !category.InDatabase).Sum(category => category.Bytes ?? 0);
}

public interface IDiskUsageService
{
    Task<DiskUsageReport> MeasureAsync(CancellationToken cancellationToken = default);
}

/// <summary>Pure folder arithmetic, apart from the service so it can be checked on temporary folders.</summary>
public static class DiskUsageMeasure
{
    /// <summary>Size and file count of a folder, leaving out the folders in <paramref name="excluded"/> and every link; unreadable entries are skipped. Null when the folder does not exist.</summary>
    public static (long Bytes, int Files)? Folder(string path, IReadOnlyCollection<string> excluded, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) return IsExcluded(Normalize(path), excluded.Select(Normalize).ToArray()) ? null : (new FileInfo(path).Length, 1);
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return null;
        var skip = excluded.Select(Normalize).ToArray();
        long bytes = 0;
        var files = 0;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint, ReturnSpecialDirectories = false };
        var entries = new FileSystemEnumerable<(long Length, bool IsFile)>(path, (ref FileSystemEntry entry) => (entry.IsDirectory ? 0 : entry.Length, !entry.IsDirectory), options)
        {
            ShouldRecursePredicate = (ref FileSystemEntry entry) => !IsExcluded(Normalize(entry.ToFullPath()), skip),
            ShouldIncludePredicate = (ref FileSystemEntry entry) => !entry.IsDirectory && !IsExcluded(Normalize(entry.Directory.ToString()), skip) && !IsExcluded(Normalize(entry.ToFullPath()), skip)
        };
        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bytes += entry.Length;
            files++;
        }
        return (bytes, files);
    }

    public static bool IsExcluded(string normalizedPath, IReadOnlyList<string> normalizedExcluded) =>
        normalizedExcluded.Any(root => normalizedPath.Equals(root, StringComparison.OrdinalIgnoreCase) || normalizedPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));

    public static string Normalize(string path) => Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
}

public sealed class DiskUsageService(IConfiguration configuration, IAccessControl access, IDatabaseStatusService status, IHostEnvironment? environment = null) : IDiskUsageService
{
    public async Task<DiskUsageReport> MeasureAsync(CancellationToken cancellationToken = default)
    {
        await access.EnsureAdministratorAsync(cancellationToken).ConfigureAwait(false);
        string? note = null;

        string? dataDirectory = null;
        try
        {
            var database = await status.ReadDatabaseAsync(cancellationToken).ConfigureAwait(false);
            if (database.Reachable && database.RunsOnThisMachine && database.DataDirectory.Length > 0) dataDirectory = database.DataDirectory;
            else if (database.Reachable && !database.RunsOnThisMachine) note = "Baza de date rulează pe alt calculator: fișierele ei nu sunt pe discul acesta și nu sunt numărate.";
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not AccessDeniedException) { }

        var dataRoot = BlazorStoc.Startup.AppDataRoot.Combine(configuration, "");
        var contentRoot = environment?.ContentRootPath ?? AppContext.BaseDirectory;
        var images = new[] { MariaAssetPaths.ProductImages(configuration), MariaAssetPaths.ServicePhotos(configuration) };
        var added = new[] { MariaAssetPaths.ProjectFiles(configuration), MariaAssetPaths.EntityFiles(configuration), MariaAssetPaths.ArchiveFiles(configuration) };
        var backups = new[] { MariaAssetPaths.DatabaseBackups(configuration) };
        // RO-eFactura keeps its files in the data folder next to the list file (AnafEFactura.LastPath): the downloaded ZIPs and the JSON of the list, archive and pickup state.
        var efacturaFolder = Path.GetDirectoryName(Path.GetFullPath(configuration["Anaf:LastListPath"] ?? BlazorStoc.Startup.AppDataRoot.DataFile(configuration, "efactura-last.json")))!;
        var efactura = new[] { Path.Combine(efacturaFolder, "efactura-zips"), Path.Combine(efacturaFolder, "efactura-last.json"), Path.Combine(efacturaFolder, "efactura-archive.json"), Path.Combine(efacturaFolder, "efactura-state.json"), Path.GetFullPath(BlazorStoc.Startup.AppDataRoot.DataFile(configuration, "efactura-job.json")) };
        // Elcomtur: the copies of the archives taken from the NAS (the last two used) and the files uploaded for an import, which wait in the temporary folder.
        var elcomtur = new[] { MariaAssetPaths.ElcomturBackups(configuration), Path.Combine(Path.GetTempPath(), "BlazorStoc-elcomtur") };
        var database2 = dataDirectory is null ? [] : new[] { dataDirectory };

        // Each wider folder is measured without the narrower ones, so nothing is counted twice and the categories add up.
        var named = images.Concat(added).Concat(backups).Concat(efactura).Concat(elcomtur).Concat(database2).ToArray();
        var rows = await Task.Run(() => new[]
        {
            Row("database", "Baza de date", dataDirectory is null ? "Fișierele serverului bazei de date (tabele, jurnale)." : "Fișierele serverului bazei de date (tabele, jurnale).", database2, [], dataDirectory is null, cancellationToken),
            Row("images", "Imagini", "Imaginile produselor și fotografiile de service.", images, [], false, cancellationToken),
            Row("files", "Fișiere adăugate din aplicație", "Documentele proiectelor, fișierele atașate entităților și arhiva.", added, [], false, cancellationToken),
            Row("backups", "Backup-uri", "Pachetele de backup ale bazei de date.", backups, [], false, cancellationToken),
            Row("efactura", "RO-eFactura", "Facturile descărcate de la ANAF (ZIP) și fișierele listei, arhivei și stării preluării.", efactura, [], false, cancellationToken),
            Row("elcomtur", "Elcomtur", "Copiile arhivelor luate de pe NAS și fișierele încărcate pentru import.", elcomtur, [], false, cancellationToken),
            Row("application", "Fișierele aplicației", "Programul, resursele și fișierele lui de lucru.", [contentRoot], named, false, cancellationToken),
            Row("other", "Alte fișiere ale aplicației", "Restul directorului de date: programele bazei de date, chei, jurnale.", [dataRoot], named.Append(contentRoot).ToArray(), false, cancellationToken)
        }, cancellationToken).ConfigureAwait(false);

        var categories = rows.Where(row => !(row.Id == "database" && row.Bytes is null && dataDirectory is null)).ToList();
        if (await ActivityTablesAsync(cancellationToken).ConfigureAwait(false) is { } activity) categories.Add(activity);
        var drives = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var category in categories)
            for (var index = 0; index < category.Paths.Count; index++)
            {
                var root = Path.GetPathRoot(Path.GetFullPath(category.Paths[index]));
                if (string.IsNullOrEmpty(root)) continue;
                drives[root] = drives.GetValueOrDefault(root) + (category.PathBytes is { } sizes && index < sizes.Count ? sizes[index] : 0);
            }
        var driveRows = new List<DiskUsageDrive>();
        foreach (var (root, bytes) in drives)
        {
            try
            {
                var drive = new DriveInfo(root);
                driveRows.Add(new DiskUsageDrive(root, drive.TotalSize, drive.AvailableFreeSpace, bytes));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return new DiskUsageReport(DateTime.UtcNow, categories, driveRows, note);
    }

    // ActivityApp keeps no file on this disk: what is imported from it lives in the activity_* tables, already inside the database folder ("Baza de date"), so this row is informative.
    private async Task<DiskUsageCategory?> ActivityTablesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = DatabaseConnections.Create(configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = new MySqlConnector.MySqlCommand("SELECT COUNT(*), COALESCE(SUM(DATA_LENGTH + INDEX_LENGTH), 0) FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_TYPE = 'BASE TABLE' AND TABLE_NAME LIKE 'activity%'", connection);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false) || Convert.ToInt32(reader.GetValue(0)) == 0) return null;
            return new DiskUsageCategory("activity", "ActivityApp", "Datele importate din ActivityApp (tabelele activity_*): sunt în baza de date, deci nu se adună încă o dată la total.", ["în baza de date"], Convert.ToInt64(reader.GetValue(1)), Convert.ToInt32(reader.GetValue(0)), null, true);
        }
        catch (Exception exception) when (exception is not OperationCanceledException) { return null; }
    }

    private static DiskUsageCategory Row(string id, string title, string note, IReadOnlyList<string> paths, IReadOnlyList<string> excluded, bool skipped, CancellationToken cancellationToken)
    {
        if (skipped) return new DiskUsageCategory(id, title, note, paths, null, 0);
        long total = 0;
        var perPath = new List<long>();
        var files = 0;
        var any = false;
        foreach (var path in paths)
        {
            var measured = DiskUsageMeasure.Folder(path, excluded.Where(root => !root.Equals(path, StringComparison.OrdinalIgnoreCase)).ToArray(), cancellationToken);
            if (measured is null) { perPath.Add(0); continue; }
            perPath.Add(measured.Value.Bytes);
            any = true;
            total += measured.Value.Bytes;
            files += measured.Value.Files;
        }
        return new DiskUsageCategory(id, title, note, paths, any ? total : 0, files, perPath);
    }
}
