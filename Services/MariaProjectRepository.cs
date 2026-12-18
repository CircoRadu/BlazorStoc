using System.Data;
using MySqlConnector;
using static BlazorStoc.Services.MariaDb;

namespace BlazorStoc.Services;

// Subtask 2.x (Task 2): rewritten against the REAL, already-populated MariaDB schema
// (Livrare-DDL-MariaDB\schema-mariadb.sql) - tables `projects` (id,beneficiary_id,name,normalized_name,
// observations,version,created_utc,updated_utc), `project_observations`
// (id,project_id,name,content,author,version,created_utc,updated_utc), `project_observation_files`. The legacy
// `project`/`project_observation`/`project_observation_file` tables created lazily by the old MariaDB module are
// gone; no CREATE/ALTER is ever issued here (the runtime account `blazorstoc_dev` has only
// SELECT/INSERT/UPDATE/DELETE). Every "_utc" column is TEXT, never a native DATETIME - read/write it exclusively
// through MariaTimeText (see that file for why).
//
// NOTE: the real `projects` table has a foreign key to `beneficiaries` (id,name,...). `MariaBeneficiaryRepository`
// was converted to the same real `beneficiaries` table in this same cycle (Task 2 subtask 2.3), so the beneficiary
// lookups here agree with it.
public sealed class MariaProjectRepository(IConfiguration configuration, IWebHostEnvironment environment,
    IAccessControl? accessControl = null, IAuditTrail? auditTrail = null, IArchiveService? archiveService = null,
    IProjectFileStore? fileStore = null) : IProjectRepository
{
    private readonly IArchiveService archiver = archiveService ?? new ArchiveService(accessControl);
    private readonly IProjectFileStore files = fileStore ?? new MariaProjectFileStore(environment, configuration, accessControl, archiveService);
    private readonly string rootPath = MariaProjectFileStore.RootPath(environment, configuration);
    private readonly string archivePath = MariaProjectFileStore.ArchivePath(environment, configuration);

    public async Task<IReadOnlyList<Project>> GetForBeneficiaryAsync(int beneficiaryId, CancellationToken cancellationToken = default)
    {
        if (accessControl is not null) await accessControl.EnsureAnyPermissionAsync(cancellationToken).ConfigureAwait(false);
        await MariaObjectiveRepository.EnsureDefaultsAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var command = Command(connection, null, """
            SELECT p.id,p.beneficiary_id,p.name,p.observations,p.version,p.created_utc,p.updated_utc,
                COALESCE(p.objective_id,0),COALESCE(o.name,''),COALESCE(o.is_default,0),p.mandatory_type_id IS NOT NULL,COALESCE(p.work_point_id,0),COALESCE(w.name,'')
            FROM projects p LEFT JOIN beneficiary_objectives o ON o.id=p.objective_id LEFT JOIN beneficiary_work_points w ON w.id=p.work_point_id
            WHERE p.beneficiary_id=@beneficiary ORDER BY p.name,p.id
            """, ("@beneficiary", beneficiaryId));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<Project>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) result.Add(Read(reader));
        return result;
    }

    // A project made by a mandatory type of Nomenclator -> Proiecte obligatorii: its name stays and it is not deleted on its own.
    internal static async Task<bool> IsMandatoryAsync(MySqlConnection connection, MySqlTransaction? transaction, int projectId, CancellationToken token)
    {
        await using var command = Command(connection, transaction, "SELECT EXISTS(SELECT 1 FROM projects WHERE id=@id AND mandatory_type_id IS NOT NULL)", ("@id", projectId));
        return Convert.ToBoolean(await command.ExecuteScalarAsync(token).ConfigureAwait(false));
    }

    public async Task<Project?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        if (accessControl is not null) await accessControl.EnsureAnyPermissionAsync(cancellationToken).ConfigureAwait(false);
        await MariaObjectiveRepository.EnsureDefaultsAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        return await GetAsync(connection, null, id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Project> CreateAsync(ProjectInput input, CancellationToken cancellationToken = default)
    {
        if (accessControl is not null) await accessControl.EnsureAsync("beneficiari.edit", cancellationToken).ConfigureAwait(false);
        var value = input.Validated();
        var nowUtc = MariaTimeText.Now(); // A15 fix: match Format/Parse precision so CheckCurrent equality survives a round trip
        try
        {
            var (project, beneficiaryName, objectiveName) = await WriteAsync(async (connection, transaction) =>
            {
                var beneficiaryName = await GetBeneficiaryNameAsync(connection, transaction, value.BeneficiaryId, cancellationToken).ConfigureAwait(false);
                ProjectRules.CheckBeneficiaryExists(beneficiaryName is null ? null : new Beneficiary(value.BeneficiaryId, beneficiaryName, ""));
                // The project is linked to an objective OR to an existing work point of the beneficiary (never both).
                var onWorkPoint = value.WorkPointId > 0;
                var objectiveId = onWorkPoint ? 0 : value.ObjectiveId > 0 ? value.ObjectiveId
                    : await MariaObjectiveRepository.EnsureGeneralAsync(connection, transaction, value.BeneficiaryId, cancellationToken).ConfigureAwait(false);
                var objective = onWorkPoint ? (Id: 0, Name: "", IsDefault: false)
                    : await LockObjectiveAsync(connection, transaction, objectiveId, value.BeneficiaryId, cancellationToken).ConfigureAwait(false);
                var workPointName = onWorkPoint ? await LockWorkPointAsync(connection, transaction, value.WorkPointId, value.BeneficiaryId, cancellationToken).ConfigureAwait(false) : "";
                if (objective.IsDefault && !value.UseGeneralObjective) throw new ProjectOperationException(ObjectiveRules.GeneralNotChoosableMessage);
                if (onWorkPoint) await EnsureUniqueNameOnWorkPointAsync(connection, transaction, value.WorkPointId, value.Name, null, workPointName, cancellationToken).ConfigureAwait(false);
                else await EnsureUniqueNameAsync(connection, transaction, objectiveId, value.Name, null, objective.Name, cancellationToken).ConfigureAwait(false);
                await using var command = Command(connection, transaction, """
                    INSERT INTO projects(beneficiary_id,objective_id,work_point_id,name,normalized_name,observations,version,created_utc,updated_utc)
                    VALUES(@beneficiary,@objective,@workPoint,@name,@normalized,@observations,0,@created,@updated)
                    """, ("@beneficiary", value.BeneficiaryId), ("@objective", onWorkPoint ? DBNull.Value : objectiveId), ("@workPoint", onWorkPoint ? value.WorkPointId : DBNull.Value), ("@name", value.Name),
                    ("@normalized", ProjectRules.NormalizedName(value.Name)), ("@observations", value.Observations),
                    ("@created", MariaTimeText.Format(nowUtc)), ("@updated", MariaTimeText.Format(nowUtc)));
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                return (ProjectRules.Create(checked((int)command.LastInsertedId), value, nowUtc) with { ObjectiveId = objectiveId, ObjectiveName = objective.Name, ObjectiveIsDefault = objective.IsDefault, WorkPointId = onWorkPoint ? value.WorkPointId : 0, WorkPointName = workPointName }, beneficiaryName!, onWorkPoint ? workPointName : objective.Name);
            }, cancellationToken).ConfigureAwait(false);
            await AuditRecorder.RecordCreateAsync(auditTrail, accessControl, AuditEntities.Project, project.Id.ToString(), project.Name,
                AuditDetails.Identification(("Denumire", project.Name), ("Beneficiar", beneficiaryName), (project.WorkPointId > 0 ? "Punct de lucru" : "Obiectiv", objectiveName), ("Observații", project.Observations)),
                cancellationToken).ConfigureAwait(false);
            return project;
        }
        catch (MySqlException exception) when (IsProjectNameConflict(exception))
        {
            throw new ProjectOperationException(ProjectRules.ConcurrentDuplicateMessage);
        }
    }

    public async Task<Project> UpdateAsync(Project original, ProjectInput input, CancellationToken cancellationToken = default)
    {
        if (accessControl is not null) await accessControl.EnsureAsync("beneficiari.edit", cancellationToken).ConfigureAwait(false);
        var value = input.Validated(true);
        var nowUtc = MariaTimeText.Now(); // A15 fix: match Format/Parse precision so CheckCurrent equality survives a round trip
        Project updated;
        string objectiveBefore = "", objectiveAfter = "";
        var toWorkPoint = false;
        try
        {
            updated = await WriteAsync(async (connection, transaction) =>
            {
                var current = await GetLockedAsync(connection, transaction, original.Id, cancellationToken).ConfigureAwait(false);
                ProjectRules.CheckCurrent(current, original);
                if (value.Name != current.Name && await IsMandatoryAsync(connection, transaction, original.Id, cancellationToken).ConfigureAwait(false))
                    throw new ProjectOperationException(BeneficiaryProjectTypeRules.MandatoryProjectMessage);
                ProjectRules.CheckBeneficiaryUnchanged(original, value.BeneficiaryId);
                var beneficiaryName = await GetBeneficiaryNameAsync(connection, transaction, value.BeneficiaryId, cancellationToken).ConfigureAwait(false);
                ProjectRules.CheckBeneficiaryExists(beneficiaryName is null ? null : new Beneficiary(value.BeneficiaryId, beneficiaryName, ""));
                // A mandatory project has no objective (and keeps none); any other project is always on an objective of its beneficiary.
                var mandatory = await IsMandatoryAsync(connection, transaction, original.Id, cancellationToken).ConfigureAwait(false);
                (int Id, string Name, bool IsDefault) objective = (0, "", false);
                var workPointName = "";
                if (!mandatory && value.WorkPointId > 0)
                {
                    toWorkPoint = true;
                    workPointName = await LockWorkPointAsync(connection, transaction, value.WorkPointId, value.BeneficiaryId, cancellationToken).ConfigureAwait(false);
                    objectiveAfter = $"Punct de lucru: {workPointName}";
                    objectiveBefore = original.WorkPointId > 0 ? $"Punct de lucru: {(original.WorkPointId == value.WorkPointId ? workPointName : original.WorkPointName)}"
                        : original.ObjectiveName.Length > 0 ? $"Obiectiv: {original.ObjectiveName}" : "";
                    await EnsureUniqueNameOnWorkPointAsync(connection, transaction, value.WorkPointId, value.Name, original.Id, workPointName, cancellationToken).ConfigureAwait(false);
                }
                else if (!mandatory)
                {
                    objective = await LockObjectiveAsync(connection, transaction, value.ObjectiveId, value.BeneficiaryId, cancellationToken).ConfigureAwait(false);
                    if (objective.IsDefault && original.ObjectiveId != objective.Id) throw new ProjectOperationException(ObjectiveRules.GeneralNotChoosableMessage);
                    objectiveAfter = original.WorkPointId > 0 ? $"Obiectiv: {objective.Name}" : objective.Name;
                    objectiveBefore = original.WorkPointId > 0 ? $"Punct de lucru: {original.WorkPointName}"
                        : original.ObjectiveId == objective.Id ? objective.Name
                        : original.ObjectiveName.Length > 0 ? original.ObjectiveName : original.ObjectiveId > 0 ? "" : ObjectiveRules.DefaultName;
                    await EnsureUniqueNameAsync(connection, transaction, value.ObjectiveId, value.Name, original.Id, objective.Name, cancellationToken).ConfigureAwait(false);
                }
                var updated = ProjectRules.Edited(original, value, nowUtc) with { ObjectiveName = objective.Name, ObjectiveIsDefault = objective.IsDefault, WorkPointName = workPointName };
                await using var command = Command(connection, transaction, """
                    UPDATE projects SET beneficiary_id=@beneficiary,objective_id=@objective,work_point_id=@workPoint,name=@name,normalized_name=@normalized,
                        observations=@observations,version=@version,updated_utc=@updated
                    WHERE id=@id AND version=@oldVersion
                    """, ("@beneficiary", value.BeneficiaryId), ("@objective", mandatory || toWorkPoint ? DBNull.Value : value.ObjectiveId), ("@workPoint", mandatory || !toWorkPoint ? DBNull.Value : value.WorkPointId), ("@name", value.Name),
                    ("@normalized", ProjectRules.NormalizedName(value.Name)), ("@observations", value.Observations),
                    ("@version", updated.Version), ("@updated", MariaTimeText.Format(nowUtc)),
                    ("@id", original.Id), ("@oldVersion", original.Version));
                if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1)
                    throw new ProjectOperationException("Proiectul s-a schimbat între timp. Actualizează pagina.");
                return updated;
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (MySqlException exception) when (IsProjectNameConflict(exception))
        {
            throw new ProjectOperationException(ProjectRules.ConcurrentDuplicateMessage);
        }
        // A move to another objective is its own named operation in the journal; the rest of the edit (if any) is recorded as an ordinary edit.
        var moved = original.ObjectiveId != updated.ObjectiveId || original.WorkPointId != updated.WorkPointId;
        if (moved)
            await AuditRecorder.RecordEditAsync(auditTrail, accessControl, AuditEntities.Project, updated.Id.ToString(), updated.Name,
                [new(toWorkPoint ? "Punct de lucru" : "Obiectiv", objectiveBefore, objectiveAfter)],
                value.Reason.Length > 0 ? value.Reason : toWorkPoint ? ObjectiveRules.GeneratedProjectWorkPointReason : ObjectiveRules.GeneratedProjectMoveReason,
                cancellationToken, toWorkPoint ? AuditActions.ChangeProjectWorkPoint : AuditActions.ChangeProjectObjective).ConfigureAwait(false);
        if (!moved || original.Name != updated.Name || original.Observations != updated.Observations)
            await AuditRecorder.RecordEditAsync(auditTrail, accessControl, AuditEntities.Project, updated.Id.ToString(), updated.Name,
                [new("Denumire", original.Name, updated.Name),
                 new("Beneficiar", original.BeneficiaryId.ToString(), updated.BeneficiaryId.ToString()),
                 new("Observații", original.Observations, updated.Observations)],
                value.Reason, cancellationToken).ConfigureAwait(false);
        return updated;
    }

    public async Task DeleteAsync(Project original, string reason, CancellationToken cancellationToken = default)
    {
        if (accessControl is not null) await accessControl.EnsureAsync("beneficiari.edit", cancellationToken).ConfigureAwait(false);
        var motif = ChangeReasonRules.Normalize(reason);
        if (ChangeReasonRules.ValidationError(motif) is { } reasonError) throw new ProjectOperationException(reasonError);
        await using (var check = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false))
            if (await IsMandatoryAsync(check, null, original.Id, cancellationToken).ConfigureAwait(false))
                throw new ProjectOperationException(BeneficiaryProjectTypeRules.MandatoryProjectMessage);
        var observations = await GetObservationsAsync(original.Id, cancellationToken).ConfigureAwait(false);
        var allFiles = new List<ProjectObservationFile>();
        foreach (var observation in observations)
            allFiles.AddRange(await files.GetFilesAsync(observation.Id, cancellationToken).ConfigureAwait(false));
        string beneficiaryName;
        await using (var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false))
        {
            beneficiaryName = await GetBeneficiaryNameAsync(connection, null, original.BeneficiaryId, cancellationToken).ConfigureAwait(false) ?? "";
        }

        await archiver.ExecuteAsync(ArchiveRequests.Project(original, beneficiaryName, observations, allFiles, motif),
            async (operation, token) =>
        {
            var prepared = await PreparedFilesAsync(allFiles, operation, token).ConfigureAwait(false);
            try
            {
                await WriteAsync(async (connection, transaction) =>
                {
                    var current = await GetLockedAsync(connection, transaction, original.Id, token).ConfigureAwait(false);
                    ProjectRules.CheckCurrent(current, original);
                    await using (var stock = Command(connection, transaction,
                        "SELECT EXISTS(SELECT 1 FROM stock_movements WHERE project_id=@id)", ("@id", original.Id)))
                        if (Convert.ToBoolean(await stock.ExecuteScalarAsync(token).ConfigureAwait(false)))
                            throw new ProjectOperationException("Proiectul are mișcări de stoc asociate și nu poate fi șters. Istoricul trebuie păstrat.");
                    await MariaArchivePersistence.InsertAsync(connection, transaction, operation, prepared, token).ConfigureAwait(false);
                    await using (var deleteFiles = Command(connection, transaction,
                        "DELETE FROM project_observation_files WHERE observation_id IN (SELECT id FROM project_observations WHERE project_id=@id)",
                        ("@id", original.Id)))
                        await deleteFiles.ExecuteNonQueryAsync(token).ConfigureAwait(false);
                    await using (var deleteObservations = Command(connection, transaction,
                        "DELETE FROM project_observations WHERE project_id=@id", ("@id", original.Id)))
                        await deleteObservations.ExecuteNonQueryAsync(token).ConfigureAwait(false);
                    await using var deleteProject = Command(connection, transaction,
                        "DELETE FROM projects WHERE id=@id AND version=@version", ("@id", original.Id), ("@version", original.Version));
                    if (await deleteProject.ExecuteNonQueryAsync(token).ConfigureAwait(false) != 1)
                        throw new ProjectOperationException("Proiectul s-a schimbat între timp. Actualizează pagina.");
                    await MariaArchivePersistence.InsertAuditAsync(connection, transaction, operation, token).ConfigureAwait(false);
                    return true;
                }, token).ConfigureAwait(false);
                foreach (var file in prepared)
                    await ArchiveFileSafety.CompleteAsync(rootPath, archivePath, file, token).ConfigureAwait(false);
            }
            catch
            {
                foreach (var file in prepared) ArchiveFileSafety.Rollback(archivePath, file);
                throw;
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ProjectObservation>> GetObservationsAsync(int projectId, CancellationToken cancellationToken = default)
    {
        if (accessControl is not null) await accessControl.EnsureAnyPermissionAsync(cancellationToken).ConfigureAwait(false);
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var command = Command(connection, null, """
            SELECT id,project_id,name,content,author,version,created_utc,updated_utc
            FROM project_observations WHERE project_id=@project ORDER BY created_utc DESC,id DESC
            """, ("@project", projectId));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<ProjectObservation>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) result.Add(ReadObservation(reader));
        return result;
    }

    public async Task<ProjectObservation?> GetObservationAsync(int id, CancellationToken cancellationToken = default)
    {
        if (accessControl is not null) await accessControl.EnsureAnyPermissionAsync(cancellationToken).ConfigureAwait(false);
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        return await GetObservationAsync(connection, null, id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ProjectObservation> CreateObservationAsync(int projectId, ProjectObservationInput input, string author,
        CancellationToken cancellationToken = default)
    {
        if (accessControl is not null) await accessControl.EnsureAsync("beneficiari.edit", cancellationToken).ConfigureAwait(false);
        var value = input.Validated();
        var nowUtc = MariaTimeText.Now(); // A15 fix: match Format/Parse precision so CheckCurrent equality survives a round trip
        var (observation, projectName) = await WriteAsync(async (connection, transaction) =>
        {
            var projectName = await GetProjectNameAsync(connection, transaction, projectId, cancellationToken).ConfigureAwait(false)
                ?? throw new ProjectOperationException("Proiectul nu mai există.");
            await using var command = Command(connection, transaction, """
                INSERT INTO project_observations(project_id,name,content,author,version,created_utc,updated_utc)
                VALUES(@project,@name,@content,@author,0,@created,@updated)
                """, ("@project", projectId), ("@name", value.Name), ("@content", value.Content), ("@author", author),
                ("@created", MariaTimeText.Format(nowUtc)), ("@updated", MariaTimeText.Format(nowUtc)));
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return (ProjectRules.CreateObservation(checked((int)command.LastInsertedId), projectId, value, author, nowUtc), projectName);
        }, cancellationToken).ConfigureAwait(false);
        await AuditRecorder.RecordCreateAsync(auditTrail, accessControl, AuditEntities.ProjectObservation, observation.Id.ToString(),
            observation.Name, AuditDetails.Identification(("Denumire", observation.Name), ("Proiect", projectName), ("Autor", observation.Author)),
            cancellationToken).ConfigureAwait(false);
        return observation;
    }

    public async Task<ProjectObservation> UpdateObservationAsync(ProjectObservation original, ProjectObservationInput input,
        CancellationToken cancellationToken = default)
    {
        if (accessControl is not null) await accessControl.EnsureAsync("beneficiari.edit", cancellationToken).ConfigureAwait(false);
        var value = input.Validated(true);
        var nowUtc = MariaTimeText.Now(); // A15 fix: match Format/Parse precision so CheckCurrent equality survives a round trip
        var updated = await WriteAsync(async (connection, transaction) =>
        {
            var current = await GetObservationLockedAsync(connection, transaction, original.Id, cancellationToken).ConfigureAwait(false);
            ProjectRules.CheckCurrent(current, original);
            var updated = ProjectRules.EditedObservation(original, value, nowUtc);
            await using var command = Command(connection, transaction, """
                UPDATE project_observations SET name=@name,content=@content,version=@version,updated_utc=@updated
                WHERE id=@id AND version=@oldVersion
                """, ("@name", value.Name), ("@content", value.Content), ("@version", updated.Version),
                ("@updated", MariaTimeText.Format(nowUtc)), ("@id", original.Id), ("@oldVersion", original.Version));
            if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1)
                throw new ProjectOperationException("Observația s-a schimbat între timp. Actualizează pagina.");
            return updated;
        }, cancellationToken).ConfigureAwait(false);
        await AuditRecorder.RecordEditAsync(auditTrail, accessControl, AuditEntities.ProjectObservation, updated.Id.ToString(), updated.Name,
            [new("Denumire", original.Name, updated.Name), new("Conținut", original.Content, updated.Content)],
            value.Reason, cancellationToken).ConfigureAwait(false);
        return updated;
    }

    public async Task DeleteObservationAsync(ProjectObservation original, string reason, CancellationToken cancellationToken = default)
    {
        if (accessControl is not null) await accessControl.EnsureAsync("beneficiari.edit", cancellationToken).ConfigureAwait(false);
        var motif = ChangeReasonRules.Normalize(reason);
        if (ChangeReasonRules.ValidationError(motif) is { } reasonError) throw new ProjectOperationException(reasonError);
        var observationFiles = await files.GetFilesAsync(original.Id, cancellationToken).ConfigureAwait(false);
        string? projectName;
        await using (var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false))
        {
            projectName = await GetProjectNameAsync(connection, null, original.ProjectId, cancellationToken).ConfigureAwait(false);
        }

        await archiver.ExecuteAsync(ArchiveRequests.ProjectObservation(original, projectName ?? "", observationFiles, motif),
            async (operation, token) =>
        {
            var prepared = await PreparedFilesAsync(observationFiles, operation, token).ConfigureAwait(false);
            try
            {
                await WriteAsync(async (connection, transaction) =>
                {
                    var current = await GetObservationLockedAsync(connection, transaction, original.Id, token).ConfigureAwait(false);
                    ProjectRules.CheckCurrent(current, original);
                    await MariaArchivePersistence.InsertAsync(connection, transaction, operation, prepared, token).ConfigureAwait(false);
                    await using (var deleteFiles = Command(connection, transaction,
                        "DELETE FROM project_observation_files WHERE observation_id=@id", ("@id", original.Id)))
                        await deleteFiles.ExecuteNonQueryAsync(token).ConfigureAwait(false);
                    await using var delete = Command(connection, transaction,
                        "DELETE FROM project_observations WHERE id=@id AND version=@version", ("@id", original.Id), ("@version", original.Version));
                    if (await delete.ExecuteNonQueryAsync(token).ConfigureAwait(false) != 1)
                        throw new ProjectOperationException("Observația s-a schimbat între timp. Actualizează pagina.");
                    await MariaArchivePersistence.InsertAuditAsync(connection, transaction, operation, token).ConfigureAwait(false);
                    return true;
                }, token).ConfigureAwait(false);
                foreach (var file in prepared)
                    await ArchiveFileSafety.CompleteAsync(rootPath, archivePath, file, token).ConfigureAwait(false);
            }
            catch
            {
                foreach (var file in prepared) ArchiveFileSafety.Rollback(archivePath, file);
                throw;
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<ArchiveFileRecord>> PreparedFilesAsync(IEnumerable<ProjectObservationFile> observationFiles,
        ArchiveOperation operation, CancellationToken token)
    {
        var prepared = new List<ArchiveFileRecord>();
        foreach (var file in observationFiles)
            prepared.Add(await ArchiveFileSafety.PrepareAsync(rootPath, archivePath, file.StoredName, operation,
                AuditEntities.ProjectObservationFile, file.Id.ToString(), file.ContentType, file.OriginalName,
                file.SizeBytes, token).ConfigureAwait(false));
        return prepared;
    }

    private Task<T> WriteAsync<T>(Func<MySqlConnection, MySqlTransaction, Task<T>> action, CancellationToken token) =>
        MariaDb.WriteAsync(configuration, action, message => new ProjectOperationException(message), token);

    private static async Task<Project?> GetAsync(MySqlConnection connection, MySqlTransaction? transaction, int id, CancellationToken token)
    {
        await using var command = Command(connection, transaction,
            """
            SELECT p.id,p.beneficiary_id,p.name,p.observations,p.version,p.created_utc,p.updated_utc,COALESCE(p.objective_id,0),COALESCE(o.name,''),COALESCE(o.is_default,0),p.mandatory_type_id IS NOT NULL,COALESCE(p.work_point_id,0),COALESCE(w.name,'')
            FROM projects p LEFT JOIN beneficiary_objectives o ON o.id=p.objective_id LEFT JOIN beneficiary_work_points w ON w.id=p.work_point_id WHERE p.id=@id
            """, ("@id", id));
        await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        return await reader.ReadAsync(token).ConfigureAwait(false) ? Read(reader) : null;
    }

    private static async Task<Project?> GetLockedAsync(MySqlConnection connection, MySqlTransaction transaction, int id, CancellationToken token)
    {
        await using var command = Command(connection, transaction,
            "SELECT id,beneficiary_id,name,observations,version,created_utc,updated_utc,COALESCE(objective_id,0),'',0,mandatory_type_id IS NOT NULL,COALESCE(work_point_id,0),'' FROM projects WHERE id=@id FOR UPDATE",
            ("@id", id));
        await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        return await reader.ReadAsync(token).ConfigureAwait(false) ? Read(reader) : null;
    }

    private static async Task<ProjectObservation?> GetObservationAsync(MySqlConnection connection, MySqlTransaction? transaction, int id, CancellationToken token)
    {
        await using var command = Command(connection, transaction,
            "SELECT id,project_id,name,content,author,version,created_utc,updated_utc FROM project_observations WHERE id=@id",
            ("@id", id));
        await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        return await reader.ReadAsync(token).ConfigureAwait(false) ? ReadObservation(reader) : null;
    }

    private static async Task<ProjectObservation?> GetObservationLockedAsync(MySqlConnection connection, MySqlTransaction transaction, int id, CancellationToken token)
    {
        await using var command = Command(connection, transaction,
            "SELECT id,project_id,name,content,author,version,created_utc,updated_utc FROM project_observations WHERE id=@id FOR UPDATE",
            ("@id", id));
        await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        return await reader.ReadAsync(token).ConfigureAwait(false) ? ReadObservation(reader) : null;
    }

    // `projects.beneficiary_id` references the real `beneficiaries` table (id,name,...) - see the class-level note.
    private static async Task<string?> GetBeneficiaryNameAsync(MySqlConnection connection, MySqlTransaction? transaction, int beneficiaryId, CancellationToken token)
    {
        await using var command = Command(connection, transaction,
            "SELECT name FROM beneficiaries WHERE id=@id", ("@id", beneficiaryId));
        return await command.ExecuteScalarAsync(token).ConfigureAwait(false) as string;
    }

    private static async Task<string?> GetProjectNameAsync(MySqlConnection connection, MySqlTransaction? transaction, int projectId, CancellationToken token)
    {
        await using var command = Command(connection, transaction, "SELECT name FROM projects WHERE id=@id", ("@id", projectId));
        return await command.ExecuteScalarAsync(token).ConfigureAwait(false) as string;
    }

    // The name of a project is unique inside its objective (PROP-0074).
    private static async Task EnsureUniqueNameAsync(MySqlConnection connection, MySqlTransaction transaction, int objectiveId,
        string name, int? excludedId, string objectiveName, CancellationToken token)
    {
        await using var command = Command(connection, transaction, """
            SELECT name FROM projects WHERE objective_id=@objective AND normalized_name=@normalized
                AND (@id IS NULL OR id<>@id) LIMIT 1 FOR UPDATE
            """, ("@objective", objectiveId), ("@normalized", ProjectRules.NormalizedName(name)),
            ("@id", excludedId is null ? DBNull.Value : excludedId.Value));
        if (await command.ExecuteScalarAsync(token).ConfigureAwait(false) is string existingName)
            throw new ProjectOperationException(ProjectRules.DuplicateInObjectiveMessage(existingName, objectiveName));
    }

    /// <summary>The number of projects linked to a work point (a work point with projects cannot be deleted).</summary>
    internal static async Task<int> CountForWorkPointAsync(MySqlConnection connection, MySqlTransaction? transaction, int workPointId, CancellationToken token)
    {
        await using var command = Command(connection, transaction, "SELECT COUNT(*) FROM projects WHERE work_point_id=@id", ("@id", workPointId));
        return Convert.ToInt32(await command.ExecuteScalarAsync(token).ConfigureAwait(false));
    }

    // The name of a project is unique inside its work point as it is inside its objective.
    private static async Task EnsureUniqueNameOnWorkPointAsync(MySqlConnection connection, MySqlTransaction transaction, int workPointId,
        string name, int? excludedId, string workPointName, CancellationToken token)
    {
        await using var command = Command(connection, transaction, """
            SELECT name FROM projects WHERE work_point_id=@workPoint AND normalized_name=@normalized
                AND (@id IS NULL OR id<>@id) LIMIT 1 FOR UPDATE
            """, ("@workPoint", workPointId), ("@normalized", ProjectRules.NormalizedName(name)),
            ("@id", excludedId is null ? DBNull.Value : excludedId.Value));
        if (await command.ExecuteScalarAsync(token).ConfigureAwait(false) is string existingName)
            throw new ProjectOperationException(ProjectRules.DuplicateInWorkPointMessage(existingName, workPointName));
    }

    // The work point must exist and belong to the beneficiary of the project (it is only chosen, never created here); returns its name.
    private static async Task<string> LockWorkPointAsync(MySqlConnection connection, MySqlTransaction transaction,
        int workPointId, int beneficiaryId, CancellationToken token)
    {
        await using var command = Command(connection, transaction,
            "SELECT beneficiary_id,name FROM beneficiary_work_points WHERE id=@id FOR UPDATE", ("@id", workPointId));
        await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        if (!await reader.ReadAsync(token).ConfigureAwait(false)) throw new ProjectOperationException(ObjectiveRules.WorkPointMissingMessage);
        if (reader.GetInt64(0) != beneficiaryId) throw new ProjectOperationException(ObjectiveRules.WorkPointWrongBeneficiaryMessage);
        return reader.GetString(1);
    }

    // The objective must exist and belong to the beneficiary of the project.
    private static async Task<(int Id, string Name, bool IsDefault)> LockObjectiveAsync(MySqlConnection connection, MySqlTransaction transaction,
        int objectiveId, int beneficiaryId, CancellationToken token)
    {
        await using var command = Command(connection, transaction,
            "SELECT beneficiary_id,name,is_default FROM beneficiary_objectives WHERE id=@id FOR UPDATE", ("@id", objectiveId));
        await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        if (!await reader.ReadAsync(token).ConfigureAwait(false))
            throw new ProjectOperationException("Obiectivul ales nu mai există. Actualizează pagina și alege alt obiectiv.");
        if (reader.GetInt64(0) != beneficiaryId) throw ObjectiveRules.WrongBeneficiary();
        return (objectiveId, reader.GetString(1), Convert.ToInt32(reader.GetValue(2)) == 1);
    }

    private static Project Read(MySqlDataReader reader) => new(reader.GetInt32(0), reader.GetInt32(1), reader.GetString(2),
        reader.GetString(3), reader.GetInt64(4), MariaTimeText.Parse(reader.GetString(5)), MariaTimeText.Parse(reader.GetString(6)))
    {
        ObjectiveId = Convert.ToInt32(reader.GetValue(7)), ObjectiveName = reader.GetString(8), ObjectiveIsDefault = Convert.ToInt32(reader.GetValue(9)) == 1,
        IsMandatory = Convert.ToInt32(reader.GetValue(10)) == 1,
        WorkPointId = Convert.ToInt32(reader.GetValue(11)), WorkPointName = reader.GetString(12)
    };

    private static ProjectObservation ReadObservation(MySqlDataReader reader) => new(reader.GetInt32(0), reader.GetInt32(1),
        reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetInt64(5),
        MariaTimeText.Parse(reader.GetString(6)), MariaTimeText.Parse(reader.GetString(7)));

    // The pre-check in EnsureUniqueNameAsync (locking read inside the same SERIALIZABLE transaction) should make
    // this unreachable in practice, but a concurrent insert racing the lock acquisition still hits
    // uq_projects_objective_name(objective_id,normalized_name); translate it to the same Romanian message Sqlite uses.
    private static bool IsProjectNameConflict(MySqlException exception) =>
        exception.ErrorCode == MySqlErrorCode.DuplicateKeyEntry &&
        exception.Message.Contains("projects", StringComparison.OrdinalIgnoreCase);

}
