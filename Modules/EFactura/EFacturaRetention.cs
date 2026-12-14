using System.Text.Json;

namespace BlazorStoc.Services;

// Retention of the invoices downloaded from RO-eFactura (Setari -> RO-eFactura -> "Retentie facturi descarcate"). The downloaded ZIPs (efactura-zips) are kept for a number of days counted from
// the day they were downloaded to this server (the date of the file); older ones are removed. ANAF lists messages for at most 60 days, so a removed ZIP cannot be downloaded again. The value is
// kept in efactura-retention.json next to the list file; until an administrator saves it once, nothing is ever removed. The clean-up runs once a day, together with the clean-up of the old
// backup packages (BackupScheduler), and when the value is changed.

public sealed record EFacturaRetentionPreview(int Count, long Bytes);

public sealed record EFacturaRetentionResult(int Removed, int Failed, long Bytes);

public static class EFacturaRetention
{
    public const int MinDays = 90, MaxDays = 365, DefaultDays = 365;
    public const string RangeMessage = "Perioada de retenție a facturilor descărcate trebuie să fie între 90 și 365 de zile.";

    public static string? Validate(int days) => days is < MinDays or > MaxDays ? RangeMessage : null;

    private static string Folder(IConfiguration configuration) =>
        Path.GetDirectoryName(Path.GetFullPath(configuration["Anaf:LastListPath"] ?? BlazorStoc.Startup.AppDataRoot.DataFile(configuration, "efactura-last.json")))!;

    private static string SettingsPath(IConfiguration configuration) => Path.Combine(Folder(configuration), "efactura-retention.json");

    public static string ZipFolder(IConfiguration configuration) => Path.Combine(Folder(configuration), "efactura-zips");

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

    /// <summary>The downloaded ZIPs older than <paramref name="days"/> (counted from the day each was downloaded).</summary>
    public static IReadOnlyList<FileInfo> Expired(IConfiguration configuration, int days, DateTime nowUtc)
    {
        var folder = ZipFolder(configuration);
        if (!Directory.Exists(folder)) return [];
        var limit = nowUtc.AddDays(-days);
        try { return new DirectoryInfo(folder).EnumerateFiles("*.zip").Where(file => file.LastWriteTimeUtc < limit).ToList(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return []; }
    }

    public static EFacturaRetentionPreview Preview(IConfiguration configuration, int days, DateTime nowUtc)
    {
        var expired = Expired(configuration, days, nowUtc);
        return new(expired.Count, expired.Sum(file => file.Length));
    }

    /// <summary>Removes the expired ZIPs; one journal entry with the count (the invoices are not named one by one: there can be hundreds).</summary>
    public static async Task<EFacturaRetentionResult> RemoveAsync(IConfiguration configuration, int days, DateTime nowUtc, IAuditTrail? audit, IAccessControl? actor, string reason, ILogger? logger, CancellationToken cancellationToken)
    {
        int removed = 0, failed = 0;
        long bytes = 0;
        foreach (var file in Expired(configuration, days, nowUtc))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try { var length = file.Length; file.Delete(); removed++; bytes += length; }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { failed++; logger?.LogWarning("An old RO-eFactura invoice could not be removed ({ErrorType}).", exception.GetType().Name); }
        }
        if (removed > 0)
            await AuditRecorder.RecordActionAsync(audit, actor, "IntegrareANAF", AuditActions.EFacturaRetentionDelete, "efactura-retentie", "Facturi RO-eFactura descărcate",
                AuditDetails.Identification(("Facturi șterse", removed.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("Mai vechi de", $"{days} zile de la descărcare"), ("Motiv", reason),
                    ("Redescărcare", "imposibilă: ANAF listează mesajele doar 60 de zile")), "", cancellationToken).ConfigureAwait(false);
        return new(removed, failed, bytes);
    }

    /// <summary>The daily clean-up (no run until the period was saved once).</summary>
    public static async Task<int> RunDailyAsync(IConfiguration configuration, IAuditTrail? audit, ILogger logger, CancellationToken cancellationToken)
    {
        var days = ReadDays(configuration);
        if (days == 0) return 0;
        var result = await RemoveAsync(configuration, days, DateTime.UtcNow, audit, new SystemAccess(), $"curățare zilnică, perioada de retenție este de {days} zile", logger, cancellationToken).ConfigureAwait(false);
        if (result.Removed > 0) logger.LogInformation("{Count} old RO-eFactura invoices were removed.", result.Removed);
        return result.Removed;
    }
}
