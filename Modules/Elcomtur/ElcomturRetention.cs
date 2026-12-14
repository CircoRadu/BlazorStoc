using System.Text.Json;
using BlazorStoc.Services;

namespace BlazorStoc.Modules.Elcomtur;

// Retention of the Elcomtur backup files kept on the server after an import (Setari -> Preluare Elcomtur -> "Retentie fisiere preluate"): the copies in the elcomtur-backups folder (the import
// itself keeps at most the last two, ElcomturAutoImport.Retention; this period removes also those that are older than the chosen number of days, counted from the day each was taken over to
// this server). Same model as the RO-eFactura retention: 90-365 days, nothing removed until an administrator saves a period once, the clean-up runs once a day with the one of the old backup
// packages (BackupScheduler) and when the period is changed. The value is kept in elcomtur-retention.json in the data folder.

public sealed record ElcomturRetentionPreview(int Count, long Bytes);

public sealed record ElcomturRetentionResult(int Removed, int Failed, long Bytes);

public static class ElcomturRetention
{
    public const int MinDays = 90, MaxDays = 365, DefaultDays = 365;
    public const string RangeMessage = "Perioada de retenție a fișierelor Elcomtur preluate trebuie să fie între 90 și 365 de zile.";

    public static string? Validate(int days) => days is < MinDays or > MaxDays ? RangeMessage : null;

    private static string SettingsPath(IConfiguration configuration) => Path.GetFullPath(BlazorStoc.Startup.AppDataRoot.DataFile(configuration, "elcomtur-retention.json"));

    private sealed record Saved(int Days);

    /// <summary>The saved period in days; 0 while an administrator has not set it (nothing is removed then).</summary>
    public static int ReadDays(IConfiguration configuration)
    {
        try
        {
            var path = SettingsPath(configuration);
            if (!File.Exists(path)) return 0;
            var saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(path));
            return saved is { Days: >= MinDays and <= MaxDays } ? saved.Days : 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException) { return 0; }
    }

    public static void WriteDays(IConfiguration configuration, int days)
    {
        var path = SettingsPath(configuration);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new Saved(days)), new System.Text.UTF8Encoding(false));
        File.Move(temp, path, true);
    }

    /// <summary>The backup files taken over earlier than <paramref name="days"/> ago (the day of the copy to the server is the creation time of the file).</summary>
    public static IReadOnlyList<FileInfo> Expired(IConfiguration configuration, int days, DateTime nowUtc)
    {
        var folder = MariaAssetPaths.ElcomturBackups(configuration);
        if (!Directory.Exists(folder)) return [];
        var limit = nowUtc.AddDays(-days);
        try { return new DirectoryInfo(folder).EnumerateFiles().Where(file => !file.Name.StartsWith(".tmp-", StringComparison.Ordinal) && file.CreationTimeUtc < limit).ToList(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return []; }
    }

    public static ElcomturRetentionPreview Preview(IConfiguration configuration, int days, DateTime nowUtc)
    {
        var expired = Expired(configuration, days, nowUtc);
        return new(expired.Count, expired.Sum(file => file.Length));
    }

    /// <summary>Removes the expired files; one journal entry with the count and the names.</summary>
    public static async Task<ElcomturRetentionResult> RemoveAsync(IConfiguration configuration, int days, DateTime nowUtc, IAuditTrail? audit, IAccessControl? actor, string reason, ILogger? logger, CancellationToken cancellationToken)
    {
        int failed = 0;
        long bytes = 0;
        var names = new List<string>();
        foreach (var file in Expired(configuration, days, nowUtc))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try { var length = file.Length; file.Delete(); names.Add(file.Name); bytes += length; }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { failed++; logger?.LogWarning("An old Elcomtur backup file could not be removed ({ErrorType}).", exception.GetType().Name); }
        }
        if (names.Count > 0)
            await AuditRecorder.RecordActionAsync(audit, actor, AuditEntities.Elcomtur, AuditActions.ElcomturRetentionDelete, "elcomtur-retentie", "Fișiere Elcomtur preluate",
                AuditDetails.Identification(("Fișiere șterse", string.Join(", ", names)), ("Mai vechi de", $"{days} zile de la preluare"), ("Motiv", reason)), "", cancellationToken).ConfigureAwait(false);
        return new(names.Count, failed, bytes);
    }

    /// <summary>The daily clean-up (no run until the period was saved once).</summary>
    public static async Task<int> RunDailyAsync(IConfiguration configuration, IAuditTrail? audit, ILogger logger, CancellationToken cancellationToken)
    {
        var days = ReadDays(configuration);
        if (days == 0) return 0;
        var result = await RemoveAsync(configuration, days, DateTime.UtcNow, audit, new SystemAccess(), $"curățare zilnică, perioada de retenție este de {days} zile", logger, cancellationToken).ConfigureAwait(false);
        if (result.Removed > 0) logger.LogInformation("{Count} old Elcomtur backup files were removed.", result.Removed);
        return result.Removed;
    }
}
