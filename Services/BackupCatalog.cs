using System.Globalization;
using System.Text.RegularExpressions;

namespace BlazorStoc.Services;

/// <summary>One row of the table of available backups: a package on the server, on the NAS, or on both (matched by file name).</summary>
public sealed record BackupCatalogRow(string FileName, BackupKind Kind, long SizeBytes, DateTime CreatedAtUtc, string OperatorName, string OperatorRole,
    bool OnLocal, bool OnNas, bool NasSizeDiffers, string TimeSource = TrustedClock.SourceVerified)
{
    /// <summary>Among the newest packages (of the server or of the NAS): locked by the rule, whatever else is set.</summary>
    public bool AutoLock { get; init; }
    /// <summary>Locked by an administrator (the <c>.lock</c> file next to the package).</summary>
    public bool ManualLock { get; init; }
    public bool Locked => AutoLock || ManualLock;
    /// <summary>A package with an unverified time has no lock: the automatic removal leaves it alone anyway.</summary>
    public bool HasLock => TimeSource != TrustedClock.SourceUnverified;

    /// <summary>Only a local inventory-pickup package, or one with an unverified time, can be deleted from the application, and not while it is locked; nothing is ever deleted on the NAS.</summary>
    public bool CanDelete => OnLocal && !Locked && (Kind == BackupKind.InventoryPickup || TimeSource == TrustedClock.SourceUnverified);
    public bool NasOnly => OnNas && !OnLocal;
}

public static class BackupCatalog
{
    private static readonly Regex NameShape = new(@"^(?<label>.+?) (?<stamp>\d{2}\.\d{2}\.\d{4} \d{2}-\d{2}-\d{2}) (?<role>\S+) (?<name>.+)\.zip$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>The local packages and, when the share could be read, the ones on the NAS. A file of the share that is not named like a package of the application is ignored.</summary>
    public static IReadOnlyList<BackupCatalogRow> Merge(IReadOnlyList<BackupPackage> local, IReadOnlyList<NasShareFile>? share, IReadOnlySet<string>? manualLocks = null)
    {
        var rows = new List<BackupCatalogRow>();
        var nas = (share ?? []).ToDictionary(file => file.FileName, StringComparer.Ordinal);
        foreach (var package in local)
        {
            nas.TryGetValue(package.FileName, out var remote);
            rows.Add(new(package.FileName, package.Kind, package.SizeBytes, package.CreatedAtUtc, package.OperatorName, package.OperatorRole, true, remote is not null,
                remote is not null && remote.SizeBytes != package.SizeBytes, package.TimeSource));
        }
        var known = local.Select(package => package.FileName).ToHashSet(StringComparer.Ordinal);
        foreach (var file in nas.Values.Where(file => !known.Contains(file.FileName)))
            if (FromName(file) is { } row) rows.Add(row);
        // The lock: the newest packages of the server and the newest of the NAS are locked by the rule; the ones with a .lock file are locked by hand.
        var localNewest = BackupSettingsRules.NewestNames(local.Where(package => !package.TimeUnverified).Select(package => (package.FileName, package.CreatedAtUtc)));
        var nasNewest = BackupSettingsRules.NewestNames(rows.Where(row => row.OnNas && row.TimeSource != TrustedClock.SourceUnverified).Select(row => (row.FileName, row.CreatedAtUtc)));
        return [.. rows.Select(row => row with
            {
                AutoLock = row.TimeSource != TrustedClock.SourceUnverified && ((row.OnLocal && localNewest.Contains(row.FileName)) || (row.OnNas && nasNewest.Contains(row.FileName))),
                ManualLock = manualLocks is not null && manualLocks.Contains(row.FileName)
            }).OrderByDescending(row => row.CreatedAtUtc)];
    }

    /// <summary>What the file name of a package says (kind, time, operator); the package itself is not opened.</summary>
    internal static BackupCatalogRow? FromName(NasShareFile file)
    {
        var match = NameShape.Match(file.FileName);
        if (!match.Success) return null;
        BackupKind? kind = null;
        foreach (var candidate in new[] { BackupKind.PreRestore, BackupKind.PreUpdate, BackupKind.Scheduled, BackupKind.Manual, BackupKind.InventoryPickup })
            if (match.Groups["label"].Value == BackupRules.KindLabel(candidate)) { kind = candidate; break; }
        if (kind is null) return null;
        var created = DateTime.TryParseExact(match.Groups["stamp"].Value, "dd.MM.yyyy HH-mm-ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)
            ? DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime() : file.ModifiedUtc;
        return new(file.FileName, kind.Value, file.SizeBytes, created, match.Groups["name"].Value, match.Groups["role"].Value, false, true, false);
    }
}
