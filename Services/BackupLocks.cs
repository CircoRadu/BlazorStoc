using System.Globalization;

namespace BlazorStoc.Services;

/// <summary>
/// The lock of a backup package: a package that is locked is never removed, by the automatic retention (on the server or on the NAS) or by hand. The newest
/// <see cref="BackupSettingsRules.KeepNewest"/> packages are locked by the rule itself (nothing is stored for them); besides, an administrator can lock any package by hand.
/// A manual lock is a small file next to the package, <c>&lt;package&gt;.zip.lock</c> (like the <c>.sha256</c> of the package): the package is locked when the file exists,
/// whatever it holds (a damaged file still locks), one damaged or lost file touches one package only, and a restoration of the database does not change the folder.
/// </summary>
public static class BackupLocks
{
    public const string Extension = ".lock";

    public static string PathOf(string directory, string fileName) => Path.Combine(directory, fileName + Extension);

    /// <summary>The names of the packages locked by hand. An unreadable folder throws: the caller then does not remove anything.</summary>
    public static IReadOnlySet<string> Read(string directory)
    {
        if (!Directory.Exists(directory)) return new HashSet<string>(StringComparer.Ordinal);
        return Directory.EnumerateFiles(directory, "*.zip" + Extension)
            .Select(path => Path.GetFileName(path)[..^Extension.Length]).ToHashSet(StringComparer.Ordinal);
    }

    public static void Set(string directory, string fileName, string by)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(PathOf(directory, fileName), $"{by}|{DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)}");
    }

    public static void Clear(string directory, string fileName)
    {
        var path = PathOf(directory, fileName);
        if (File.Exists(path)) File.Delete(path);
    }

    /// <summary>The package is locked by the rule (among the newest packages of the server) or by hand.</summary>
    public static bool IsLocked(string directory, IReadOnlyList<BackupPackage> local, string fileName) =>
        File.Exists(PathOf(directory, fileName)) || BackupSettingsRules.NewestNames(local.Where(package => !package.TimeUnverified).Select(package => (package.FileName, package.CreatedAtUtc))).Contains(fileName);
}

public interface IBackupLockService
{
    /// <summary>Locks or unlocks a package by hand (administrator only; journaled). The package may be on the server or only on the NAS.</summary>
    Task SetLockedAsync(string fileName, bool locked, CancellationToken cancellationToken = default);
    /// <summary>The names of the packages locked by hand (the right to see the backups).</summary>
    Task<IReadOnlySet<string>> ListLockedAsync(CancellationToken cancellationToken = default);
}

public sealed class BackupLockService(IConfiguration configuration, IAccessControl access, IAuditTrail? audit = null) : IBackupLockService
{
    public async Task<IReadOnlySet<string>> ListLockedAsync(CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync("setari-backup.view", cancellationToken).ConfigureAwait(false);
        try { return BackupLocks.Read(MariaAssetPaths.DatabaseBackups(configuration)); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return new HashSet<string>(StringComparer.Ordinal); }
    }

    public async Task SetLockedAsync(string fileName, bool locked, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync("setari-backup.backup", cancellationToken).ConfigureAwait(false);
        if (fileName.Length == 0 || fileName != Path.GetFileName(fileName) || !fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Pachet invalid.");
        var directory = MariaAssetPaths.DatabaseBackups(configuration);
        var already = File.Exists(BackupLocks.PathOf(directory, fileName));
        if (already == locked) return;
        if (locked) BackupLocks.Set(directory, fileName, await access.GetUsernameAsync(cancellationToken).ConfigureAwait(false) ?? "");
        else BackupLocks.Clear(directory, fileName);
        await AuditRecorder.RecordActionAsync(audit, access, AuditEntities.DatabaseBackup, locked ? AuditActions.BackupLocked : AuditActions.BackupUnlocked, fileName, $"Pachet: {fileName}",
            AuditDetails.Identification(("Pachet", fileName), ("Blocare", locked ? "manuală: nu se șterge automat și nici manual" : "manuală scoasă: se aplică din nou regulile obișnuite")), "", cancellationToken).ConfigureAwait(false);
    }
}
