using BlazorStoc.Services;

namespace BlazorStoc.Modules.Anaf;

// The notification (Notificari) raised while the sign-in to ANAF is lost or about to end: a template of this source (Setari -> Notificari) says who is told and how.
// The date is the day the problem was found (or the day the sign-in ends), so it stays the same until a sign-in succeeds; then the notification closes by itself.
public sealed class AnafAuthAlertSource(AnafAuthStore store) : IExpirySource
{
    public const string SourceKey = "sistem.autentificare-anaf";
    public const string ProblemName = "problema anaf";
    public string Key => SourceKey;
    public string Category => "Sistem";
    public string EventName => "Autentificare ANAF pierdută";
    public string DateLabel => "constatării";
    public int DefaultThresholdDays => 0;
    public string RemovedReason => "Autentificarea în ANAF a fost refăcută.";
    public string DefaultSubject => "Autentificarea în ANAF are o problemă";
    public string DefaultBody => "<problema anaf> Preluarea facturilor din RO-eFactura nu funcționează până se refac autentificarea. Administratorul o reface din Setări → ANAF.";
    public IReadOnlyList<ExpiryPlaceholder> Placeholders { get; } =
    [
        new(ProblemName, "Ce nu merge la autentificarea în ANAF (reînnoire refuzată, token expirat, expiră curând)", "Tokenul ANAF a expirat la 16.12.2026 10:00 și nu a fost reînnoit.")
    ];

    public string DateChangedReason(DateOnly from, DateOnly to, ExpiryInstance current) =>
        $"Problema s-a reluat: constatarea s-a mutat de la {StockMovementRules.DisplayDate(from)} la {StockMovementRules.DisplayDate(to)}.";

    public async Task<IReadOnlyList<ExpiryInstance>> GetInstancesAsync(CancellationToken cancellationToken = default)
    {
        var file = await store.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (AnafAuthRules.ConnectionProblem(file, DateTimeOffset.Now) is not { } problem) return [];
        var day = file.Failure.Length > 0 && file.FailureAt is { } at ? at : file.Tokens?.AccessExpiresAt ?? DateTimeOffset.Now;
        return [new(1, "Autentificarea în ANAF", DateOnly.FromDateTime(day.LocalDateTime), new Dictionary<string, string> { [ProblemName] = problem }, "/setari?tab=anaf")];
    }
}
