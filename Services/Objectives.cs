using System.ComponentModel.DataAnnotations;

namespace BlazorStoc.Services;

// An objective of a beneficiary (PROP-0074): the place or building a project is done for. The name is required, the address and the GPS
// coordinates are optional. It is separate from the work points. Every project belongs to exactly one objective; the "General" objective
// (IsDefault) is the one given to the projects that existed before objectives did, and it is not shown next to the project name.
// Rows of beneficiary_objectives (migration 91).
public sealed record BeneficiaryObjective(int Id, int BeneficiaryId, string Name, string Address = "", decimal? Latitude = null, decimal? Longitude = null,
    bool IsDefault = false, long Version = 0)
{
    public bool HasCoordinates => Latitude is not null && Longitude is not null && !(Latitude == 0 && Longitude == 0);
}

public sealed class ObjectiveInput : IValidatableObject
{
    [StringLength(ObjectiveRules.NameMaximumLength, ErrorMessage = "Denumirea obiectivului poate avea cel mult 200 de caractere.")]
    public string Name { get; set; } = "";

    [StringLength(300, ErrorMessage = "Adresa poate avea cel mult 300 de caractere.")]
    public string Address { get; set; } = "";

    // "latitude, longitude" as pasted from a map; empty = no coordinates.
    [StringLength(60, ErrorMessage = "Coordonatele sunt prea lungi.")]
    public string CoordinatesText { get; set; } = "";

    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(Name)) yield return new("Completează denumirea obiectivului.", [nameof(Name)]);
        if (!string.IsNullOrWhiteSpace(CoordinatesText) && !WorkPointCoordinates.TryParse(CoordinatesText, out _, out _, out var error))
            yield return new(error!, [nameof(CoordinatesText)]);
    }

    public ObjectiveInput Validated()
    {
        var entered = new List<ValidationResult>();
        if (!Validator.TryValidateObject(this, new ValidationContext(this), entered, true))
            throw new ProjectOperationException(string.Join(" ", entered.Select(result => result.ErrorMessage)));
        decimal? latitude = null, longitude = null;
        if (!string.IsNullOrWhiteSpace(CoordinatesText) && WorkPointCoordinates.TryParse(CoordinatesText, out var parsedLatitude, out var parsedLongitude, out _))
            (latitude, longitude) = (parsedLatitude, parsedLongitude);
        var normalized = new ObjectiveInput
        {
            Name = TextNormalization.ForObjectNameOrCode(Name),
            Address = TextNormalization.ForObjectNameOrCode(Address),
            CoordinatesText = latitude is null ? "" : WorkPointCoordinates.Format(latitude, longitude),
            Latitude = latitude, Longitude = longitude
        };
        var results = new List<ValidationResult>();
        if (!Validator.TryValidateObject(normalized, new ValidationContext(normalized), results, true))
            throw new ProjectOperationException(string.Join(" ", results.Select(result => result.ErrorMessage)));
        return normalized;
    }

    public static ObjectiveInput From(BeneficiaryObjective value) => new()
    {
        Name = value.Name, Address = value.Address,
        CoordinatesText = value.HasCoordinates ? WorkPointCoordinates.Format(value.Latitude, value.Longitude) : "",
        Latitude = value.Latitude, Longitude = value.Longitude
    };
}

public interface IObjectiveRepository
{
    /// <summary>The objectives of a beneficiary, by name (the projects that had none are first given the "General" one).</summary>
    Task<IReadOnlyList<BeneficiaryObjective>> GetForBeneficiaryAsync(int beneficiaryId, CancellationToken cancellationToken = default);
    Task<BeneficiaryObjective> CreateAsync(int beneficiaryId, ObjectiveInput input, CancellationToken cancellationToken = default);
    Task<BeneficiaryObjective> UpdateAsync(BeneficiaryObjective original, ObjectiveInput input, CancellationToken cancellationToken = default);
    /// <summary>Only an objective without projects can be deleted.</summary>
    Task DeleteAsync(BeneficiaryObjective original, CancellationToken cancellationToken = default);
}

public static class ObjectiveRules
{
    public const int NameMaximumLength = 200;
    public const string DefaultName = "General";
    public const string GeneratedEditReason = "Editare obiectiv";
    public const string GeneratedDeleteReason = "Obiectivul nu va mai fi folosit";
    public const string GeneratedProjectMoveReason = "Schimbare obiectiv proiect";
    public const string GeneratedProjectWorkPointReason = "Schimbare punct de lucru proiect";
    public const string GeneralNotChoosableMessage = "Obiectivul „General” este doar pentru proiectele existente înainte de obiective. Alege sau creează alt obiectiv.";

    public const string RequiredMessage = "Selectează obiectivul sau punctul de lucru al proiectului.";
    public const string BothMessage = "Un proiect se leagă fie de un obiectiv, fie de un punct de lucru, nu de amândouă.";
    public const string WorkPointWrongBeneficiaryMessage = "Punctul de lucru ales nu aparține beneficiarului proiectului.";
    public const string WorkPointMissingMessage = "Punctul de lucru ales nu mai există. Actualizează pagina și alege alt punct de lucru.";

    public static string NameKey(string? name) => TextNormalization.UniquenessKey(name);

    public static ProjectOperationException DuplicateName(string name) =>
        new($"Beneficiarul are deja un obiectiv cu numele «{name}». Alege altă denumire.");

    public static ProjectOperationException Changed() =>
        new("Obiectivul s-a schimbat între timp. Actualizează pagina și reia operația.");

    public static ProjectOperationException HasProjects(int count) =>
        new($"Obiectivul are {count} proiecte și nu poate fi șters. Mută proiectele pe alt obiectiv înainte.");

    public static ProjectOperationException WrongBeneficiary() =>
        new("Obiectivul ales nu aparține beneficiarului proiectului. Actualizează pagina și alege alt obiectiv.");

    public static string Target(int beneficiaryId, string beneficiaryName, string name) =>
        $"Beneficiar {beneficiaryName} (#{beneficiaryId}) · obiectiv «{name}»";

    public static string Identification(BeneficiaryObjective value) => AuditDetails.Identification(new (string Field, string Value)[]
    {
        ("Denumire", value.Name), ("Adresă", value.Address), ("Coordonate", WorkPointCoordinates.Format(value.Latitude, value.Longitude))
    }.Where(item => item.Value.Length > 0).ToArray());

    public static IReadOnlyList<AuditChange> Changes(BeneficiaryObjective before, BeneficiaryObjective after) =>
    [
        new("Denumire", before.Name, after.Name), new("Adresă", before.Address, after.Address),
        new("Coordonate", Label(before), Label(after))
    ];

    private static string Label(BeneficiaryObjective value) => value.HasCoordinates ? WorkPointCoordinates.Format(value.Latitude, value.Longitude) : "fără coordonate";

    public static void CheckCurrent(BeneficiaryObjective? current, BeneficiaryObjective original)
    {
        if (current is null || current != original) throw Changed();
    }

    /// <summary>The name of a project with its objective: "Project — Objective"; the default objective ("General") adds nothing.</summary>
    public static string DisplayName(string projectName, string objectiveName, bool objectiveIsDefault) =>
        objectiveName.Length == 0 || objectiveIsDefault ? projectName : $"{projectName} — {objectiveName}";
}
