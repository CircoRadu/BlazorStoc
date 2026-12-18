using Microsoft.Extensions.Configuration;
using MySqlConnector;
using BlazorStoc.Services;

namespace BlazorStoc.Checks;

public static partial class MariaExtendedChecks
{
    // ---- Objectives of a beneficiary (PROP-0074) ------------------------------------------------------------------------------------
    private static async Task ObjectivesAsync(IConfiguration configuration, IAccessControl admin, IAuditTrail audit, MySqlConnection probe)
    {
        var suffix = Suffix();
        // Left over by an interrupted earlier run: an active type would make the application create its project for every beneficiary.
        await ExecuteAsync(probe, "DELETE FROM projects WHERE mandatory_type_id IN (SELECT id FROM beneficiary_project_types WHERE name LIKE 'Ext Obiective Tip%')");
        await ExecuteAsync(probe, "DELETE FROM beneficiary_project_types WHERE name LIKE 'Ext Obiective Tip%'");
        var beneficiaries = new MariaBeneficiaryRepository(configuration, admin, audit);
        var objectives = new MariaObjectiveRepository(configuration, admin, audit);
        var projects = new MariaProjectRepository(configuration, new TestWebHostEnvironment(Path.GetTempPath()), admin, audit);
        async Task<long> Count(string sql, params (string, object)[] parameters) => await ScalarLongAsync(probe, sql, parameters);
        var since = DateTime.UtcNow;
        await Task.Delay(30);
        var owner = await beneficiaries.CreateAsync(Legal($"Ext Obiective {suffix} SRL", "RO" + Random.Shared.Next(50000000, 59999999)));
        async Task<int> Events(string action) => (await audit.GetEventsAsync()).Count(item => item.TimestampUtc > since && item.EntityType == AuditEntities.Beneficiary && AuditActions.Normalize(item.Action) == action
            && item.EntityId == owner.Id.ToString() || item.TimestampUtc > since && item.EntityType == AuditEntities.Project && AuditActions.Normalize(item.Action) == action);
        var ownerDeleted = false;
        try
        {
            // An objective: required name, optional address and coordinates, unique name per beneficiary.
            await Rejects<ProjectOperationException>(() => objectives.CreateAsync(owner.Id, new ObjectiveInput { Name = "  " }), "An objective without a name is refused");
            await Rejects<ProjectOperationException>(() => objectives.CreateAsync(owner.Id, new ObjectiveInput { Name = "Scoala", CoordinatesText = "abc" }), "Wrong coordinates are refused");
            var school = await objectives.CreateAsync(owner.Id, new ObjectiveInput { Name = "Scoala Lunca", Address = "Strada Scolii 1", CoordinatesText = "45.7489, 21.2087" });
            var hall = await objectives.CreateAsync(owner.Id, new ObjectiveInput { Name = "Hala" });
            Check(school.Id > 0 && school.Address == "Strada Scolii 1" && school.HasCoordinates && school.Latitude == 45.7489m && !school.IsDefault
                  && hall.Address.Length == 0 && !hall.HasCoordinates, "An objective is saved with its name and, when given, its address and GPS coordinates");
            await Rejects<ProjectOperationException>(() => objectives.CreateAsync(owner.Id, new ObjectiveInput { Name = " scoala lunca " }), "Two objectives of one beneficiary cannot share a name");
            await Rejects<MySqlException>(() => ExecuteAsync(probe, "UPDATE beneficiary_objectives SET latitude=1 WHERE id=@id", ("@id", hall.Id)), "The database refuses coordinates with only one of the two values");

            // A project needs an objective of ITS beneficiary.
            await Rejects<ProjectOperationException>(() => projects.CreateAsync(new ProjectInput { BeneficiaryId = owner.Id, Name = "Fara obiectiv" }), "A project cannot be created without an objective");
            var other = await beneficiaries.CreateAsync(Legal($"Ext Obiective Alt {suffix} SRL", "RO" + Random.Shared.Next(50000000, 59999999)));
            var foreign = await objectives.CreateAsync(other.Id, new ObjectiveInput { Name = "Strain" });
            await Rejects<ProjectOperationException>(() => projects.CreateAsync(new ProjectInput { BeneficiaryId = owner.Id, ObjectiveId = foreign.Id, Name = "Alt beneficiar" }), "An objective of another beneficiary cannot be used");
            var wiring = await projects.CreateAsync(new ProjectInput { BeneficiaryId = owner.Id, ObjectiveId = school.Id, Name = "Instalatie electrica" });
            Check(wiring.ObjectiveId == school.Id && wiring.ObjectiveName == "Scoala Lunca" && wiring.DisplayName == "Instalatie electrica — Scoala Lunca"
                  && (await projects.GetAsync(wiring.Id))!.DisplayName == wiring.DisplayName, "A project belongs to its objective and its name is shown as project plus objective");
            // The name of a project is unique inside the objective, not inside the beneficiary.
            await Rejects<ProjectOperationException>(() => projects.CreateAsync(new ProjectInput { BeneficiaryId = owner.Id, ObjectiveId = school.Id, Name = " INSTALATIE   electrica " }), "A project name is unique inside its objective");
            var wiringHall = await projects.CreateAsync(new ProjectInput { BeneficiaryId = owner.Id, ObjectiveId = hall.Id, Name = "Instalatie electrica" });
            Check(wiringHall.Id != wiring.Id && wiringHall.ObjectiveId == hall.Id, "The same project name can be used at another objective of the same beneficiary");

            // Editing an objective keeps the projects current (no false conflict); the journal names the operations.
            var renamed = await objectives.UpdateAsync(school, new ObjectiveInput { Name = "Scoala Lunca nr. 1", Address = "Strada Scolii 1", CoordinatesText = "45.7489, 21.2087" });
            await Rejects<ProjectOperationException>(() => objectives.UpdateAsync(school, ObjectiveInput.From(school)), "Editing an objective from a stale copy is refused");
            var afterRename = await projects.GetAsync(wiring.Id);
            Check(renamed.Version == school.Version + 1 && afterRename!.DisplayName == "Instalatie electrica — Scoala Lunca nr. 1", "Renaming an objective changes the shown name of its projects");
            var edited = await projects.UpdateAsync(wiring, new ProjectInput { BeneficiaryId = owner.Id, ObjectiveId = school.Id, Name = "Instalatie electrica", Observations = "Etapa 1", Reason = "Observatii" });
            Check(edited.Version == wiring.Version + 1, "A project read before its objective was renamed can still be edited (the label is not part of the comparison)");

            // Moving a project to another objective.
            await Rejects<ProjectOperationException>(() => projects.UpdateAsync(edited, new ProjectInput { BeneficiaryId = owner.Id, ObjectiveId = hall.Id, Name = "Instalatie electrica", Reason = "Mutare" }), "Moving a project to an objective that already has a project of the same name is refused");
            var moved = await projects.UpdateAsync(edited, new ProjectInput { BeneficiaryId = owner.Id, ObjectiveId = hall.Id, Name = "Instalatie electrica noua", Observations = "Etapa 1", Reason = "Mutare pe alt obiectiv" });
            Check(moved.ObjectiveId == hall.Id && moved.DisplayName == "Instalatie electrica noua — Hala", "A project can be moved to another objective of its beneficiary");
            Check(await Events(AuditActions.CreateObjective) == 2 && await Events(AuditActions.EditObjective) == 1 && await Events(AuditActions.ChangeProjectObjective) == 1,
                "The journal records the objective operations under their own names (adding, editing, moving a project)");

            // Deleting an objective: only without projects.
            await Rejects<ProjectOperationException>(() => objectives.DeleteAsync(hall), "An objective with projects cannot be deleted");
            var spare = await objectives.CreateAsync(owner.Id, new ObjectiveInput { Name = "Fara proiecte" });
            await objectives.DeleteAsync(spare);
            Check(await Count("SELECT COUNT(*) FROM beneficiary_objectives WHERE id=@id", ("@id", spare.Id)) == 0 && await Events(AuditActions.DeleteObjective) == 1, "An objective without projects is deleted and the deletion is journaled");

            // The projects that existed before objectives get the "General" objective from the application, and it is not shown next to their names.
            await ExecuteAsync(probe, "INSERT INTO projects(beneficiary_id,name,normalized_name,observations,version,created_utc,updated_utc) VALUES(@b,'Proiect vechi',@n,'',0,'2026-01-01T00:00:00.0000000Z','2026-01-01T00:00:00.0000000Z')", ("@b", owner.Id), ("@n", ProjectRules.NormalizedName("Proiect vechi")));
            Check(await Count("SELECT COUNT(*) FROM projects WHERE beneficiary_id=@b AND objective_id IS NULL AND mandatory_type_id IS NULL", ("@b", owner.Id)) == 1, "(setup) a project without an objective exists, like one from before the migration");
            // A mandatory project (Nomenclator -> Proiecte obligatorii) is made by the application without an objective and never gets one.
            await ExecuteAsync(probe, "INSERT INTO beneficiary_project_types(name,name_key,active,sort_order,version,created_utc,updated_utc) VALUES(@name,@key,0,9999,0,'2026-01-01T00:00:00.0000000Z','2026-01-01T00:00:00.0000000Z')", ("@name", $"Ext Obiective Tip {suffix}"), ("@key", $"EXT OBIECTIVE TIP {suffix}".ToUpperInvariant()));
            var typeId = await Count("SELECT id FROM beneficiary_project_types WHERE name=@name", ("@name", $"Ext Obiective Tip {suffix}"));
            await ExecuteAsync(probe, "INSERT INTO projects(beneficiary_id,name,normalized_name,observations,version,created_utc,updated_utc,mandatory_type_id) VALUES(@b,@name,@n,'',0,'2026-01-01T00:00:00.0000000Z','2026-01-01T00:00:00.0000000Z',@type)", ("@b", owner.Id), ("@name", $"Ext Obiective Tip {suffix}"), ("@n", ProjectRules.NormalizedName($"Ext Obiective Tip {suffix}")), ("@type", typeId));
            typeof(MariaObjectiveRepository).GetField("defaultsEnsured", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.SetValue(null, false);
            var listed = await objectives.GetForBeneficiaryAsync(owner.Id);
            var general = listed.SingleOrDefault(item => item.IsDefault);
            var old = (await projects.GetForBeneficiaryAsync(owner.Id)).Single(item => item.Name == "Proiect vechi");
            Check(general is { Name: "General" } && listed[0].IsDefault && old.ObjectiveId == general.Id && old.DisplayName == "Proiect vechi" && await Count("SELECT COUNT(*) FROM projects WHERE objective_id IS NULL AND mandatory_type_id IS NULL AND beneficiary_id=@b", ("@b", owner.Id)) == 0,
                "A project from before objectives is linked to the \"General\" objective, listed first, and its name is shown without it");
            Check(await Count("SELECT COUNT(*) FROM projects WHERE beneficiary_id=@b AND objective_id IS NULL AND mandatory_type_id IS NOT NULL", ("@b", owner.Id)) >= 1
                  && (await projects.GetForBeneficiaryAsync(owner.Id)).Where(item => item.IsMandatory).All(item => item.ObjectiveId == 0 && item.DisplayName == item.Name),
                "A mandatory project is not given the \"General\" objective: it stays without one");
            var mandatory = (await projects.GetForBeneficiaryAsync(owner.Id)).Single(item => item.IsMandatory && item.Name.StartsWith("Ext Obiective Tip"));
            var mandatoryEdited = await projects.UpdateAsync(mandatory, new ProjectInput { BeneficiaryId = owner.Id, NoObjective = true, Name = mandatory.Name, Observations = "Notita", Reason = "Observatii" });
            Check(mandatoryEdited.ObjectiveId == 0 && mandatoryEdited.IsMandatory && await Count("SELECT COUNT(*) FROM projects WHERE id=@id AND objective_id IS NULL", ("@id", mandatory.Id)) == 1, "A mandatory project can be edited without an objective");
            await Rejects<ProjectOperationException>(() => projects.CreateAsync(new ProjectInput { BeneficiaryId = owner.Id, ObjectiveId = general!.Id, Name = "Nou pe General" }), "A new project cannot be put on the \"General\" objective");
            await Rejects<ProjectOperationException>(() => projects.UpdateAsync(moved, new ProjectInput { BeneficiaryId = owner.Id, ObjectiveId = general!.Id, Name = moved.Name, Observations = moved.Observations, Reason = "Mutare pe General" }), "A project cannot be moved onto the \"General\" objective");
            var staysOnGeneral = await projects.UpdateAsync(old, new ProjectInput { BeneficiaryId = owner.Id, ObjectiveId = general!.Id, Name = "Proiect vechi", Observations = "Notita", Reason = "Observatii" });
            Check(staysOnGeneral.ObjectiveId == general.Id, "A project that is already on the \"General\" objective can still be edited there");
            var generalRenamed = await objectives.UpdateAsync(general!, new ObjectiveInput { Name = "Cladirea B" });
            Check(!generalRenamed.IsDefault && (await projects.GetAsync(old.Id))!.DisplayName == "Proiect vechi — Cladirea B", "Giving the \"General\" objective a real name makes it an ordinary objective, shown next to the project names");
            var viaImport = await projects.CreateAsync(new ProjectInput { UseGeneralObjective = true, BeneficiaryId = owner.Id, Name = "Din oferta" });
            Check(viaImport.ObjectiveName == "General" && viaImport.DisplayName == "Din oferta", "Code that creates a project without a person choosing (the offer import) uses the beneficiary's \"General\" objective");

            // A project can be linked to an existing work point of the beneficiary instead of an objective (exactly one of the two); work points are never created here.
            await ExecuteAsync(probe, "INSERT INTO beneficiary_work_points(beneficiary_id,name,address,normalized_address,version) VALUES(@b,'Punct Ext Obiective','Strada Test 5','STRADA TEST 5',0)", ("@b", owner.Id));
            var workPointId = (int)await Count("SELECT id FROM beneficiary_work_points WHERE beneficiary_id=@b AND name='Punct Ext Obiective'", ("@b", owner.Id));
            await ExecuteAsync(probe, "INSERT INTO beneficiary_work_points(beneficiary_id,name,address,normalized_address,version) VALUES(@b,'Punct Strain','Strada Alta 1','STRADA ALTA 1',0)", ("@b", other.Id));
            var foreignWorkPointId = (int)await Count("SELECT id FROM beneficiary_work_points WHERE beneficiary_id=@b AND name='Punct Strain'", ("@b", other.Id));
            var onPoint = await projects.CreateAsync(new ProjectInput { BeneficiaryId = owner.Id, WorkPointId = workPointId, Name = "Lucrare la punct" });
            Check(onPoint.WorkPointId == workPointId && onPoint.ObjectiveId == 0 && onPoint.DisplayName == "Lucrare la punct — Punct Ext Obiective"
                  && await Count("SELECT COUNT(*) FROM projects WHERE id=@id AND objective_id IS NULL AND work_point_id=@w", ("@id", onPoint.Id), ("@w", workPointId)) == 1,
                "A new project can be linked to an existing work point of the beneficiary; its name is shown with the work point");
            Check((await projects.GetForBeneficiaryAsync(owner.Id)).Single(item => item.Id == onPoint.Id).WorkPointName == "Punct Ext Obiective", "The project list carries the work point name");
            await Rejects<ProjectOperationException>(() => projects.CreateAsync(new ProjectInput { BeneficiaryId = owner.Id, WorkPointId = workPointId, Name = " LUCRARE la punct " }), "The name of a project is unique inside its work point");
            await Rejects<ProjectOperationException>(() => projects.CreateAsync(new ProjectInput { BeneficiaryId = owner.Id, WorkPointId = foreignWorkPointId, Name = "Punct strain" }), "A work point of another beneficiary cannot be chosen");
            await Rejects<ProjectOperationException>(() => projects.CreateAsync(new ProjectInput { BeneficiaryId = owner.Id, WorkPointId = workPointId, ObjectiveId = school.Id, Name = "Amandoua" }), "A project is linked to an objective or to a work point, not both");
            await Rejects<ProjectOperationException>(() => projects.CreateAsync(new ProjectInput { BeneficiaryId = owner.Id, Name = "Fara legatura" }), "A project without an objective and without a work point is refused");
            var toObjective = await projects.UpdateAsync(onPoint, new ProjectInput { BeneficiaryId = owner.Id, ObjectiveId = school.Id, Name = onPoint.Name, Observations = onPoint.Observations, Reason = "Mutare pe obiectiv" });
            Check(toObjective.WorkPointId == 0 && toObjective.ObjectiveId == school.Id && await Count("SELECT COUNT(*) FROM projects WHERE id=@id AND work_point_id IS NULL AND objective_id=@o", ("@id", onPoint.Id), ("@o", school.Id)) == 1, "A project can be moved from a work point to an objective");
            var backToPoint = await projects.UpdateAsync(toObjective, new ProjectInput { BeneficiaryId = owner.Id, WorkPointId = workPointId, Name = onPoint.Name, Observations = onPoint.Observations, Reason = "Mutare pe punct" });
            Check(backToPoint.WorkPointId == workPointId && await Events(AuditActions.ChangeProjectWorkPoint) == 1, "A move to a work point is journaled as \"Schimbare punct de lucru proiect\"");
            var pointRepository = new MariaWorkPointRepository(configuration, admin, audit);
            var pointRow = (await pointRepository.GetAsync(owner.Id)).Single(item => item.Id == workPointId);
            await Rejects<WorkPointOperationException>(() => pointRepository.DeleteAsync(pointRow), "A work point with projects cannot be deleted");
            await projects.DeleteAsync(backToPoint, "Ext curatare obiective");
            await ExecuteAsync(probe, "DELETE FROM beneficiary_work_points WHERE id IN (@a,@b)", ("@a", workPointId), ("@b", foreignWorkPointId));

            // Deleting a beneficiary takes its objectives with it (after its projects are gone).
            foreach (var project in (await projects.GetForBeneficiaryAsync(owner.Id)).Where(item => !item.IsMandatory)) await projects.DeleteAsync(project, "Ext curatare obiective");
            await ExecuteAsync(probe, "DELETE FROM projects WHERE beneficiary_id=@b AND mandatory_type_id IS NOT NULL", ("@b", owner.Id));
            var liveOwner = (await beneficiaries.GetBeneficiariesAsync()).Single(item => item.Id == owner.Id);
            await beneficiaries.DeleteAsync(liveOwner, "Ext curatare obiective");
            ownerDeleted = true;
            Check(await Count("SELECT COUNT(*) FROM beneficiary_objectives WHERE beneficiary_id=@id", ("@id", owner.Id)) == 0, "Deleting a beneficiary deletes its objectives");
            await ExecuteAsync(probe, "DELETE FROM beneficiary_project_types WHERE id=@type", ("@type", typeId));
            await objectives.DeleteAsync(foreign);
            await beneficiaries.DeleteAsync((await beneficiaries.GetBeneficiariesAsync()).Single(item => item.Id == other.Id), "Ext curatare obiective");
        }
        finally
        {
            if (!ownerDeleted && (await beneficiaries.GetBeneficiariesAsync()).FirstOrDefault(current => current.Id == owner.Id) is { } live)
            {
                foreach (var project in (await projects.GetForBeneficiaryAsync(owner.Id)).Where(item => !item.IsMandatory)) await projects.DeleteAsync(project, "Ext curatare");
                await ExecuteAsync(probe, "DELETE FROM projects WHERE beneficiary_id=@b AND mandatory_type_id IS NOT NULL", ("@b", owner.Id));
                await beneficiaries.DeleteAsync(live, "Ext curatare");
            }
        }
    }
}
