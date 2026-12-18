using MySqlConnector;
using static BlazorStoc.Services.MariaDb;

namespace BlazorStoc.Services;

// MariaDB mode: `beneficiary_objectives` and `projects.objective_id` come from migration 91 (the repository never alters the schema). The migrator account has no data
// rights, so the projects that existed before the migration get their "General" objective from the application (EnsureDefaultsAsync, once per run, idempotent).
public sealed class MariaObjectiveRepository(
    IConfiguration configuration,
    IAccessControl? accessControl = null,
    IAuditTrail? auditTrail = null) : IObjectiveRepository
{
    internal const string Columns = "o.id, o.beneficiary_id, o.name, o.address, o.latitude, o.longitude, o.is_default, o.version";

    public async Task<IReadOnlyList<BeneficiaryObjective>> GetForBeneficiaryAsync(int beneficiaryId, CancellationToken cancellationToken = default)
    {
        if (accessControl is not null) await accessControl.EnsureAnyPermissionAsync(cancellationToken).ConfigureAwait(false);
        await EnsureDefaultsAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var command = Command(connection, null, $"SELECT {Columns} FROM beneficiary_objectives o WHERE o.beneficiary_id=@id ORDER BY o.is_default DESC, o.name, o.id", ("@id", beneficiaryId));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<BeneficiaryObjective>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) result.Add(Read(reader));
        return result;
    }

    private static volatile bool defaultsEnsured;

    /// <summary>Gives the "General" objective to every project without one (the projects of before migration 91). Cheap and harmless when nothing is left.</summary>
    internal static async Task EnsureDefaultsAsync(IConfiguration configuration, CancellationToken token)
    {
        if (defaultsEnsured) return;
        await MariaDb.WriteAsync(configuration, async (connection, transaction) =>
        {
            var key = ObjectiveRules.NameKey(ObjectiveRules.DefaultName);
            // The mandatory projects (Nomenclator -> Proiecte obligatorii) are not tied to a place: they never get an objective.
            await using (var insert = Command(connection, transaction, """
                INSERT INTO beneficiary_objectives(beneficiary_id,name,name_key,address,is_default,version)
                SELECT DISTINCT p.beneficiary_id,@name,@key,'',1,0 FROM projects p
                WHERE p.objective_id IS NULL AND p.work_point_id IS NULL AND p.mandatory_type_id IS NULL
                  AND NOT EXISTS(SELECT 1 FROM beneficiary_objectives o WHERE o.beneficiary_id=p.beneficiary_id AND o.name_key=@key)
                """, ("@name", ObjectiveRules.DefaultName), ("@key", key)))
                await insert.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            await using var link = Command(connection, transaction, """
                UPDATE projects p JOIN beneficiary_objectives o ON o.beneficiary_id=p.beneficiary_id AND o.name_key=@key
                SET p.objective_id=o.id WHERE p.objective_id IS NULL AND p.work_point_id IS NULL AND p.mandatory_type_id IS NULL
                """, ("@key", key));
            await link.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            return true;
        }, message => new ProjectOperationException(message), token).ConfigureAwait(false);
        defaultsEnsured = true;
    }

    /// <summary>The "General" objective of a beneficiary (created when it does not exist yet): for code that makes a project without a person choosing the objective.</summary>
    internal static async Task<int> EnsureGeneralAsync(MySqlConnection connection, MySqlTransaction transaction, int beneficiaryId, CancellationToken token)
    {
        var key = ObjectiveRules.NameKey(ObjectiveRules.DefaultName);
        await using (var find = Command(connection, transaction, "SELECT id FROM beneficiary_objectives WHERE beneficiary_id=@beneficiary AND name_key=@key FOR UPDATE", ("@beneficiary", beneficiaryId), ("@key", key)))
            if (await find.ExecuteScalarAsync(token).ConfigureAwait(false) is { } existing) return Convert.ToInt32(existing);
        await using var insert = Command(connection, transaction, "INSERT INTO beneficiary_objectives(beneficiary_id,name,name_key,address,is_default,version) VALUES(@beneficiary,@name,@key,'',1,0)",
            ("@beneficiary", beneficiaryId), ("@name", ObjectiveRules.DefaultName), ("@key", key));
        await insert.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        return checked((int)insert.LastInsertedId);
    }

    public async Task<BeneficiaryObjective> CreateAsync(int beneficiaryId, ObjectiveInput input, CancellationToken cancellationToken = default)
    {
        if (accessControl is not null) await accessControl.EnsureAsync("beneficiari.edit", cancellationToken).ConfigureAwait(false);
        var value = input.Validated();
        var (objective, beneficiaryName) = await WriteAsync(async (connection, transaction) =>
        {
            var beneficiaryName = await LockBeneficiaryAsync(connection, transaction, beneficiaryId, cancellationToken).ConfigureAwait(false);
            await EnsureUniqueAsync(connection, transaction, beneficiaryId, value.Name, null, cancellationToken).ConfigureAwait(false);
            await using var command = Command(connection, transaction, """
                INSERT INTO beneficiary_objectives(beneficiary_id,name,name_key,address,latitude,longitude,is_default,version)
                VALUES(@beneficiary,@name,@key,@address,@latitude,@longitude,0,0)
                """, Fields(beneficiaryId, value));
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return (Build(checked((int)command.LastInsertedId), beneficiaryId, value, false, 0), beneficiaryName);
        }, cancellationToken).ConfigureAwait(false);
        await AuditRecorder.RecordActionAsync(auditTrail, accessControl, AuditEntities.Beneficiary, AuditActions.CreateObjective, beneficiaryId.ToString(),
            ObjectiveRules.Target(beneficiaryId, beneficiaryName, objective.Name),
            AuditDetails.Changes(new AuditChange("Obiectiv adăugat", string.Empty, ObjectiveRules.Identification(objective))), string.Empty,
            cancellationToken).ConfigureAwait(false);
        return objective;
    }

    public async Task<BeneficiaryObjective> UpdateAsync(BeneficiaryObjective original, ObjectiveInput input, CancellationToken cancellationToken = default)
    {
        if (accessControl is not null) await accessControl.EnsureAsync("beneficiari.edit", cancellationToken).ConfigureAwait(false);
        var value = input.Validated();
        var (objective, beneficiaryName) = await WriteAsync(async (connection, transaction) =>
        {
            ObjectiveRules.CheckCurrent(await GetLockedAsync(connection, transaction, original.Id, cancellationToken).ConfigureAwait(false), original);
            var beneficiaryName = await LockBeneficiaryAsync(connection, transaction, original.BeneficiaryId, cancellationToken).ConfigureAwait(false);
            await EnsureUniqueAsync(connection, transaction, original.BeneficiaryId, value.Name, original.Id, cancellationToken).ConfigureAwait(false);
            var version = checked(original.Version + 1);
            // Once somebody gives the "General" objective a real name, address or position it is an ordinary objective, shown next to the project names.
            var edited = Build(original.Id, original.BeneficiaryId, value, original.IsDefault, version);
            var stillDefault = original.IsDefault && edited.Name == original.Name && edited.Address == original.Address
                && edited.Latitude == original.Latitude && edited.Longitude == original.Longitude;
            edited = edited with { IsDefault = stillDefault };
            await using var command = Command(connection, transaction, """
                UPDATE beneficiary_objectives SET name=@name,name_key=@key,address=@address,latitude=@latitude,longitude=@longitude,is_default=@default,version=@version
                WHERE id=@id AND version=@oldVersion
                """, [.. Fields(original.BeneficiaryId, value), ("@default", stillDefault ? 1 : 0), ("@version", version), ("@id", original.Id), ("@oldVersion", original.Version)]);
            if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1) throw ObjectiveRules.Changed();
            return (edited, beneficiaryName);
        }, cancellationToken).ConfigureAwait(false);
        await AuditRecorder.RecordEditAsync(auditTrail, accessControl, AuditEntities.Beneficiary, objective.BeneficiaryId.ToString(),
            ObjectiveRules.Target(objective.BeneficiaryId, beneficiaryName, objective.Name),
            ObjectiveRules.Changes(original, objective), ObjectiveRules.GeneratedEditReason, cancellationToken, AuditActions.EditObjective).ConfigureAwait(false);
        return objective;
    }

    public async Task DeleteAsync(BeneficiaryObjective original, CancellationToken cancellationToken = default)
    {
        if (accessControl is not null) await accessControl.EnsureAsync("beneficiari.edit", cancellationToken).ConfigureAwait(false);
        var beneficiaryName = await WriteAsync(async (connection, transaction) =>
        {
            ObjectiveRules.CheckCurrent(await GetLockedAsync(connection, transaction, original.Id, cancellationToken).ConfigureAwait(false), original);
            var beneficiaryName = await LockBeneficiaryAsync(connection, transaction, original.BeneficiaryId, cancellationToken).ConfigureAwait(false);
            await using (var count = Command(connection, transaction, "SELECT COUNT(*) FROM projects WHERE objective_id=@id", ("@id", original.Id)))
                if (Convert.ToInt32(await count.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)) is var projects and > 0) throw ObjectiveRules.HasProjects(projects);
            await using var command = Command(connection, transaction, "DELETE FROM beneficiary_objectives WHERE id=@id AND version=@version", ("@id", original.Id), ("@version", original.Version));
            if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1) throw ObjectiveRules.Changed();
            return beneficiaryName;
        }, cancellationToken).ConfigureAwait(false);
        await AuditRecorder.RecordActionAsync(auditTrail, accessControl, AuditEntities.Beneficiary, AuditActions.DeleteObjective, original.BeneficiaryId.ToString(),
            ObjectiveRules.Target(original.BeneficiaryId, beneficiaryName, original.Name),
            AuditDetails.Changes(new AuditChange("Obiectiv șters", ObjectiveRules.Identification(original), string.Empty)), ObjectiveRules.GeneratedDeleteReason,
            cancellationToken).ConfigureAwait(false);
    }

    private Task<T> WriteAsync<T>(Func<MySqlConnection, MySqlTransaction, Task<T>> action, CancellationToken token) =>
        MariaDb.WriteAsync(configuration, action, message => new ProjectOperationException(message), Translate, token);

    private static Exception? Translate(MySqlException exception) => exception.Number switch
    {
        1062 => new ProjectOperationException("Beneficiarul are deja un obiectiv cu această denumire."),
        _ => null
    };

    private static async Task<string> LockBeneficiaryAsync(MySqlConnection connection, MySqlTransaction transaction, int beneficiaryId, CancellationToken token)
    {
        await using var command = Command(connection, transaction, "SELECT name FROM beneficiaries WHERE id=@id FOR UPDATE", ("@id", beneficiaryId));
        return await command.ExecuteScalarAsync(token).ConfigureAwait(false) as string
            ?? throw new ProjectOperationException("Beneficiarul selectat nu mai există. Actualizează lista și alege alt beneficiar.");
    }

    private static async Task<BeneficiaryObjective?> GetLockedAsync(MySqlConnection connection, MySqlTransaction transaction, int id, CancellationToken token)
    {
        await using var command = Command(connection, transaction, $"SELECT {Columns} FROM beneficiary_objectives o WHERE o.id=@id FOR UPDATE", ("@id", id));
        await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        return await reader.ReadAsync(token).ConfigureAwait(false) ? Read(reader) : null;
    }

    private static async Task EnsureUniqueAsync(MySqlConnection connection, MySqlTransaction transaction, int beneficiaryId, string name, int? excludedId, CancellationToken token)
    {
        await using var command = Command(connection, transaction,
            "SELECT name FROM beneficiary_objectives WHERE beneficiary_id=@beneficiary AND name_key=@key AND (@id IS NULL OR id<>@id) LIMIT 1",
            ("@beneficiary", beneficiaryId), ("@key", ObjectiveRules.NameKey(name)), ("@id", excludedId is null ? DBNull.Value : excludedId.Value));
        if (await command.ExecuteScalarAsync(token).ConfigureAwait(false) is string existing) throw ObjectiveRules.DuplicateName(existing);
    }

    internal static BeneficiaryObjective Read(MySqlDataReader reader) =>
        new(checked((int)reader.GetInt64(0)), checked((int)reader.GetInt64(1)), reader.GetString(2), reader.GetString(3),
            reader.IsDBNull(4) ? null : reader.GetDecimal(4), reader.IsDBNull(5) ? null : reader.GetDecimal(5), Convert.ToInt32(reader.GetValue(6)) == 1, reader.GetInt64(7));

    private static BeneficiaryObjective Build(int id, int beneficiaryId, ObjectiveInput value, bool isDefault, long version) =>
        new(id, beneficiaryId, value.Name, value.Address, value.Latitude, value.Longitude, isDefault, version);

    private static (string, object?)[] Fields(int beneficiaryId, ObjectiveInput value) =>
    [
        ("@beneficiary", beneficiaryId), ("@name", value.Name), ("@key", ObjectiveRules.NameKey(value.Name)), ("@address", value.Address),
        ("@latitude", value.Latitude is { } latitude ? latitude : DBNull.Value), ("@longitude", value.Longitude is { } longitude ? longitude : DBNull.Value)
    ];
}
