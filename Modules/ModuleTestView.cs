using BlazorStoc.Services;
using Microsoft.Extensions.Hosting;
using MySqlConnector;

namespace BlazorStoc.Modules;

// The test view switch of a module (Setari -> Module): the administrator puts a module in test view (visible only to the developers (accounts marked as developer), Services/TestView.cs) or takes it out.
// The state is kept in module_test_view so it survives a restart; a module without a row keeps the default of its class (IModule.TestView).
public interface IModuleTestViewStore
{
    Task<IReadOnlyDictionary<string, bool>> ReadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(string moduleId, bool testView, string changedBy, DateTime changedUtc, CancellationToken cancellationToken = default);
}

public sealed class MariaModuleTestViewStore(IConfiguration configuration) : IModuleTestViewStore
{
    public async Task<IReadOnlyDictionary<string, bool>> ReadAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var command = new MySqlCommand("SELECT module_id, test_view FROM module_test_view", connection);
        var result = new Dictionary<string, bool>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) result[reader.GetString(0)] = reader.GetBoolean(1);
        return result;
    }

    public Task SaveAsync(string moduleId, bool testView, string changedBy, DateTime changedUtc, CancellationToken cancellationToken = default) =>
        MariaDb.WriteAsync(configuration, async (connection, transaction) =>
        {
            await using var command = new MySqlCommand("""
                INSERT INTO module_test_view (module_id, test_view, changed_by, changed_utc) VALUES (@id, @on, @by, @at)
                ON DUPLICATE KEY UPDATE test_view = VALUES(test_view), changed_by = VALUES(changed_by), changed_utc = VALUES(changed_utc)
                """, connection, transaction);
            command.Parameters.AddWithValue("@id", moduleId);
            command.Parameters.AddWithValue("@on", testView);
            command.Parameters.AddWithValue("@by", changedBy);
            command.Parameters.AddWithValue("@at", changedUtc);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }, message => new ModuleOperationException(message), cancellationToken);
}

/// <summary>One operation = permission, saved state, the live set (no restart) and the journal with its own exact action; if the journal fails the earlier steps are undone.</summary>
public sealed class ModuleTestViewControl(ModuleRegistry registry, IModuleTestViewStore store, IAccessControl access, IAuditTrail audit, TimeProvider clock)
{
    public async Task<bool> SetAsync(string moduleId, bool testView, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(ModuleControl.Permission, cancellationToken).ConfigureAwait(false);
        var module = registry.Snapshot().FirstOrDefault(item => item.Id == moduleId);
        if (module is null) throw new ModuleOperationException("Modulul nu există.");
        if (ModuleRegistry.Protected.Contains(moduleId)) throw new ModuleOperationException("Modulul nu poate fi trecut în test view.");
        var before = TestView.IsTestView(moduleId);
        if (before == testView) return false;
        var user = await access.GetUsernameAsync(cancellationToken).ConfigureAwait(false) ?? "necunoscut";
        await store.SaveAsync(moduleId, testView, user, clock.GetUtcNow().UtcDateTime, cancellationToken).ConfigureAwait(false);
        TestView.Mark(moduleId, testView);
        try
        {
            await AuditRecorder.RecordActionAsync(audit, access, AuditEntities.Module, testView ? AuditActions.ModuleTestViewOn : AuditActions.ModuleTestViewOff, moduleId, module.Name,
                AuditDetails.Changes(new AuditChange("Test view", before ? "Da" : "Nu", testView ? "Da" : "Nu")), "Comutator din Setări → Module", cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            TestView.Mark(moduleId, before);
            try { await store.SaveAsync(moduleId, before, user, clock.GetUtcNow().UtcDateTime, CancellationToken.None).ConfigureAwait(false); } catch (Exception) { }
            throw;
        }
        return true;
    }
}

/// <summary>At startup (and retrying while the database does not answer) applies the saved test view states over the defaults declared by the modules.</summary>
public sealed class ModuleTestViewRestorer(ModuleRegistry registry, IModuleTestViewStore store, ILogger<ModuleTestViewRestorer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
            do
            {
                try
                {
                    var saved = await store.ReadAsync(stoppingToken).ConfigureAwait(false);
                    var known = registry.Snapshot().Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
                    foreach (var (id, on) in saved) if (known.Contains(id)) TestView.Mark(id, on);
                    return;
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogWarning("Test view al modulelor: starea salvată nu a putut fi citită ({Type}); se reîncearcă.", exception.GetType().Name);
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) { }
    }
}
