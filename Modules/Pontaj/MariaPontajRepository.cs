using System.Globalization;
using BlazorStoc.Services;
using MySqlConnector;
using static BlazorStoc.Services.MariaDb;

namespace BlazorStoc.Modules.Pontaj;

// MariaDB storage of the Pontaj module (tables of migration 095). Every operation checks the permission of the module and writes its own, exactly named, journal action.
public sealed partial class MariaPontajRepository(IConfiguration configuration, IAccessControl? accessControl = null, IAuditTrail? auditTrail = null) : IPontajRepository
{
    // The usual day types of the labour law (the same list as the seed of migration 102), matched by code when they are restored.
    internal static readonly IReadOnlyList<(string Name, string Code, string Color, string Mode)> CommonTypes =
    [
        ("Zi lucrată", "L", "verde", PontajHoursModes.Worked), ("Concediu de odihnă", "CO", "albastru", PontajHoursModes.WholeDay),
        ("Concediu medical", "CM", "rosu", PontajHoursModes.WholeDay), ("Concediu fără plată", "CFP", "gri", PontajHoursModes.WholeDay),
        ("Concediu pentru evenimente familiale", "CE", "violet", PontajHoursModes.WholeDay), ("Concediu de maternitate / risc maternal", "CMT", "violet", PontajHoursModes.WholeDay),
        ("Concediu pentru îngrijirea copilului", "CIC", "violet", PontajHoursModes.WholeDay), ("Concediu paternal", "CP", "violet", PontajHoursModes.WholeDay),
        ("Concediu de studii", "CS", "albastru", PontajHoursModes.WholeDay), ("Zi liberă plătită", "ZLP", "albastru", PontajHoursModes.WholeDay),
        ("Învoire", "I", "galben", PontajHoursModes.WholeDay), ("Delegație", "D", "portocaliu", PontajHoursModes.Worked),
        ("Șomaj tehnic", "ST", "gri", PontajHoursModes.WholeDay), ("Sărbătoare legală", "SL", "portocaliu", PontajHoursModes.WholeDay),
        ("Repaus săptămânal / zi liberă", "ZL", "gri", PontajHoursModes.WholeDay), ("Absență nemotivată", "A", "rosu", PontajHoursModes.Absence)
    ];

    private async Task EnsureAsync(string action, CancellationToken token)
    {
        if (accessControl is not null) await accessControl.EnsureAsync("pontaj." + action, token).ConfigureAwait(false);
    }

    private Task AuditAsync(string action, string id, string target, string details, CancellationToken token) =>
        AuditRecorder.RecordActionAsync(auditTrail, accessControl, AuditEntities.Timesheet, action, id, target, details, string.Empty, token);

    private Task<T> WriteAsync<T>(Func<MySqlConnection, MySqlTransaction, Task<T>> action, CancellationToken token) =>
        MariaDb.WriteAsync(configuration, action, message => new PontajOperationException(message), Translate, token);

    private static Exception? Translate(MySqlException exception) => exception.Number switch
    {
        1062 => new PontajOperationException("Există deja o înregistrare cu aceleași date (denumire, cod sau dată)."),
        1451 => new PontajOperationException("Înregistrarea este folosită în pontaj și nu poate fi ștearsă."),
        _ => null
    };

    private static object SqlDate(DateOnly? date) => date is { } value ? value.ToDateTime(TimeOnly.MinValue) : DBNull.Value;
    private static DateOnly? ReadDate(MySqlDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : DateOnly.FromDateTime(reader.GetDateTime(ordinal));
    private static string D(DateOnly date) => PontajRules.DisplayDate(date);
    private static string Yes(bool value) => value ? "da" : "nu";
    private static string H(decimal hours) => hours.ToString("0.##", CultureInfo.GetCultureInfo("ro-RO"));

    // ---- Employees ----

    private const string EmployeeColumns = "id, last_name, first_name, job_title, daily_norm_hours, hire_date, end_date, notes, active, version, person_id, phone, email, birth_date, norm_kind, monthly_norm_hours, meal_vouchers";

    private static PontajEmployee ReadEmployee(MySqlDataReader reader) =>
        new(reader.GetInt32(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetDecimal(4), ReadDate(reader, 5), ReadDate(reader, 6),
            reader.GetString(7), reader.GetBoolean(8), reader.GetInt32(9), reader.IsDBNull(10) ? null : reader.GetInt32(10), reader.GetString(11), reader.GetString(12), ReadDate(reader, 13), NormKind: reader.GetString(14), MonthlyNormHours: reader.GetDecimal(15), MealVouchers: reader.GetBoolean(16));

    public async Task<IReadOnlyList<PontajEmployee>> GetEmployeesAsync(CancellationToken cancellationToken = default)
    {
        await EnsureAsync("view", cancellationToken).ConfigureAwait(false);
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var command = new MySqlCommand($"SELECT {EmployeeColumns} FROM pontaj_angajati ORDER BY sort_order, last_name, first_name, id", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<PontajEmployee>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) result.Add(ReadEmployee(reader) with { Number = result.Count + 1 });
        return result;
    }

    public async Task<PontajEmployee> SaveEmployeeAsync(PontajEmployee employee, CancellationToken cancellationToken = default)
    {
        var isNew = employee.Id == 0;
        await EnsureAsync(isNew ? "add" : "edit", cancellationToken).ConfigureAwait(false);
        var lastName = PontajRules.Required(employee.LastName, "Completează numele angajatului.", 100);
        var firstName = PontajRules.Required(employee.FirstName, "Completează prenumele angajatului.", 100);
        var job = PontajRules.Required(employee.JobTitle, "Completează funcția angajatului.", 150);
        if (employee.HireDate is null) throw new PontajOperationException("Completează data angajării.");
        var notes = PontajRules.Optional(employee.Notes, 1000);
        var phone = PontajRules.Optional(employee.Phone, 50);
        var email = PontajRules.Optional(employee.Email, 200);
        if (email.Length > 0 && !PontajRules.IsEmail(email)) throw new PontajOperationException("Adresa de e-mail nu este validă.");
        if (employee.BirthDate is { } born && (born > DateOnly.FromDateTime(DateTime.Today) || born.Year < 1900)) throw new PontajOperationException("Data nașterii nu este validă.");
        if (employee.NormKind is not (PontajNorm.Daily or PontajNorm.Monthly)) throw new PontajOperationException("Alege normarea funcției: pe zi sau pe lună.");
        if (employee.NormHours is <= 0 or > 24) throw new PontajOperationException("Norma pe zi trebuie să fie între 0,25 și 24 de ore.");
        if (employee.IsMonthlyNorm && employee.MonthlyNormHours is <= 0 or > PontajNorm.MaximumMonthlyHours) throw new PontajOperationException($"Norma pe lună trebuie să fie între 1 și {PontajNorm.MaximumMonthlyHours:0} de ore.");
        if (employee.HireDate is { } hired && employee.EndDate is { } ended && ended < hired)
            throw new PontajOperationException("Data încetării contractului nu poate fi înaintea datei angajării.");
        string? normBefore = null, mealBefore = null;
        var saved = await WriteAsync(async (connection, transaction) =>
        {
            if (!isNew)
            {
                await using var old = Command(connection, transaction, "SELECT norm_kind, daily_norm_hours, monthly_norm_hours, meal_vouchers FROM pontaj_angajati WHERE id=@id", ("@id", employee.Id));
                await using var oldReader = await old.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                if (await oldReader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var before = oldReader.GetString(0) == PontajNorm.Monthly ? $"{H(oldReader.GetDecimal(2))} ore pe lună" : $"{H(oldReader.GetDecimal(1))} ore pe zi";
                    var after = employee.IsMonthlyNorm ? $"{H(employee.MonthlyNormHours)} ore pe lună" : $"{H(employee.NormHours)} ore pe zi";
                    if (before != after) normBefore = $"{before} → {after}";
                    if (oldReader.GetBoolean(3) != employee.MealVouchers) mealBefore = employee.MealVouchers ? "Nu → Da" : "Da → Nu";
                }
            }
            if (isNew)
            {
                // Another position of a person already in the register: the person key is that of its first position (set on the first position too, when it has none yet).
                if (employee.PersonId is { } personKey)
                {
                    await using var mark = Command(connection, transaction, "UPDATE pontaj_angajati SET person_id=id WHERE id=@p AND person_id IS NULL", ("@p", personKey));
                    await mark.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }
                await using var next = Command(connection, transaction, "SELECT COALESCE(MAX(sort_order), 0) + 1 FROM pontaj_angajati");
                var place = Convert.ToInt32(await next.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture);
                await using var insert = Command(connection, transaction, """
                    INSERT INTO pontaj_angajati (last_name, first_name, job_title, daily_norm_hours, hire_date, end_date, notes, active, version, person_id, phone, email, birth_date, sort_order, norm_kind, monthly_norm_hours, meal_vouchers)
                    VALUES (@l, @f, @j, @n, @h, @e, @notes, @a, 0, @person, @phone, @email, @born, @place, @nk, @mn, @meal)
                    """, ("@l", lastName), ("@f", firstName), ("@j", job), ("@n", employee.NormHours), ("@h", SqlDate(employee.HireDate)), ("@e", SqlDate(employee.EndDate)),
                    ("@notes", notes), ("@a", employee.Active), ("@person", employee.PersonId), ("@phone", phone), ("@email", email), ("@born", SqlDate(employee.BirthDate)), ("@place", place), ("@nk", employee.NormKind), ("@mn", employee.IsMonthlyNorm ? employee.MonthlyNormHours : 0m), ("@meal", employee.MealVouchers));
                await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                return employee with { Id = checked((int)insert.LastInsertedId), LastName = lastName, FirstName = firstName, JobTitle = job, Notes = notes, Phone = phone, Email = email, Version = 0 };
            }
            await using var update = Command(connection, transaction, """
                UPDATE pontaj_angajati SET last_name=@l, first_name=@f, job_title=@j, daily_norm_hours=@n, hire_date=@h, end_date=@e, notes=@notes, active=@a, phone=@phone, email=@email, birth_date=@born, norm_kind=@nk, monthly_norm_hours=@mn, meal_vouchers=@meal, version=version+1
                WHERE id=@id AND version=@v
                """, ("@l", lastName), ("@f", firstName), ("@j", job), ("@n", employee.NormHours), ("@h", SqlDate(employee.HireDate)), ("@e", SqlDate(employee.EndDate)),
                ("@notes", notes), ("@a", employee.Active), ("@id", employee.Id), ("@v", employee.Version), ("@phone", phone), ("@email", email), ("@born", SqlDate(employee.BirthDate)), ("@nk", employee.NormKind), ("@mn", employee.IsMonthlyNorm ? employee.MonthlyNormHours : 0m), ("@meal", employee.MealVouchers));
            if (await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1) throw new PontajOperationException(PontajRules.ConcurrentMessage);
            // The name, the phone, the e-mail and the date of birth are the same on all the positions of the person.
            await using var sameName = Command(connection, transaction, "UPDATE pontaj_angajati SET last_name=@l, first_name=@f, phone=@phone, email=@email, birth_date=@born, version=version+1 WHERE person_id=@p AND id<>@id AND NOT (last_name=@l AND first_name=@f AND phone=@phone AND email=@email AND birth_date <=> @born)",
                ("@l", lastName), ("@f", firstName), ("@p", employee.PersonKey), ("@id", employee.Id), ("@phone", phone), ("@email", email), ("@born", SqlDate(employee.BirthDate)));
            await sameName.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return employee with { LastName = lastName, FirstName = firstName, JobTitle = job, Notes = notes, Phone = phone, Email = email, Version = employee.Version + 1 };
        }, cancellationToken).ConfigureAwait(false);
        var details = $"{saved.FullName}; funcție „{saved.JobTitle}”; normă {(saved.IsMonthlyNorm ? $"{H(saved.MonthlyNormHours)} ore pe lună" : $"{H(saved.NormHours)} ore pe zi")}; angajat {(saved.HireDate is null ? "-" : D(saved.HireDate.Value))}; încetare {(saved.EndDate is null ? "-" : D(saved.EndDate.Value))}";
        await AuditAsync(isNew ? AuditActions.PontajEmployeeAdded : AuditActions.PontajEmployeeEdited, saved.Id.ToString(), saved.FullName, details, cancellationToken).ConfigureAwait(false);
        if (mealBefore is not null) await AuditAsync(AuditActions.PontajMealVouchersChanged, saved.Id.ToString(), saved.FullName, $"funcția „{saved.JobTitle}”: bon de masă {mealBefore}", cancellationToken).ConfigureAwait(false);
        if (normBefore is not null) await AuditAsync(AuditActions.PontajNormChanged, saved.Id.ToString(), saved.FullName, $"funcția „{saved.JobTitle}”: normă {normBefore}", cancellationToken).ConfigureAwait(false);
        return saved;
    }

    public async Task SetEmployeeActiveAsync(PontajEmployee employee, bool active, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("edit", cancellationToken).ConfigureAwait(false);
        await WriteAsync(async (connection, transaction) =>
        {
            await using var command = Command(connection, transaction, "UPDATE pontaj_angajati SET active=@a, version=version+1 WHERE id=@id AND version=@v",
                ("@a", active), ("@id", employee.Id), ("@v", employee.Version));
            if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1) throw new PontajOperationException(PontajRules.ConcurrentMessage);
            return true;
        }, cancellationToken).ConfigureAwait(false);
        await AuditAsync(active ? AuditActions.PontajEmployeeReactivated : AuditActions.PontajEmployeeDeactivated, employee.Id.ToString(), employee.FullName,
            $"Activ: {(employee.Active ? "da" : "nu")} → {(active ? "da" : "nu")}", cancellationToken).ConfigureAwait(false);
    }

    public async Task MoveEmployeeAsync(int employeeId, int toIndex, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("edit", cancellationToken).ConfigureAwait(false);
        var (name, from, to) = await WriteAsync(async (connection, transaction) =>
        {
            var ids = new List<int>();
            var names = new Dictionary<int, string>();
            await using (var read = Command(connection, transaction, "SELECT id, last_name, first_name FROM pontaj_angajati ORDER BY sort_order, last_name, first_name, id FOR UPDATE"))
            await using (var reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) { ids.Add(reader.GetInt32(0)); names[reader.GetInt32(0)] = $"{reader.GetString(1)} {reader.GetString(2)}".Trim(); }
            var at = ids.IndexOf(employeeId);
            if (at < 0) throw new PontajOperationException("Angajatul nu mai există în nomenclator.");
            var target = Math.Clamp(toIndex, 0, ids.Count - 1);
            if (target == at) return (names[employeeId], at, at);
            ids.RemoveAt(at);
            ids.Insert(target, employeeId);
            for (var index = 0; index < ids.Count; index++)
            {
                await using var write = Command(connection, transaction, "UPDATE pontaj_angajati SET sort_order=@o WHERE id=@id AND sort_order<>@o", ("@o", index + 1), ("@id", ids[index]));
                await write.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            return (names[employeeId], at, target);
        }, cancellationToken).ConfigureAwait(false);
        if (from != to) await AuditAsync(AuditActions.PontajEmployeeMoved, employeeId.ToString(), name, $"Poziția în nomenclator: {from + 1} → {to + 1}", cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteEmployeeAsync(PontajEmployee employee, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("delete", cancellationToken).ConfigureAwait(false);
        await WriteAsync(async (connection, transaction) =>
        {
            await using (var used = Command(connection, transaction,
                "SELECT EXISTS(SELECT 1 FROM pontaj_zile WHERE employee_id=@id) OR EXISTS(SELECT 1 FROM pontaj_solduri WHERE employee_id=@id)", ("@id", employee.Id)))
                if (Convert.ToBoolean(await used.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)))
                    throw new PontajOperationException("Angajatul are zile pontate sau solduri și nu poate fi șters; dezactivează-l.");
            // The leave data of an employee without days or balances (entitlements, manual values, days paid instead) goes with the employee.
            foreach (var table in new[] { "pontaj_concediu_exclus", "pontaj_concediu_an" })
            {
                await using var leave = Command(connection, transaction, $"DELETE FROM {table} WHERE employee_id=@id", ("@id", employee.Id));
                await leave.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            await using var command = Command(connection, transaction, "DELETE FROM pontaj_angajati WHERE id=@id AND version=@v", ("@id", employee.Id), ("@v", employee.Version));
            if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1) throw new PontajOperationException(PontajRules.ConcurrentMessage);
            return true;
        }, cancellationToken).ConfigureAwait(false);
        await AuditRecorder.RecordDeleteAsync(auditTrail, accessControl, AuditEntities.Timesheet, employee.Id.ToString(), employee.FullName,
            $"Angajat pontaj șters: {employee.FullName}", string.Empty, cancellationToken).ConfigureAwait(false);
    }

    // ---- Day types ----

    private const string TypeColumns = "id, name, code, color, hours_mode, sort_order, is_common, active, consumes_leave, creates_recovery";

    // The usual types that count against the annual leave (rest leave) and that open a balance to recover (leave of absence); used until the application has set the two flags once.
    private static bool DefaultConsumesLeave(string code) => code == "CO";
    private static bool DefaultCreatesRecovery(string code) => code == "I";

    private static PontajDayType ReadType(MySqlDataReader reader) =>
        new(reader.GetInt32(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetInt32(5), reader.GetBoolean(6), reader.GetBoolean(7),
            reader.IsDBNull(8) ? DefaultConsumesLeave(reader.GetString(2)) : reader.GetBoolean(8), reader.IsDBNull(9) ? DefaultCreatesRecovery(reader.GetString(2)) : reader.GetBoolean(9));

    public async Task<IReadOnlyList<PontajDayType>> GetDayTypesAsync(CancellationToken cancellationToken = default)
    {
        await EnsureAsync("view", cancellationToken).ConfigureAwait(false);
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var command = new MySqlCommand($"SELECT {TypeColumns} FROM pontaj_tipuri_zi ORDER BY sort_order, id", connection);
        var result = new List<PontajDayType>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) result.Add(ReadType(reader));
        if (result.Count > 0)
        {
            await using var pending = new MySqlCommand("SELECT COUNT(*) FROM pontaj_tipuri_zi WHERE consumes_leave IS NULL OR creates_recovery IS NULL", connection);
            if (Convert.ToInt32(await pending.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)) == 0) return result;
            // The two flags of the types that existed before the leave (migration 109) are set once from the usual codes; afterwards they are the choice of the user.
            await WriteAsync(async (write, transaction) =>
            {
                await using var set = Command(write, transaction, "UPDATE pontaj_tipuri_zi SET consumes_leave=COALESCE(consumes_leave, code='CO'), creates_recovery=COALESCE(creates_recovery, code='I') WHERE consumes_leave IS NULL OR creates_recovery IS NULL");
                await set.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                return true;
            }, cancellationToken).ConfigureAwait(false);
            return await GetDayTypesAsync(cancellationToken).ConfigureAwait(false);
        }
        // First use: the register of day types starts with the usual types of the labour law (the migrator account has no data rights, so the migration cannot do it).
        await WriteAsync(async (write, transaction) => await InsertCommonAsync(write, transaction, [], cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        await using var again = new MySqlCommand($"SELECT {TypeColumns} FROM pontaj_tipuri_zi ORDER BY sort_order, id", connection);
        await using var reread = await again.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reread.ReadAsync(cancellationToken).ConfigureAwait(false)) result.Add(ReadType(reread));
        return result;
    }

    // Adds the usual types that are missing (matched by code and by name); returns whether any was added.
    private static async Task<bool> InsertCommonAsync(MySqlConnection connection, MySqlTransaction transaction, List<string> added, CancellationToken token)
    {
        await using var next = Command(connection, transaction, "SELECT COALESCE(MAX(sort_order), 0) FROM pontaj_tipuri_zi");
        var order = Convert.ToInt32(await next.ExecuteScalarAsync(token).ConfigureAwait(false));
        foreach (var common in CommonTypes)
        {
            await using var insert = Command(connection, transaction, """
                INSERT IGNORE INTO pontaj_tipuri_zi (name, code, color, hours_mode, sort_order, is_common, active, consumes_leave, creates_recovery) VALUES (@n, @c, @col, @m, @o, 1, 1, @cl, @cr)
                """, ("@n", common.Name), ("@c", common.Code), ("@col", common.Color), ("@m", common.Mode), ("@o", order + 1),
                ("@cl", DefaultConsumesLeave(common.Code)), ("@cr", DefaultCreatesRecovery(common.Code)));
            if (await insert.ExecuteNonQueryAsync(token).ConfigureAwait(false) == 1) { order++; added.Add(common.Name); }
        }
        return added.Count > 0;
    }

    public async Task<int> CountDaysOfTypeAsync(int typeId, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("view", cancellationToken).ConfigureAwait(false);
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var command = Command(connection, "SELECT (SELECT COUNT(*) FROM pontaj_zile WHERE day_type_id=@id) + (SELECT COUNT(*) FROM pontaj_calendar WHERE day_type_id=@id)", ("@id", typeId));
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));
    }

    public async Task<PontajDayType> SaveDayTypeAsync(PontajDayType type, CancellationToken cancellationToken = default)
    {
        var isNew = type.Id == 0;
        await EnsureAsync(isNew ? "add" : "edit", cancellationToken).ConfigureAwait(false);
        var name = PontajRules.Required(type.Name, "Completează denumirea tipului de zi.", 100);
        var code = PontajRules.Required(type.Code, "Completează codul scurt.", 10).ToUpperInvariant();
        type = type with { Color = PontajColors.Normalize(type.Color) };
        if (!PontajColors.IsValid(type.Color)) throw new PontajOperationException("Alege o culoare din paletă sau cu selectorul de culori.");
        if (!PontajHoursModes.All.Any(mode => mode.Value == type.HoursMode)) throw new PontajOperationException("Alege comportamentul pentru ore.");
        PontajDayType? before = null;
        var saved = await WriteAsync(async (connection, transaction) =>
        {
            if (isNew)
            {
                await using var next = Command(connection, transaction, "SELECT COALESCE(MAX(sort_order), 0) + 1 FROM pontaj_tipuri_zi");
                var order = Convert.ToInt32(await next.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));
                await using var insert = Command(connection, transaction, """
                    INSERT INTO pontaj_tipuri_zi (name, code, color, hours_mode, sort_order, is_common, active, consumes_leave, creates_recovery) VALUES (@n, @c, @col, @m, @o, @ic, @a, @cl, @cr)
                    """, ("@n", name), ("@c", code), ("@col", type.Color), ("@m", type.HoursMode), ("@o", order), ("@ic", type.IsCommon), ("@a", type.Active), ("@cl", type.ConsumesLeave), ("@cr", type.CreatesRecovery));
                await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                return type with { Id = checked((int)insert.LastInsertedId), Name = name, Code = code, SortOrder = order };
            }
            await using (var read = Command(connection, transaction, $"SELECT {TypeColumns} FROM pontaj_tipuri_zi WHERE id=@id FOR UPDATE", ("@id", type.Id)))
            await using (var reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
            {
                if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) throw new PontajOperationException("Tipul de zi nu mai există.");
                before = ReadType(reader);
            }
            await using var update = Command(connection, transaction,
                "UPDATE pontaj_tipuri_zi SET name=@n, code=@c, color=@col, hours_mode=@m, is_common=@ic, active=@a, consumes_leave=@cl, creates_recovery=@cr WHERE id=@id",
                ("@n", name), ("@c", code), ("@col", type.Color), ("@m", type.HoursMode), ("@ic", type.IsCommon), ("@a", type.Active), ("@cl", type.ConsumesLeave), ("@cr", type.CreatesRecovery), ("@id", type.Id));
            await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return before! with { Name = name, Code = code, Color = type.Color, HoursMode = type.HoursMode, IsCommon = type.IsCommon, Active = type.Active, ConsumesLeave = type.ConsumesLeave, CreatesRecovery = type.CreatesRecovery };
        }, cancellationToken).ConfigureAwait(false);
        var details = isNew
            ? $"{saved.Name} ({saved.Code}); {PontajHoursModes.Label(saved.HoursMode)}; scade din concediul de odihnă: {Yes(saved.ConsumesLeave)}; creează zi de recuperat: {Yes(saved.CreatesRecovery)}; uzual: {Yes(saved.IsCommon)}"
            : $"Denumire: {before!.Name} → {saved.Name}; cod: {before.Code} → {saved.Code}; culoare: {before.Color} → {saved.Color}; ore: {PontajHoursModes.Label(before.HoursMode)} → {PontajHoursModes.Label(saved.HoursMode)}; scade din concediul de odihnă: {Yes(before.ConsumesLeave)} → {Yes(saved.ConsumesLeave)}; creează zi de recuperat: {Yes(before.CreatesRecovery)} → {Yes(saved.CreatesRecovery)}; uzual: {Yes(before.IsCommon)} → {Yes(saved.IsCommon)}";
        await AuditAsync(isNew ? AuditActions.PontajDayTypeAdded : AuditActions.PontajDayTypeEdited, saved.Id.ToString(), saved.Name, details, cancellationToken).ConfigureAwait(false);
        return saved;
    }

    public async Task SetDayTypeActiveAsync(PontajDayType type, bool active, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("edit", cancellationToken).ConfigureAwait(false);
        await WriteAsync(async (connection, transaction) =>
        {
            await using var command = Command(connection, transaction, "UPDATE pontaj_tipuri_zi SET active=@a WHERE id=@id", ("@a", active), ("@id", type.Id));
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
        await AuditAsync(active ? AuditActions.PontajDayTypeReactivated : AuditActions.PontajDayTypeDeactivated, type.Id.ToString(), type.Name,
            $"Activ: {(type.Active ? "da" : "nu")} → {(active ? "da" : "nu")}", cancellationToken).ConfigureAwait(false);
    }

    public async Task MoveDayTypeAsync(int id, bool up, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("edit", cancellationToken).ConfigureAwait(false);
        string? movedName = null;
        await WriteAsync(async (connection, transaction) =>
        {
            var ids = new List<int>();
            await using (var read = Command(connection, transaction, "SELECT id, name FROM pontaj_tipuri_zi ORDER BY sort_order, id FOR UPDATE"))
            await using (var reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    ids.Add(reader.GetInt32(0));
                    if (reader.GetInt32(0) == id) movedName = reader.GetString(1);
                }
            var index = ids.IndexOf(id);
            var target = up ? index - 1 : index + 1;
            if (index < 0 || target < 0 || target >= ids.Count) return false;
            (ids[index], ids[target]) = (ids[target], ids[index]);
            for (var position = 0; position < ids.Count; position++)
            {
                await using var update = Command(connection, transaction, "UPDATE pontaj_tipuri_zi SET sort_order=@o WHERE id=@id", ("@o", position + 1), ("@id", ids[position]));
                await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            return true;
        }, cancellationToken).ConfigureAwait(false);
        if (movedName is not null)
            await AuditAsync(AuditActions.PontajDayTypeMoved, id.ToString(), movedName, up ? "Mutat mai sus în listă" : "Mutat mai jos în listă", cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteDayTypeAsync(PontajDayType type, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("delete", cancellationToken).ConfigureAwait(false);
        if (await CountDaysOfTypeAsync(type.Id, cancellationToken).ConfigureAwait(false) > 0)
            throw new PontajOperationException("Tipul are zile pontate sau zile din calendar și nu poate fi șters; dezactivează-l.");
        await WriteAsync(async (connection, transaction) =>
        {
            await using var command = Command(connection, transaction, "DELETE FROM pontaj_tipuri_zi WHERE id=@id", ("@id", type.Id));
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
        await AuditRecorder.RecordDeleteAsync(auditTrail, accessControl, AuditEntities.Timesheet, type.Id.ToString(), type.Name,
            $"Tip de zi pontaj șters: {type.Name} ({type.Code})", string.Empty, cancellationToken).ConfigureAwait(false);
    }

    public async Task<PontajPrefillResult> PrefillMonthAsync(int year, int month, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("edit", cancellationToken).ConfigureAwait(false);
        var today = DateOnly.FromDateTime(DateTime.Today);
        var first = new DateOnly(year, month, 1);
        if (first < new DateOnly(today.Year, today.Month, 1)) return new PontajPrefillResult(0, 0); // a month that is over is never filled in by itself
        var last = first.AddMonths(1).AddDays(-1);
        var result = await WriteAsync(async (connection, transaction) =>
        {
            int? workedTypeId = null;
            await using (var read = Command(connection, transaction, "SELECT id FROM pontaj_tipuri_zi WHERE active=1 AND hours_mode=@m ORDER BY is_common DESC, sort_order, id LIMIT 1", ("@m", PontajHoursModes.Worked)))
                if (await read.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is { } found) workedTypeId = Convert.ToInt32(found, CultureInfo.InvariantCulture);
            if (workedTypeId is null) return new PontajPrefillResult(0, 0);
            await using (var mark = Command(connection, transaction, "INSERT IGNORE INTO pontaj_luni_precompletate (pre_year, pre_month, done_utc) VALUES (@y, @m, @u)",
                ("@y", year), ("@m", month), ("@u", MariaTimeText.Format(MariaTimeText.Now()))))
                if (await mark.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 0) return new PontajPrefillResult(0, 0); // already done once
            var employees = new List<PontajEmployee>();
            await using (var read = Command(connection, transaction, $"SELECT {EmployeeColumns} FROM pontaj_angajati WHERE active=1"))
            await using (var reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) employees.Add(ReadEmployee(reader));
            var nonWorking = new HashSet<DateOnly>();
            await using (var read = Command(connection, transaction, "SELECT calendar_date FROM pontaj_calendar WHERE calendar_date BETWEEN @from AND @to", ("@from", SqlDate(first)), ("@to", SqlDate(last))))
            await using (var reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) nonWorking.Add(DateOnly.FromDateTime(reader.GetDateTime(0)));
            var days = 0; var filled = 0;
            foreach (var employee in employees.Where(item => !item.IsMonthlyNorm && item.IsListedIn(year, month)))
            {
                var written = 0;
                foreach (var day in PontajRules.Days(first, last))
                {
                    if (PontajRules.IsWeekend(day) || nonWorking.Contains(day) || !employee.IsEmployedOn(day)) continue;
                    // INSERT IGNORE: only an empty day is filled in, a day that is already timed is never changed.
                    await using var insert = Command(connection, transaction, "INSERT IGNORE INTO pontaj_zile (employee_id, work_date, day_type_id, hours, notes) VALUES (@e, @d, @t, @h, '')",
                        ("@e", employee.Id), ("@d", SqlDate(day)), ("@t", workedTypeId.Value), ("@h", employee.NormHours));
                    written += await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }
                days += written; if (written > 0) filled++;
            }
            return new PontajPrefillResult(days, filled);
        }, cancellationToken).ConfigureAwait(false);
        if (result.Days > 0)
            await AuditAsync(AuditActions.PontajMonthPrefilled, $"{year}-{month:00}", $"{PontajRules.MonthName(month)} {year}", $"{result.Days} zile lucrătoare pentru {result.Employees} angajați, cu norma zilnică a funcției", cancellationToken).ConfigureAwait(false);
        return result;
    }

    public async Task<int> RestoreCommonDayTypesAsync(CancellationToken cancellationToken = default)
    {
        await EnsureAsync("add", cancellationToken).ConfigureAwait(false);
        var added = new List<string>();
        await WriteAsync((connection, transaction) => InsertCommonAsync(connection, transaction, added, cancellationToken), cancellationToken).ConfigureAwait(false);
        await AuditAsync(AuditActions.PontajCommonTypesRestored, "0", "Tipuri de zile",
            added.Count == 0 ? "Toate tipurile uzuale existau deja." : "Adăugate: " + string.Join(", ", added), cancellationToken).ConfigureAwait(false);
        return added.Count;
    }

    // ---- Timed days ----

    public async Task<IReadOnlyList<PontajDay>> GetDaysAsync(DateOnly from, DateOnly to, int? employeeId = null, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("view", cancellationToken).ConfigureAwait(false);
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var command = Command(connection, """
            SELECT id, employee_id, work_date, day_type_id, hours, notes FROM pontaj_zile
            WHERE work_date BETWEEN @from AND @to AND (@emp IS NULL OR employee_id=@emp) ORDER BY work_date, employee_id
            """, ("@from", SqlDate(from)), ("@to", SqlDate(to)), ("@emp", employeeId));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<PontajDay>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            result.Add(new(reader.GetInt32(0), reader.GetInt32(1), DateOnly.FromDateTime(reader.GetDateTime(2)), reader.GetInt32(3), reader.GetDecimal(4), reader.GetString(5)));
        return result;
    }

    public async Task<int> TimeDaysAsync(IReadOnlyList<int> employeeIds, DateOnly from, DateOnly to, int dayTypeId, decimal hours, string notes,
        bool skipWeekendsAndHolidays, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("edit", cancellationToken).ConfigureAwait(false);
        if (employeeIds.Count == 0) throw new PontajOperationException("Alege cel puțin un angajat.");
        var days = PontajRules.Days(from, to).ToList();
        var note = PontajRules.Optional(notes, 500);
        PontajDayType? type = null;
        var employees = new Dictionary<int, PontajEmployee>();
        var written = 0;
        var createdBalances = new List<string>();
        var removedBalances = new List<string>();
        var createdHoursBalances = new List<string>();
        await WriteAsync(async (connection, transaction) =>
        {
            await using (var read = Command(connection, transaction, $"SELECT {TypeColumns} FROM pontaj_tipuri_zi WHERE id=@id", ("@id", dayTypeId)))
            await using (var reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
                if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) type = ReadType(reader);
            if (type is null || !type.Active) throw new PontajOperationException("Alege un tip de zi activ.");
            await using (var read = Command(connection, transaction, $"SELECT {EmployeeColumns} FROM pontaj_angajati WHERE id IN ({string.Join(',', employeeIds.Select(id => id.ToString(CultureInfo.InvariantCulture)))})"))
            await using (var reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) { var employee = ReadEmployee(reader); employees[employee.Id] = employee; }
            var autoBalances = await ReadSourceBalancesAsync(connection, transaction, employeeIds, from, to, cancellationToken).ConfigureAwait(false);
            var nonWorking = new HashSet<DateOnly>();
            {
                await using var read = Command(connection, transaction, "SELECT calendar_date FROM pontaj_calendar WHERE calendar_date BETWEEN @from AND @to", ("@from", SqlDate(from)), ("@to", SqlDate(to)));
                await using var reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) nonWorking.Add(DateOnly.FromDateTime(reader.GetDateTime(0)));
            }
            foreach (var employeeId in employeeIds)
            {
                if (!employees.TryGetValue(employeeId, out var employee)) continue;
                foreach (var day in days)
                {
                    if (!employee.IsEmployedOn(day)) continue;
                    if (skipWeekendsAndHolidays && (PontajRules.IsWeekend(day) || nonWorking.Contains(day))) continue;
                    var dayHours = type.HoursMode == PontajHoursModes.Worked ? (hours > 0 ? PontajRules.CheckWorkedHours(hours) : employee.NormHours) : 0m;
                    await using var upsert = Command(connection, transaction, """
                        INSERT INTO pontaj_zile (employee_id, work_date, day_type_id, hours, notes) VALUES (@e, @d, @t, @h, @n)
                        ON DUPLICATE KEY UPDATE day_type_id=VALUES(day_type_id), hours=VALUES(hours), notes=VALUES(notes)
                        """, ("@e", employeeId), ("@d", SqlDate(day)), ("@t", dayTypeId), ("@h", dayHours), ("@n", note));
                    await upsert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    written++;
                    // A day of the leave-of-absence type opens a balance to recover (one per employee and day); another type removes the open balance the day had.
                    if (type.CreatesRecovery)
                    {
                        if (autoBalances.ContainsKey((employeeId, day))) continue;
                        await using var balance = Command(connection, transaction, """
                            INSERT INTO pontaj_solduri (employee_id, kind, entry_date, hours, state, description, source_date) VALUES (@e, 'de_recuperat', @d, @h, 'deschis', @t, @d)
                            """, ("@e", employeeId), ("@d", SqlDate(day)), ("@h", employee.NormHours), ("@t", $"{type.Name} pontată"));
                        await balance.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                        createdBalances.Add($"{employee.FullName} {D(day)}");
                    }
                    else
                    {
                        // Hours worked above / below the norm of a working day go to the balance of the employee (extra / to recover); other days drop the balance the day had.
                        // A position normed per month has no daily norm: no daily difference goes to the balance (PROP-0076).
                        var difference = !employee.IsMonthlyNorm && type.HoursMode == PontajHoursModes.Worked && !PontajRules.IsWeekend(day) && !nonWorking.Contains(day) ? dayHours - employee.NormHours : 0m;
                        var note2 = await SyncHoursBalanceAsync(connection, transaction, employee, day, difference, autoBalances.GetValueOrDefault((employeeId, day)), type.Name, dayHours, cancellationToken).ConfigureAwait(false);
                        if (note2 is not null) (difference == 0 ? removedBalances : createdHoursBalances).Add(note2);
                    }
                }
            }
            return true;
        }, cancellationToken).ConfigureAwait(false);
        var names = string.Join(", ", employeeIds.Where(employees.ContainsKey).Select(id => employees[id].FullName));
        await AuditAsync(AuditActions.PontajDaysTimed, employeeIds[0].ToString(), names,
            $"{type!.Name} ({type.Code}), {D(from)} – {D(to)}, {written} zile{(type.HoursMode == PontajHoursModes.Worked && hours > 0 ? $", {H(hours)} ore" : "")}", cancellationToken).ConfigureAwait(false);
        if (createdBalances.Count > 0) await AuditAsync(AuditActions.PontajRecoveryFromTimesheet, employeeIds[0].ToString(), string.Join(", ", employeeIds.Where(employees.ContainsKey).Select(id => employees[id].FullName)),
            $"{type.Name}: {string.Join("; ", createdBalances)}", cancellationToken).ConfigureAwait(false);
        if (removedBalances.Count > 0) await AuditAsync(AuditActions.PontajRecoveryFromTimesheetRemoved, employeeIds[0].ToString(), string.Join(", ", employeeIds.Where(employees.ContainsKey).Select(id => employees[id].FullName)),
            $"Ziua pontată cu alt tip ({type.Name}): {string.Join("; ", removedBalances)}", cancellationToken).ConfigureAwait(false);
        if (createdHoursBalances.Count > 0) await AuditAsync(AuditActions.PontajHoursBalance, employeeIds[0].ToString(), string.Join(", ", employeeIds.Where(employees.ContainsKey).Select(id => employees[id].FullName)),
            $"{type.Name}: {string.Join("; ", createdHoursBalances)}", cancellationToken).ConfigureAwait(false);
        return written;
    }

    public async Task ClearDaysAsync(IReadOnlyList<int> employeeIds, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("delete", cancellationToken).ConfigureAwait(false);
        if (employeeIds.Count == 0) throw new PontajOperationException("Alege cel puțin un angajat.");
        PontajRules.Days(from, to).Count();
        var removed = 0;
        var removedBalances = new List<string>();
        await WriteAsync(async (connection, transaction) =>
        {
            var autoBalances = await ReadSourceBalancesAsync(connection, transaction, employeeIds, from, to, cancellationToken).ConfigureAwait(false);
            foreach (var ((employeeId, day), existing) in autoBalances)
            {
                if (existing.State != PontajBalanceKinds.Open)
                    throw new PontajOperationException($"Ziua {D(day)} are un sold deja recuperat sau compensat; redeschide-l din Solduri înainte să ștergi ziua.");
                await using var remove = Command(connection, transaction, "DELETE FROM pontaj_solduri WHERE id=@id", ("@id", existing.Id));
                await remove.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                removedBalances.Add($"{D(day)} (angajat {employeeId})");
            }
            await using var delete = Command(connection, transaction,
                $"DELETE FROM pontaj_zile WHERE work_date BETWEEN @from AND @to AND employee_id IN ({string.Join(',', employeeIds.Select(id => id.ToString(CultureInfo.InvariantCulture)))})",
                ("@from", SqlDate(from)), ("@to", SqlDate(to)));
            removed = await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
        await AuditAsync(AuditActions.PontajDaysCleared, employeeIds[0].ToString(), $"{employeeIds.Count} angajați", $"{D(from)} – {D(to)}, {removed} zile șterse", cancellationToken).ConfigureAwait(false);
        if (removedBalances.Count > 0) await AuditAsync(AuditActions.PontajRecoveryFromTimesheetRemoved, employeeIds[0].ToString(), $"{employeeIds.Count} angajați",
            $"Zile șterse din pontaj: {string.Join("; ", removedBalances)}", cancellationToken).ConfigureAwait(false);
    }

    // The balances to recover that were created from a day of the timesheet (the leave of absence) inside the period, by (employee, day).
    public async Task SetDayHoursAsync(int employeeId, DateOnly day, decimal hours, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("edit", cancellationToken).ConfigureAwait(false);
        var newHours = PontajRules.CheckWorkedHours(hours);
        PontajEmployee? employee = null;
        decimal oldHours = 0;
        string? balanceNote = null;
        var difference = 0m;
        await WriteAsync(async (connection, transaction) =>
        {
            await using (var read = Command(connection, transaction, $"SELECT {EmployeeColumns} FROM pontaj_angajati WHERE id=@id", ("@id", employeeId)))
            await using (var reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
                if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) employee = ReadEmployee(reader);
            if (employee is null) throw new PontajOperationException("Angajatul nu există.");
            string mode = "";
            await using (var read = Command(connection, transaction, """
                SELECT z.hours, t.hours_mode FROM pontaj_zile z JOIN pontaj_tipuri_zi t ON t.id=z.day_type_id WHERE z.employee_id=@e AND z.work_date=@d FOR UPDATE
                """, ("@e", employeeId), ("@d", SqlDate(day))))
            await using (var reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
                if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) { oldHours = reader.GetDecimal(0); mode = reader.GetString(1); }
            if (mode != PontajHoursModes.Worked) throw new PontajOperationException("Orele se modifică numai pe o zi pontată cu un tip de ore lucrate.");
            var off = PontajRules.IsWeekend(day);
            if (!off)
            {
                await using var read = Command(connection, transaction, "SELECT 1 FROM pontaj_calendar WHERE calendar_date=@d", ("@d", SqlDate(day)));
                off = await read.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not null;
            }
            difference = off || employee.IsMonthlyNorm ? 0m : newHours - employee.NormHours;
            var existing = (await ReadSourceBalancesAsync(connection, transaction, [employeeId], day, day, cancellationToken).ConfigureAwait(false)).GetValueOrDefault((employeeId, day));
            balanceNote = await SyncHoursBalanceAsync(connection, transaction, employee, day, difference, existing, "Zi lucrată", newHours, cancellationToken).ConfigureAwait(false);
            await using var update = Command(connection, transaction, "UPDATE pontaj_zile SET hours=@h WHERE employee_id=@e AND work_date=@d", ("@h", newHours), ("@e", employeeId), ("@d", SqlDate(day)));
            await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
        await AuditAsync(AuditActions.PontajHoursEdited, employeeId.ToString(), employee!.FullName, $"{D(day)}: {H(oldHours)} → {H(newHours)} ore (norma {H(employee.NormHours)})", cancellationToken).ConfigureAwait(false);
        if (balanceNote is not null)
            await AuditAsync(difference == 0 ? AuditActions.PontajHoursBalanceRemoved : AuditActions.PontajHoursBalance, employeeId.ToString(), employee.FullName, balanceNote, cancellationToken).ConfigureAwait(false);
    }

    // A day has at most one such balance: to recover (leave of absence or hours under the norm) or extra (hours over the norm).
    private static async Task<Dictionary<(int Employee, DateOnly Day), (int Id, string State, string Kind, decimal Hours)>> ReadSourceBalancesAsync(MySqlConnection connection, MySqlTransaction transaction,
        IReadOnlyList<int> employeeIds, DateOnly from, DateOnly to, CancellationToken token)
    {
        var result = new Dictionary<(int, DateOnly), (int, string, string, decimal)>();
        await using var read = Command(connection, transaction,
            $"SELECT id, employee_id, source_date, state, kind, hours FROM pontaj_solduri WHERE source_date BETWEEN @from AND @to AND employee_id IN ({string.Join(',', employeeIds.Select(id => id.ToString(CultureInfo.InvariantCulture)))}) FOR UPDATE",
            ("@from", SqlDate(from)), ("@to", SqlDate(to)));
        await using var reader = await read.ExecuteReaderAsync(token).ConfigureAwait(false);
        while (await reader.ReadAsync(token).ConfigureAwait(false)) result[(reader.GetInt32(1), DateOnly.FromDateTime(reader.GetDateTime(2)))] = (reader.GetInt32(0), reader.GetString(3), reader.GetString(4), reader.GetDecimal(5));
        return result;
    }

    /// <summary>Brings the balance made from a day of the timesheet in line with the hours of the day: positive difference = extra worked, negative = to recover, zero = none.
    /// Returns a line for the journal, or null when nothing changed. A balance already recovered / compensated blocks the change.</summary>
    private static async Task<string?> SyncHoursBalanceAsync(MySqlConnection connection, MySqlTransaction transaction, PontajEmployee employee, DateOnly day, decimal difference,
        (int Id, string State, string Kind, decimal Hours) existing, string typeName, decimal workedHours, CancellationToken token)
    {
        var kind = difference > 0 ? PontajBalanceKinds.ExtraWorked : PontajBalanceKinds.ToRecover;
        var amount = Math.Abs(difference);
        if (existing.Id != 0 && difference != 0 && existing.Kind == kind && existing.Hours == amount) return null;
        if (existing.Id == 0 && difference == 0) return null;
        if (existing.Id != 0)
        {
            if (existing.State != PontajBalanceKinds.Open)
                throw new PontajOperationException($"Ziua {D(day)} are un sold deja {(existing.Kind == PontajBalanceKinds.ToRecover ? "recuperat" : "compensat")}; redeschide-l din Solduri înainte să schimbi ziua.");
            await using var remove = Command(connection, transaction, "DELETE FROM pontaj_solduri WHERE id=@id", ("@id", existing.Id));
            await remove.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        }
        if (difference == 0) return $"{employee.FullName} {D(day)}: {H(existing.Hours)} ore {(existing.Kind == PontajBalanceKinds.ToRecover ? "de recuperat" : "în plus")} anulate";
        await using var insert = Command(connection, transaction, """
            INSERT INTO pontaj_solduri (employee_id, kind, entry_date, hours, state, description, source_date) VALUES (@e, @k, @d, @h, 'deschis', @t, @d)
            """, ("@e", employee.Id), ("@k", kind), ("@d", SqlDate(day)), ("@h", amount), ("@t", $"{typeName} {D(day)}: {H(workedHours)} ore lucrate, norma {H(employee.NormHours)} → {H(amount)} {(difference > 0 ? "ore în plus (peste normă)" : "ore de recuperat (sub normă)")}"));
        await insert.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        return $"{employee.FullName} {D(day)}: {H(amount)} ore {(difference > 0 ? "în plus" : "de recuperat")}";
    }

    // ---- Balances ----

    public async Task<IReadOnlyList<PontajBalance>> GetBalancesAsync(string? kind = null, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("view", cancellationToken).ConfigureAwait(false);
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        var settlements = new Dictionary<int, List<PontajSettlement>>();
        await using (var command = new MySqlCommand("SELECT id, balance_id, settled_date, hours, description FROM pontaj_solduri_date ORDER BY settled_date, id", connection))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var settlement = new PontajSettlement(reader.GetInt32(0), reader.GetInt32(1), DateOnly.FromDateTime(reader.GetDateTime(2)), reader.GetDecimal(3), reader.GetString(4));
                if (!settlements.TryGetValue(settlement.BalanceId, out var list)) settlements[settlement.BalanceId] = list = [];
                list.Add(settlement);
            }
        await using var balanceCommand = Command(connection,
            "SELECT id, employee_id, kind, entry_date, hours, state, description, linked_id, source_date FROM pontaj_solduri WHERE (@kind IS NULL OR kind=@kind) ORDER BY entry_date, id", ("@kind", kind));
        await using var balances = await balanceCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<PontajBalance>();
        while (await balances.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var id = balances.GetInt32(0);
            result.Add(new(id, balances.GetInt32(1), balances.GetString(2), DateOnly.FromDateTime(balances.GetDateTime(3)), balances.GetDecimal(4), balances.GetString(5),
                balances.GetString(6), balances.IsDBNull(7) ? null : balances.GetInt32(7), settlements.TryGetValue(id, out var own) ? own : [], ReadDate(balances, 8)));
        }
        return result;
    }

    private static (string Add, string Edit, string Delete, string Label) Names(string kind) => kind == PontajBalanceKinds.ToRecover
        ? (AuditActions.PontajToRecoverAdded, AuditActions.PontajToRecoverEdited, AuditActions.PontajToRecoverDeleted, "de recuperat")
        : (AuditActions.PontajExtraAdded, AuditActions.PontajExtraEdited, AuditActions.PontajExtraDeleted, "lucrat în plus");

    private static void CheckKind(string kind)
    {
        if (kind != PontajBalanceKinds.ToRecover && kind != PontajBalanceKinds.ExtraWorked) throw new PontajOperationException("Tip de sold necunoscut.");
    }

    private async Task<string> EmployeeNameAsync(MySqlConnection connection, MySqlTransaction? transaction, int employeeId, CancellationToken token)
    {
        await using var command = Command(connection, transaction, "SELECT last_name, first_name FROM pontaj_angajati WHERE id=@id", ("@id", employeeId));
        await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        if (!await reader.ReadAsync(token).ConfigureAwait(false)) throw new PontajOperationException("Angajatul nu mai există.");
        return $"{reader.GetString(0)} {reader.GetString(1)}".Trim();
    }

    public async Task<int> AddBalanceAsync(int employeeId, string kind, DateOnly from, DateOnly to, decimal hours, string description, CancellationToken cancellationToken = default)
    {
        CheckKind(kind);
        await EnsureAsync("add", cancellationToken).ConfigureAwait(false);
        var days = PontajRules.Days(from, to).ToList();
        var checkedHours = PontajRules.CheckHours(hours);
        var text = PontajRules.Optional(description, 500);
        string name = "";
        await WriteAsync(async (connection, transaction) =>
        {
            name = await EmployeeNameAsync(connection, transaction, employeeId, cancellationToken).ConfigureAwait(false);
            foreach (var day in days)
            {
                await using var insert = Command(connection, transaction,
                    "INSERT INTO pontaj_solduri (employee_id, kind, entry_date, hours, state, description) VALUES (@e, @k, @d, @h, 'deschis', @t)",
                    ("@e", employeeId), ("@k", kind), ("@d", SqlDate(day)), ("@h", checkedHours), ("@t", text));
                await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            return true;
        }, cancellationToken).ConfigureAwait(false);
        await AuditAsync(Names(kind).Add, employeeId.ToString(), name, $"{days.Count} zile {Names(kind).Label}, {D(from)} – {D(to)}, {H(checkedHours)} ore pe zi{(text.Length > 0 ? $"; {text}" : "")}", cancellationToken).ConfigureAwait(false);
        return days.Count;
    }

    public async Task<PontajBalance> UpdateBalanceAsync(PontajBalance balance, DateOnly date, decimal hours, string description, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("edit", cancellationToken).ConfigureAwait(false);
        var checkedHours = PontajRules.CheckHours(hours);
        var text = PontajRules.Optional(description, 500);
        string name = "";
        await WriteAsync(async (connection, transaction) =>
        {
            name = await EmployeeNameAsync(connection, transaction, balance.EmployeeId, cancellationToken).ConfigureAwait(false);
            await using var update = Command(connection, transaction,
                "UPDATE pontaj_solduri SET entry_date=@d, hours=@h, description=@t WHERE id=@id AND state='deschis'",
                ("@d", SqlDate(date)), ("@h", checkedHours), ("@t", text), ("@id", balance.Id));
            if (await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1) throw new PontajOperationException("Înregistrarea nu mai este deschisă; redeschide-o pentru a o modifica.");
            return true;
        }, cancellationToken).ConfigureAwait(false);
        await AuditAsync(Names(balance.Kind).Edit, balance.Id.ToString(), name,
            $"Data: {D(balance.Date)} → {D(date)}; ore: {H(balance.Hours)} → {H(checkedHours)}; descriere: „{balance.Description}” → „{text}”", cancellationToken).ConfigureAwait(false);
        return balance with { Date = date, Hours = checkedHours, Description = text };
    }

    public async Task DeleteBalanceAsync(PontajBalance balance, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("delete", cancellationToken).ConfigureAwait(false);
        string name = "";
        await WriteAsync(async (connection, transaction) =>
        {
            name = await EmployeeNameAsync(connection, transaction, balance.EmployeeId, cancellationToken).ConfigureAwait(false);
            await using (var unlink = Command(connection, transaction, "UPDATE pontaj_solduri SET linked_id=NULL WHERE linked_id=@id", ("@id", balance.Id)))
                await unlink.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            await using var delete = Command(connection, transaction, "DELETE FROM pontaj_solduri WHERE id=@id", ("@id", balance.Id));
            await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
        await AuditRecorder.RecordActionAsync(auditTrail, accessControl, AuditEntities.Timesheet, Names(balance.Kind).Delete, balance.Id.ToString(), name,
            $"{D(balance.Date)}, {H(balance.Hours)} ore, {PontajBalanceKinds.StateLabel(balance.Kind, balance.State)}", string.Empty, cancellationToken).ConfigureAwait(false);
    }

    public async Task SettleBalanceAsync(PontajBalance balance, IReadOnlyList<(DateOnly Date, decimal Hours)> dates, string description, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("edit", cancellationToken).ConfigureAwait(false);
        if (dates.Count == 0) throw new PontajOperationException("Adaugă cel puțin o dată.");
        var text = PontajRules.Optional(description, 500);
        foreach (var (_, hours) in dates) PontajRules.CheckHours(hours);
        string name = "";
        await WriteAsync(async (connection, transaction) =>
        {
            name = await EmployeeNameAsync(connection, transaction, balance.EmployeeId, cancellationToken).ConfigureAwait(false);
            await using (var close = Command(connection, transaction, "UPDATE pontaj_solduri SET state='inchis', description=@t WHERE id=@id AND state='deschis'",
                ("@t", text.Length > 0 ? text : balance.Description), ("@id", balance.Id)))
                if (await close.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 1) throw new PontajOperationException("Înregistrarea nu mai este deschisă.");
            foreach (var (date, hours) in dates)
            {
                await using var insert = Command(connection, transaction,
                    "INSERT INTO pontaj_solduri_date (balance_id, settled_date, hours, description) VALUES (@b, @d, @h, @t)",
                    ("@b", balance.Id), ("@d", SqlDate(date)), ("@h", PontajRules.CheckHours(hours)), ("@t", text));
                await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            return true;
        }, cancellationToken).ConfigureAwait(false);
        await AuditAsync(balance.Kind == PontajBalanceKinds.ToRecover ? AuditActions.PontajRecovered : AuditActions.PontajCompensated, balance.Id.ToString(), name,
            $"Ziua {D(balance.Date)} ({H(balance.Hours)} ore); datele: {string.Join(", ", dates.Select(item => $"{D(item.Date)} ({H(item.Hours)} ore)"))}{(text.Length > 0 ? $"; {text}" : "")}", cancellationToken).ConfigureAwait(false);
    }

    public async Task ReopenBalanceAsync(PontajBalance balance, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("edit", cancellationToken).ConfigureAwait(false);
        string name = "";
        await WriteAsync(async (connection, transaction) =>
        {
            name = await EmployeeNameAsync(connection, transaction, balance.EmployeeId, cancellationToken).ConfigureAwait(false);
            var ids = new List<int> { balance.Id };
            if (balance.LinkedId is { } linked) ids.Add(linked);
            foreach (var id in ids)
            {
                await using (var delete = Command(connection, transaction, "DELETE FROM pontaj_solduri_date WHERE balance_id=@id", ("@id", id)))
                    await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                await using var open = Command(connection, transaction, "UPDATE pontaj_solduri SET state='deschis', linked_id=NULL WHERE id=@id", ("@id", id));
                await open.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            return true;
        }, cancellationToken).ConfigureAwait(false);
        await AuditAsync(balance.Kind == PontajBalanceKinds.ToRecover ? AuditActions.PontajRecoveryReopened : AuditActions.PontajCompensationReopened, balance.Id.ToString(), name,
            $"Ziua {D(balance.Date)} ({H(balance.Hours)} ore) redeschisă{(balance.LinkedId is not null ? " împreună cu înregistrarea legată" : "")}", cancellationToken).ConfigureAwait(false);
    }

    public async Task LinkBalancesAsync(PontajBalance extra, PontajBalance toRecover, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("edit", cancellationToken).ConfigureAwait(false);
        if (extra.Kind != PontajBalanceKinds.ExtraWorked || toRecover.Kind != PontajBalanceKinds.ToRecover) throw new PontajOperationException("Leagă o zi lucrată în plus de o zi de recuperat.");
        if (extra.EmployeeId != toRecover.EmployeeId) throw new PontajOperationException("Cele două zile trebuie să aparțină aceluiași angajat.");
        string name = "";
        await WriteAsync(async (connection, transaction) =>
        {
            name = await EmployeeNameAsync(connection, transaction, extra.EmployeeId, cancellationToken).ConfigureAwait(false);
            await using var update = Command(connection, transaction,
                "UPDATE pontaj_solduri SET state='inchis', linked_id=CASE id WHEN @a THEN @b ELSE @a END WHERE id IN (@a, @b) AND state='deschis'",
                ("@a", extra.Id), ("@b", toRecover.Id));
            if (await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) != 2) throw new PontajOperationException("Ambele zile trebuie să fie deschise.");
            return true;
        }, cancellationToken).ConfigureAwait(false);
        await AuditAsync(AuditActions.PontajBalancesLinked, extra.Id.ToString(), name,
            $"Zi lucrată în plus {D(extra.Date)} ({H(extra.Hours)} ore) legată de zi de recuperat {D(toRecover.Date)} ({H(toRecover.Hours)} ore); ambele închise", cancellationToken).ConfigureAwait(false);
    }

    // ---- Leave ----

    private const decimal DefaultLeaveDays = 21m;

    private async Task<Dictionary<(int Employee, int Year), PontajLeaveRow>> ReadLeaveRowsAsync(MySqlConnection connection, MySqlTransaction? transaction, CancellationToken token)
    {
        var rows = new Dictionary<(int, int), PontajLeaveRow>();
        await using var read = Command(connection, transaction, "SELECT employee_id, leave_year, entitlement_days, manual_used_days, manual_carry_days FROM pontaj_concediu_an");
        await using var reader = await read.ExecuteReaderAsync(token).ConfigureAwait(false);
        while (await reader.ReadAsync(token).ConfigureAwait(false))
            rows[(reader.GetInt32(0), reader.GetInt32(1))] = new(reader.GetDecimal(2), reader.GetDecimal(3), reader.IsDBNull(4) ? null : reader.GetDecimal(4));
        return rows;
    }

    public async Task<IReadOnlyList<PontajLeaveSummary>> GetLeaveAsync(int year, int? employeeId = null, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("view", cancellationToken).ConfigureAwait(false);
        if (year < 2000 || year > 2100) throw new PontajOperationException("Alege un an între 2000 și 2100.");
        var employees = (await GetEmployeesAsync(cancellationToken).ConfigureAwait(false))
            .Where(employee => (employeeId is { } only ? employee.Id == only : employee.Active) && (employee.HireDate is null || employee.HireDate.Value.Year <= year) && (employee.EndDate is null || employee.EndDate.Value.Year >= year)).ToList();
        var types = await GetDayTypesAsync(cancellationToken).ConfigureAwait(false);
        Dictionary<(int Employee, int Year), PontajLeaveRow> rows;
        var excluded = new HashSet<(int, DateOnly)>();
        var seeded = new List<string>();
        await using (var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false))
        {
            rows = await ReadLeaveRowsAsync(connection, null, cancellationToken).ConfigureAwait(false);
            // The employees that have no entitlement for the year yet (the ones added before the leave existed) get the one of the previous year, or the legal minimum of 21 days to be checked.
            var missing = year <= DateTime.Today.Year ? employees.Where(employee => !rows.ContainsKey((employee.Id, year))).ToList() : [];
            if (missing.Count > 0)
            {
                await WriteAsync(async (write, transaction) =>
                {
                    foreach (var employee in missing)
                    {
                        var days = rows.TryGetValue((employee.Id, year - 1), out var previous) ? previous.Entitlement : DefaultLeaveDays;
                        await using var insert = Command(write, transaction, "INSERT IGNORE INTO pontaj_concediu_an (employee_id, leave_year, entitlement_days) VALUES (@e, @y, @d)",
                            ("@e", employee.Id), ("@y", year), ("@d", days));
                        await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                        rows[(employee.Id, year)] = new(days, 0m, null);
                        seeded.Add($"{employee.FullName} {H(days)}");
                    }
                    return true;
                }, cancellationToken).ConfigureAwait(false);
            }
            await using var read = Command(connection, null, "SELECT employee_id, work_date FROM pontaj_concediu_exclus");
            await using var reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) excluded.Add((reader.GetInt32(0), DateOnly.FromDateTime(reader.GetDateTime(1))));
        }
        if (seeded.Count > 0)
            await AuditAsync(AuditActions.PontajLeaveEntitlementSet, "0", $"{seeded.Count} angajați", $"An {year}, zile de concediu stabilite implicit (de verificat): {string.Join("; ", seeded)}", cancellationToken).ConfigureAwait(false);
        var firstYear = rows.Count == 0 ? year : Math.Min(year, rows.Keys.Min(key => key.Year));
        var days2 = await GetDaysAsync(new DateOnly(firstYear, 1, 1), new DateOnly(year, 12, 31), null, cancellationToken).ConfigureAwait(false);
        var calendar = new Dictionary<DateOnly, string>();
        for (var y = firstYear; y <= year; y++) foreach (var day in await GetCalendarAsync(y, cancellationToken).ConfigureAwait(false)) calendar[day.Date] = day.Name;
        var balances = await GetBalancesAsync(PontajBalanceKinds.ToRecover, cancellationToken).ConfigureAwait(false);
        return PontajLeaveRules.Summarize(employees, year, rows, days2, types, calendar, excluded, balances);
    }

    public async Task<decimal?> GetLeaveEntitlementAsync(int employeeId, int year, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("view", cancellationToken).ConfigureAwait(false);
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var command = Command(connection, "SELECT entitlement_days FROM pontaj_concediu_an WHERE employee_id=@e AND leave_year=@y", ("@e", employeeId), ("@y", year));
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return value is null or DBNull ? null : Convert.ToDecimal(value, CultureInfo.InvariantCulture);
    }

    public async Task SaveLeaveEntitlementAsync(int employeeId, int year, decimal days, CancellationToken cancellationToken = default)
    {
        var before = await GetLeaveEntitlementAsync(employeeId, year, cancellationToken).ConfigureAwait(false);
        await EnsureAsync(before is null ? "add" : "edit", cancellationToken).ConfigureAwait(false);
        var value = PontajLeaveRules.CheckDays(days, $"Zilele de concediu pe an trebuie să fie între 0 și {PontajLeaveRules.MaximumDays:0}.");
        string name = "";
        await WriteAsync(async (connection, transaction) =>
        {
            name = await EmployeeNameAsync(connection, transaction, employeeId, cancellationToken).ConfigureAwait(false);
            await using var upsert = Command(connection, transaction, """
                INSERT INTO pontaj_concediu_an (employee_id, leave_year, entitlement_days) VALUES (@e, @y, @d)
                ON DUPLICATE KEY UPDATE entitlement_days=VALUES(entitlement_days)
                """, ("@e", employeeId), ("@y", year), ("@d", value));
            await upsert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
        if (before != value)
            await AuditAsync(AuditActions.PontajLeaveEntitlementSet, employeeId.ToString(), name, $"An {year}: zile de concediu pe an {(before is null ? "-" : H(before.Value))} → {H(value)}", cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveLeaveManualAsync(int employeeId, int year, decimal usedDays, decimal? carriedDays, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("edit", cancellationToken).ConfigureAwait(false);
        if (year != DateTime.Today.Year) throw new PontajOperationException("Zilele introduse manual se pot modifica numai pentru anul în curs.");
        var used = PontajLeaveRules.CheckDays(usedDays, $"Zilele efectuate trebuie să fie între 0 și {PontajLeaveRules.MaximumDays:0}.");
        decimal? carried = carriedDays is { } value ? PontajLeaveRules.CheckDays(value, $"Zilele reportate trebuie să fie între 0 și {PontajLeaveRules.MaximumDays:0}.") : null;
        string name = "";
        PontajLeaveRow? before = null;
        await WriteAsync(async (connection, transaction) =>
        {
            name = await EmployeeNameAsync(connection, transaction, employeeId, cancellationToken).ConfigureAwait(false);
            await using (var read = Command(connection, transaction, "SELECT entitlement_days, manual_used_days, manual_carry_days FROM pontaj_concediu_an WHERE employee_id=@e AND leave_year=@y FOR UPDATE", ("@e", employeeId), ("@y", year)))
            await using (var reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
                if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) before = new(reader.GetDecimal(0), reader.GetDecimal(1), reader.IsDBNull(2) ? null : reader.GetDecimal(2));
            if (before is null) throw new PontajOperationException("Stabilește mai întâi zilele de concediu pe an ale angajatului.");
            await using var update = Command(connection, transaction, "UPDATE pontaj_concediu_an SET manual_used_days=@u, manual_carry_days=@c WHERE employee_id=@e AND leave_year=@y",
                ("@u", used), ("@c", carried), ("@e", employeeId), ("@y", year));
            await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
        if (before!.ManualUsed != used || before.ManualCarry != carried)
            await AuditAsync(AuditActions.PontajLeaveManualSet, employeeId.ToString(), name,
                $"An {year}: zile efectuate introduse manual {H(before.ManualUsed)} → {H(used)}; zile reportate introduse manual {(before.ManualCarry is null ? "calculate" : H(before.ManualCarry.Value))} → {(carried is null ? "calculate" : H(carried.Value))}", cancellationToken).ConfigureAwait(false);
    }

    public async Task SetLeaveExcludedAsync(int employeeId, DateOnly date, bool excluded, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("edit", cancellationToken).ConfigureAwait(false);
        string name = "";
        await WriteAsync(async (connection, transaction) =>
        {
            name = await EmployeeNameAsync(connection, transaction, employeeId, cancellationToken).ConfigureAwait(false);
            await using var command = Command(connection, transaction, excluded
                ? "INSERT IGNORE INTO pontaj_concediu_exclus (employee_id, work_date) VALUES (@e, @d)"
                : "DELETE FROM pontaj_concediu_exclus WHERE employee_id=@e AND work_date=@d", ("@e", employeeId), ("@d", SqlDate(date)));
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
        await AuditAsync(excluded ? AuditActions.PontajLeaveExcluded : AuditActions.PontajLeaveIncluded, employeeId.ToString(), name,
            $"Ziua lucrată {D(date)}: {(excluded ? "plătită, nu compensată cu zi de concediu" : "compensată cu o zi de concediu")}", cancellationToken).ConfigureAwait(false);
    }

    // ---- Calendar ----

    public async Task<IReadOnlyList<PontajCalendarDay>> GetCalendarAsync(int year, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("view", cancellationToken).ConfigureAwait(false);
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        await using var command = Command(connection, "SELECT id, calendar_date, name, day_type_id, generated FROM pontaj_calendar WHERE YEAR(calendar_date)=@y ORDER BY calendar_date",
            ("@y", year));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<PontajCalendarDay>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            result.Add(new(reader.GetInt32(0), DateOnly.FromDateTime(reader.GetDateTime(1)), reader.GetString(2), reader.GetInt32(3), reader.GetBoolean(4)));
        return result;
    }

    public async Task<int> GenerateHolidaysAsync(int year, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("add", cancellationToken).ConfigureAwait(false);
        if (year is < 2000 or > 2099) throw new PontajOperationException("Anul trebuie să fie între 2000 și 2099.");
        var added = 0;
        await WriteAsync(async (connection, transaction) =>
        {
            int? typeId = null;
            await using (var read = Command(connection, transaction, "SELECT id FROM pontaj_tipuri_zi WHERE code='SL' AND active=1"))
            {
                var value = await read.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                if (value is not null and not DBNull) typeId = Convert.ToInt32(value);
            }
            if (typeId is null) throw new PontajOperationException("Adaugă sau reactivează tipul de zi „Sărbătoare legală” (cod SL) înainte de generare.");
            foreach (var (date, name) in PontajRules.LegalHolidays(year))
            {
                await using var insert = Command(connection, transaction,
                    "INSERT IGNORE INTO pontaj_calendar (calendar_date, name, day_type_id, generated) VALUES (@d, @n, @t, 1)", ("@d", SqlDate(date)), ("@n", name), ("@t", typeId));
                added += await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            return true;
        }, cancellationToken).ConfigureAwait(false);
        await AuditAsync(AuditActions.PontajHolidaysGenerated, year.ToString(), $"Anul {year}", $"{added} sărbători legale adăugate în calendar", cancellationToken).ConfigureAwait(false);
        return added;
    }

    public async Task<PontajCalendarDay> SaveCalendarDayAsync(PontajCalendarDay day, CancellationToken cancellationToken = default)
    {
        var isNew = day.Id == 0;
        await EnsureAsync(isNew ? "add" : "edit", cancellationToken).ConfigureAwait(false);
        var name = PontajRules.Required(day.Name, "Completează denumirea zilei.", 150);
        var saved = await WriteAsync(async (connection, transaction) =>
        {
            if (isNew)
            {
                await using var insert = Command(connection, transaction, "INSERT INTO pontaj_calendar (calendar_date, name, day_type_id, generated) VALUES (@d, @n, @t, 0)",
                    ("@d", SqlDate(day.Date)), ("@n", name), ("@t", day.DayTypeId));
                await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                return day with { Id = checked((int)insert.LastInsertedId), Name = name, Generated = false };
            }
            await using var update = Command(connection, transaction, "UPDATE pontaj_calendar SET calendar_date=@d, name=@n, day_type_id=@t WHERE id=@id",
                ("@d", SqlDate(day.Date)), ("@n", name), ("@t", day.DayTypeId), ("@id", day.Id));
            await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return day with { Name = name };
        }, cancellationToken).ConfigureAwait(false);
        await AuditAsync(isNew ? AuditActions.PontajCalendarDayAdded : AuditActions.PontajCalendarDayEdited, saved.Id.ToString(), saved.Name, $"{D(saved.Date)}: {saved.Name}", cancellationToken).ConfigureAwait(false);
        return saved;
    }

    public async Task DeleteCalendarDayAsync(PontajCalendarDay day, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("delete", cancellationToken).ConfigureAwait(false);
        await WriteAsync(async (connection, transaction) =>
        {
            await using var delete = Command(connection, transaction, "DELETE FROM pontaj_calendar WHERE id=@id", ("@id", day.Id));
            await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
        await AuditRecorder.RecordActionAsync(auditTrail, accessControl, AuditEntities.Timesheet, AuditActions.PontajCalendarDayDeleted, day.Id.ToString(), day.Name,
            $"{D(day.Date)}: {day.Name}", string.Empty, cancellationToken).ConfigureAwait(false);
    }

    public async Task RecordSheetAsync(string action, string details, CancellationToken cancellationToken = default)
    {
        await EnsureAsync("export", cancellationToken).ConfigureAwait(false);
        await AuditAsync(action, "0", "Foi de pontaj", details, cancellationToken).ConfigureAwait(false);
    }
}
