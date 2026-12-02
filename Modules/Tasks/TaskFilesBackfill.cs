using MySqlConnector;
using BlazorStoc.Services;
using BlazorStoc.Startup;
using static BlazorStoc.Services.MariaDb;

namespace BlazorStoc.Modules.Tasks;

// PROP-0055, once: the files attached to tasks BEFORE they were also copied to "Fișiere beneficiar" get their copy there (a free file of the beneficiary sharing the file on disk with
// the task file, so it stays when the task is deleted). It runs with the account of the application (the account of the schema migrations has no right to write data, so this cannot
// be a migration) and writes a marker file when it is done, so a copy the user later deletes from the beneficiary is never made again. A file the beneficiary already has (same
// content) and a beneficiary that already has the maximum of free files are skipped.
public sealed class TaskFilesBackfill(IConfiguration configuration, ILogger<TaskFilesBackfill> logger) : BackgroundService
{
    public const string Sql = """
        INSERT IGNORE INTO entity_files (owner_kind, owner_id, relative_path, original_name, content_type, byte_length, sha256, uploaded_by, uploaded_utc)
        SELECT 'beneficiary', t.beneficiary_id, f.relative_path, f.original_name, f.content_type, f.byte_length, f.sha256, f.uploaded_by, f.uploaded_utc
        FROM entity_files f JOIN beneficiary_tasks t ON t.id = f.owner_id
        WHERE f.owner_kind = 'task'
          AND (SELECT COUNT(*) FROM entity_files b WHERE b.owner_kind = 'beneficiary' AND b.owner_id = t.beneficiary_id) < 20
        """;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var marker = AppDataRoot.Combine(configuration, "task-files-backfill.done");
        for (var attempt = 0; attempt < 5 && !File.Exists(marker) && !stoppingToken.IsCancellationRequested; attempt++)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt == 0 ? 20 : 120), stoppingToken).ConfigureAwait(false);
                if (!MariaDatabaseGuard.IsAllowedDatabase(configuration)) return;
                int copied;
                await using (var connection = await OpenAsync(configuration, stoppingToken).ConfigureAwait(false))
                await using (var command = new MySqlCommand(Sql, connection)) copied = await command.ExecuteNonQueryAsync(stoppingToken).ConfigureAwait(false);
                Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
                await File.WriteAllTextAsync(marker, DateTime.Now.ToString("dd.MM.yyyy HH:mm") + " · " + copied + " fișiere copiate", stoppingToken).ConfigureAwait(false);
                logger.LogInformation("The files of the existing tasks were copied among the files of the beneficiaries ({Count}).", copied);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception exception) { logger.LogWarning("The copy of the files of the existing tasks could not be done yet ({ErrorType}).", exception.GetType().Name); }
        }
    }
}
