using System.Globalization;
using System.IO.Compression;
using System.Text;
using BlazorStoc.Services;
using Microsoft.Extensions.Hosting;
using MySqlConnector;

namespace BlazorStoc.Modules.PackageServer;

// The packages of proposals and bug reports on the package server (docs/PROPUNERE_SERVER_PACHETE.md). A package is the ZIP of the export of one proposal or report (json, text, pictures),
// named <installation>_<number>.zip in proposals / bugs. It is sent when the item is created or changed and taken away when the item is implemented / resolved or deleted; a developer can also
// send any item by hand. Sending does not happen in the call that saves the item: the package is built in the context of the user (who may be a plain author) and put in a queue, which a background
// worker sends again with growing pauses while the server does not answer.

/// <summary>One waiting operation of the queue: send the package kept in the payload, take the package from the server, or reconcile the server with the database.</summary>
public sealed record PackageQueueItem(int Id, string Kind, int EntityId, string Number, string Action, byte[]? Payload, int Attempts, DateTime CreatedUtc);

public sealed record PackageQueueStatus(int Pending, int Failed, string LastError);

public static class PackageQueueActions
{
    public const string Put = "put", Delete = "delete", Reconcile = "reconcile";
}

public interface IPackageQueueStore
{
    /// <summary>At most one operation waits for an item: a new one replaces the old (a later change of the same proposal is the package that counts).</summary>
    Task UpsertAsync(string kind, int entityId, string number, string action, byte[]? payload, DateTime nowUtc, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PackageQueueItem>> DueAsync(DateTime nowUtc, int max, CancellationToken cancellationToken = default);
    /// <summary>The operation is done: removed, unless it was replaced meanwhile (its creation time changed).</summary>
    Task CompleteAsync(PackageQueueItem item, CancellationToken cancellationToken = default);
    Task FailAsync(PackageQueueItem item, string error, DateTime nextTryUtc, CancellationToken cancellationToken = default);
    Task RemoveAsync(string kind, int entityId, CancellationToken cancellationToken = default);
    Task<PackageQueueStatus> StatusAsync(CancellationToken cancellationToken = default);
}

public sealed class MariaPackageQueueStore(IConfiguration configuration) : IPackageQueueStore
{
    public Task UpsertAsync(string kind, int entityId, string number, string action, byte[]? payload, DateTime nowUtc, CancellationToken cancellationToken = default) =>
        MariaDb.WriteAsync(configuration, async (connection, transaction) =>
        {
            await using var command = new MySqlCommand("""
                INSERT INTO package_server_queue (kind, entity_id, number, action, payload, attempts, last_error, created_utc, next_try_utc) VALUES (@k, @e, @n, @a, @p, 0, '', @now, @now)
                ON DUPLICATE KEY UPDATE number=VALUES(number), action=VALUES(action), payload=VALUES(payload), attempts=0, last_error='', created_utc=VALUES(created_utc), next_try_utc=VALUES(next_try_utc)
                """, connection, transaction);
            command.Parameters.AddWithValue("@k", kind);
            command.Parameters.AddWithValue("@e", entityId);
            command.Parameters.AddWithValue("@n", number);
            command.Parameters.AddWithValue("@a", action);
            command.Parameters.AddWithValue("@p", (object?)payload ?? DBNull.Value);
            command.Parameters.AddWithValue("@now", nowUtc);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }, message => new PackageServerOperationException(message), cancellationToken);

    public async Task<IReadOnlyList<PackageQueueItem>> DueAsync(DateTime nowUtc, int max, CancellationToken cancellationToken = default)
    {
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var command = new MySqlCommand("SELECT id, kind, entity_id, number, action, payload, attempts, created_utc FROM package_server_queue WHERE next_try_utc <= @now ORDER BY id LIMIT @max", connection);
        command.Parameters.AddWithValue("@now", nowUtc);
        command.Parameters.AddWithValue("@max", max);
        var result = new List<PackageQueueItem>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            result.Add(new PackageQueueItem(reader.GetInt32(0), reader.GetString(1), reader.GetInt32(2), reader.GetString(3), reader.GetString(4), reader.IsDBNull(5) ? null : (byte[])reader[5], reader.GetInt32(6),
                DateTime.SpecifyKind(reader.GetDateTime(7), DateTimeKind.Utc)));
        return result;
    }

    public Task CompleteAsync(PackageQueueItem item, CancellationToken cancellationToken = default) =>
        MariaDb.WriteAsync(configuration, async (connection, transaction) =>
        {
            await using var command = new MySqlCommand("DELETE FROM package_server_queue WHERE id=@id AND created_utc=@created", connection, transaction);
            command.Parameters.AddWithValue("@id", item.Id);
            command.Parameters.AddWithValue("@created", item.CreatedUtc);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }, message => new PackageServerOperationException(message), cancellationToken);

    public Task FailAsync(PackageQueueItem item, string error, DateTime nextTryUtc, CancellationToken cancellationToken = default) =>
        MariaDb.WriteAsync(configuration, async (connection, transaction) =>
        {
            await using var command = new MySqlCommand("UPDATE package_server_queue SET attempts=attempts+1, last_error=@e, next_try_utc=@next WHERE id=@id AND created_utc=@created", connection, transaction);
            command.Parameters.AddWithValue("@e", error.Length > 480 ? error[..480] : error);
            command.Parameters.AddWithValue("@next", nextTryUtc);
            command.Parameters.AddWithValue("@id", item.Id);
            command.Parameters.AddWithValue("@created", item.CreatedUtc);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }, message => new PackageServerOperationException(message), cancellationToken);

    public Task RemoveAsync(string kind, int entityId, CancellationToken cancellationToken = default) =>
        MariaDb.WriteAsync(configuration, async (connection, transaction) =>
        {
            await using var command = new MySqlCommand("DELETE FROM package_server_queue WHERE kind=@k AND entity_id=@e", connection, transaction);
            command.Parameters.AddWithValue("@k", kind);
            command.Parameters.AddWithValue("@e", entityId);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }, message => new PackageServerOperationException(message), cancellationToken);

    public async Task<PackageQueueStatus> StatusAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var command = new MySqlCommand("""
            SELECT COUNT(*), COALESCE(SUM(attempts > 0), 0), COALESCE((SELECT last_error FROM package_server_queue WHERE attempts > 0 ORDER BY next_try_utc DESC LIMIT 1), '') FROM package_server_queue
            """, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        return new PackageQueueStatus(Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture), Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture), reader.GetString(2));
    }
}

/// <summary>Wakes the background worker when something is queued.</summary>
public sealed class PackageSyncSignal
{
    private readonly SemaphoreSlim semaphore = new(0, 1);
    public void Wake() { try { semaphore.Release(); } catch (SemaphoreFullException) { } }
    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) => semaphore.WaitAsync(timeout, cancellationToken);
}

public sealed record PackageUploadResult(int Sent, int Skipped, int Failed, string Message);

public sealed class PackageSyncService(IPackageServerSettingsStore settingsStore, PackageServerClient client, IPackageQueueStore queue, IEnumerable<IReportPackageSource> sources,
    IAccessControl access, IAuditTrail audit, TimeProvider clock, PackageSyncSignal signal, ILogger<PackageSyncService>? logger = null) : IPackageSyncHook, IPackageUpload
{
    private IReportPackageSource Source(string kind) => sources.FirstOrDefault(item => item.Kind == kind) ?? throw new PackageServerOperationException("Tipul de pachet nu este disponibil (modulul este oprit).");

    /// <summary>How long a failed operation waits before the next try: 30 s, then doubling, at most an hour.</summary>
    public static TimeSpan Backoff(int attempts) => TimeSpan.FromSeconds(Math.Min(3600, 30 * Math.Pow(2, Math.Min(attempts, 7))));

    // ---- hooks of the services (the user who saved the item is signed in) ----

    private async Task<bool> AutoAsync(CancellationToken cancellationToken)
    {
        var settings = await settingsStore.GetAsync(cancellationToken).ConfigureAwait(false);
        return settings.IsConfigured;   // the upload of a created or changed proposal / bug report is always automatic once the server is configured
    }

    /// <summary>An item was created or changed: its package (or its removal, when it is implemented / resolved) is queued. Never throws: saving an item must not fail because of the server.</summary>
    public async Task OnChangedAsync(string kind, int id, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!await AutoAsync(cancellationToken).ConfigureAwait(false)) return;
            var source = Source(kind);
            if (await source.BuildAsync(id, cancellationToken).ConfigureAwait(false) is not { } package) return;
            await queue.UpsertAsync(kind, id, package.Number, source.RemoveFromServer(package.State) ? PackageQueueActions.Delete : PackageQueueActions.Put,
                source.RemoveFromServer(package.State) ? null : package.Zip, clock.GetUtcNow().UtcDateTime, cancellationToken).ConfigureAwait(false);
            signal.Wake();
        }
        catch (Exception exception) when (exception is not OperationCanceledException) { logger?.LogWarning("Server de pachete: {Kind} {Id} nu a putut fi pus în coadă ({Type}).", kind, id, exception.GetType().Name); }
    }

    /// <summary>One or more items were deleted: the server is reconciled with the database by the worker (the packages of this installation that no longer have an item are taken away).</summary>
    public async Task OnRemovedAsync(string kind, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!await AutoAsync(cancellationToken).ConfigureAwait(false)) return;
            await queue.UpsertAsync(kind, 0, "reconciliere", PackageQueueActions.Reconcile, null, clock.GetUtcNow().UtcDateTime, cancellationToken).ConfigureAwait(false);
            signal.Wake();
        }
        catch (Exception exception) when (exception is not OperationCanceledException) { logger?.LogWarning("Server de pachete: reconcilierea {Kind} nu a putut fi pusă în coadă ({Type}).", kind, exception.GetType().Name); }
    }

    // ---- by hand (a developer): the icon of an item, "Urcă toate", "Sincronizează acum" ----

    /// <summary>Sends the package of one item now (the upload icon). An implemented / resolved item has no package on the server: the answer says so.</summary>
    public async Task<string> UploadAsync(string kind, int id, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(PackageServerSettingsService.RunPermission, cancellationToken).ConfigureAwait(false);
        var settings = await client.RequireAsync(cancellationToken).ConfigureAwait(false);
        var source = Source(kind);
        var package = await source.BuildAsync(id, cancellationToken).ConfigureAwait(false) ?? throw new PackageServerOperationException($"{source.Label} nu mai există.");
        if (source.RemoveFromServer(package.State)) throw new PackageServerOperationException($"{package.Number} este {package.State.ToLowerInvariant()}: pachetele de acest fel nu se țin pe server.");
        var name = PackageServerRules.PackageName(settings.InstanceName, package.Number);
        await client.PutAsync(source.Folder, name, package.Zip, cancellationToken).ConfigureAwait(false);
        await queue.RemoveAsync(kind, id, cancellationToken).ConfigureAwait(false);
        await AuditRecorder.RecordActionAsync(audit, access, AuditEntities.PackageServer, AuditActions.PackageSent, id.ToString(CultureInfo.InvariantCulture), package.Number,
            $"{source.Folder}/{name}; {package.Zip.Length} B; trimis manual", "", cancellationToken).ConfigureAwait(false);
        return $"{package.Number} a fost trimis pe server ({source.Folder}/{name}).";
    }

    /// <summary>Sends the package of every item that is not implemented / resolved (the items already on the server are sent again, so the server has the current content).</summary>
    public async Task<PackageUploadResult> UploadAllAsync(string kind, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(PackageServerSettingsService.RunPermission, cancellationToken).ConfigureAwait(false);
        var settings = await client.RequireAsync(cancellationToken).ConfigureAwait(false);
        var source = Source(kind);
        int sent = 0, skipped = 0, failed = 0;
        foreach (var item in await source.ListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (source.RemoveFromServer(item.State)) { skipped++; continue; }
            try
            {
                var package = await source.BuildAsync(item.Id, cancellationToken).ConfigureAwait(false);
                if (package is null) { failed++; continue; }
                await client.PutAsync(source.Folder, PackageServerRules.PackageName(settings.InstanceName, package.Number), package.Zip, cancellationToken).ConfigureAwait(false);
                await queue.RemoveAsync(kind, item.Id, cancellationToken).ConfigureAwait(false);
                sent++;
            }
            catch (PackageServerOperationException) { failed++; if (failed >= 3 && sent == 0) break; }   // the server does not answer: stop after a few tries
        }
        await AuditRecorder.RecordActionAsync(audit, access, AuditEntities.PackageServer, AuditActions.PackageSent, "", source.Folder,
            $"{source.Folder}: trimise {sent}, sărite {skipped} (implementate / rezolvate), eșuate {failed}", "", cancellationToken).ConfigureAwait(false);
        return new PackageUploadResult(sent, skipped, failed, $"Au fost trimise {sent} pachete în „{source.Folder}”; {skipped} sărite (implementate / rezolvate); {failed} eșuate.");
    }

    /// <summary>Takes from the server the packages of this installation whose item is not there any more or is implemented / resolved. Returns how many were taken away.</summary>
    public async Task<int> ReconcileAsync(string kind, bool journal, CancellationToken cancellationToken = default)
    {
        var settings = await client.RequireAsync(cancellationToken).ConfigureAwait(false);
        var source = Source(kind);
        var items = (await source.ListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(item => item.Number, StringComparer.OrdinalIgnoreCase);
        var removed = 0;
        foreach (var package in await client.ListAsync(source.Folder, cancellationToken).ConfigureAwait(false))
        {
            if (PackageServerRules.ParseName(package.Name) is not { } parsed || !string.Equals(parsed.Instance, settings.InstanceName, StringComparison.OrdinalIgnoreCase)) continue;
            if (items.TryGetValue(parsed.Number, out var item) && !source.RemoveFromServer(item.State)) continue;
            await client.DeleteAsync(source.Folder, package.Name, cancellationToken).ConfigureAwait(false);
            removed++;
            await AuditRecorder.RecordActionAsync(audit, journal ? access : null, AuditEntities.PackageServer, AuditActions.PackageRemoved, "", parsed.Number,
                $"{source.Folder}/{package.Name}; {(item is null ? "elementul nu mai există" : "implementat / rezolvat")}", "", cancellationToken).ConfigureAwait(false);
        }
        return removed;
    }

    public async Task<PackageUploadResult> SyncNowAsync(CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(PackageServerSettingsService.RunPermission, cancellationToken).ConfigureAwait(false);
        await client.RequireAsync(cancellationToken).ConfigureAwait(false);
        var sent = await ProcessDueAsync(includeFuture: true, cancellationToken).ConfigureAwait(false);
        var removed = 0;
        foreach (var source in sources) removed += await ReconcileAsync(source.Kind, journal: true, cancellationToken).ConfigureAwait(false);
        return new PackageUploadResult(sent, 0, 0, $"Coada a fost procesată ({sent} operații); de pe server au fost scoase {removed} pachete ale elementelor implementate / rezolvate / șterse.");
    }

    public Task<PackageQueueStatus> StatusAsync(CancellationToken cancellationToken = default) => queue.StatusAsync(cancellationToken);

    // ---- the background worker ----

    /// <summary>Does the operations of the queue that are due (all of them when <paramref name="includeFuture"/>). Returns how many were done.</summary>
    public async Task<int> ProcessDueAsync(bool includeFuture = false, CancellationToken cancellationToken = default)
    {
        var settings = await settingsStore.GetAsync(cancellationToken).ConfigureAwait(false);
        if (!settings.IsConfigured) return 0;
        var now = clock.GetUtcNow().UtcDateTime;
        var done = 0;
        foreach (var item in await queue.DueAsync(includeFuture ? now.AddYears(1) : now, 50, cancellationToken).ConfigureAwait(false))
        {
            try
            {
                var source = Source(item.Kind);
                var name = PackageServerRules.PackageName(settings.InstanceName, item.Number);
                switch (item.Action)
                {
                    case PackageQueueActions.Put when item.Payload is { Length: > 0 } payload:
                        await client.PutAsync(source.Folder, name, payload, cancellationToken).ConfigureAwait(false);
                        await AuditRecorder.RecordActionAsync(audit, null, AuditEntities.PackageServer, AuditActions.PackageSent, item.EntityId.ToString(CultureInfo.InvariantCulture), item.Number,
                            $"{source.Folder}/{name}; {payload.Length} B", "", cancellationToken).ConfigureAwait(false);
                        break;
                    case PackageQueueActions.Delete:
                        await client.DeleteAsync(source.Folder, name, cancellationToken).ConfigureAwait(false);
                        await AuditRecorder.RecordActionAsync(audit, null, AuditEntities.PackageServer, AuditActions.PackageRemoved, item.EntityId.ToString(CultureInfo.InvariantCulture), item.Number,
                            $"{source.Folder}/{name}", "", cancellationToken).ConfigureAwait(false);
                        break;
                    case PackageQueueActions.Reconcile:
                        await ReconcileAsync(item.Kind, journal: false, cancellationToken).ConfigureAwait(false);
                        break;
                }
                await queue.CompleteAsync(item, cancellationToken).ConfigureAwait(false);
                done++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                await queue.FailAsync(item, exception.Message, clock.GetUtcNow().UtcDateTime + Backoff(item.Attempts), cancellationToken).ConfigureAwait(false);
            }
        }
        return done;
    }
}

/// <summary>Sends the queue to the server: every half minute and at once when something is queued; the pauses after a failure are kept by the queue itself.</summary>
public sealed class PackageSyncWorker(IServiceScopeFactory scopes, PackageSyncSignal signal, ILogger<PackageSyncWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken).ConfigureAwait(false);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<PackageSyncService>().ProcessDueAsync(false, stoppingToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogWarning("Server de pachete: procesarea cozii a eșuat ({Type}); se reîncearcă.", exception.GetType().Name);
                }
                await signal.WaitAsync(TimeSpan.FromSeconds(30), stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
    }
}
