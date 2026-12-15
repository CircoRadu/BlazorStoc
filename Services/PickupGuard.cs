using BlazorStoc.Modules;

namespace BlazorStoc.Services;

// The background pickup of the invoices of RO-eFactura (module Anaf) seen from the rest of the application: while it runs nobody may take invoices by hand (OCR / XML) or enter goods
// into the stock, the layout shows its progress, the one who started it is told when it ends, and the update of the application pauses it. The modules of the stock, the suppliers and
// the invoices only know this contract; the module Anaf registers the real one (without it nothing is ever blocked: NoPickupGuard).

public enum PickupPhase { Listing, Downloading, Pause, Stopping }

/// <summary>How the pickup ended: Completed, Interrupted (a user stopped it), Paused (stopped to be resumed, e.g. for an update), LimitReached (ANAF said a limit is exceeded), Failed, Restarted (the application stopped).</summary>
public enum PickupOutcome { Completed, Interrupted, Paused, LimitReached, Failed, Restarted }

/// <summary>Pause keeps the plan (the pickup can be resumed later); Terminate drops it. Both let the invoice being downloaded finish.</summary>
public enum PickupStopMode { Pause, Terminate }

/// <summary>What a running pickup shows: who started it, how far it is, the batch and the pause, the time spent and the estimate of what is left.</summary>
public sealed record PickupStatus(string Id, string Initiator, string InitiatorName, DateTime StartedAt, DateTime Now, int Total, int Fetched, int Existing, int Failed,
    int BatchIndex, int BatchCount, int BatchFrom, int BatchTo, PickupPhase Phase, DateTime? PauseUntil, TimeSpan? Remaining, bool StopRequested)
{
    public int Done => Fetched + Existing + Failed;
    public int Percent => Total <= 0 ? 100 : Math.Min(100, (int)Math.Round(100.0 * Done / Total));
    public TimeSpan Elapsed => Now > StartedAt ? Now - StartedAt : TimeSpan.Zero;

    public string PhaseText => Phase switch
    {
        PickupPhase.Listing => "Se cere lista de la ANAF",
        PickupPhase.Pause => $"Pauză {Math.Max(0, (int)Math.Ceiling(((PauseUntil ?? Now) - Now).TotalSeconds))} s înainte de facturile {BatchFrom}–{BatchTo}",
        PickupPhase.Stopping => "Se oprește: se termină factura în curs",
        _ => $"Se descarcă facturile {BatchFrom}–{BatchTo} din {Total} (calupul {BatchIndex} din {BatchCount})"
    };

    public static string Duration(TimeSpan value) => value.TotalHours >= 1 ? $"{(int)value.TotalHours}:{value.Minutes:00}:{value.Seconds:00}" : $"{value.Minutes:00}:{value.Seconds:00}";
}

/// <summary>The end of a pickup, kept for the one who started it until they take note (a window tells them, also after a restart or a new sign-in).</summary>
public sealed record PickupNotice(string Id, string Initiator, string InitiatorName, PickupOutcome Outcome, int Total, int Fetched, int Existing, int Failed, TimeSpan Duration, DateTime EndedAt, string Message)
{
    public string Title => Outcome switch
    {
        PickupOutcome.Completed => "Preluarea facturilor din RO-eFactura s-a încheiat",
        PickupOutcome.Paused => "Preluarea facturilor din RO-eFactura este în pauză",
        PickupOutcome.Interrupted => "Preluarea facturilor din RO-eFactura a fost întreruptă",
        PickupOutcome.LimitReached => "Preluarea s-a oprit: ANAF a atins o limită",
        PickupOutcome.Restarted => "Preluarea a fost întreruptă de repornirea aplicației",
        _ => "Preluarea facturilor din RO-eFactura s-a oprit cu eroare"
    };
}

public sealed class PickupInProgressException(PickupStatus status) : Exception($"O preluare a facturilor din RO-eFactura este în desfășurare, inițiată de {status.InitiatorName} ({status.Percent}%). Intrările în stoc și preluările manuale de facturi se pot face după finalizare."), IExpectedAnswer
{
    public PickupStatus Status { get; } = status;
}

public interface IPickupGuard
{
    PickupStatus? Current { get; }
    event Action? Changed;
    /// <summary>Throws <see cref="PickupInProgressException"/> while a pickup runs.</summary>
    void EnsureFree();
    PickupNotice? PendingNoticeFor(string? username);
    void AcknowledgeNotice(string id);
    /// <summary>Asks the running pickup to stop (it finishes the invoice it is downloading first). No effect when nothing runs.</summary>
    Task StopAsync(PickupStopMode mode, string requestedBy, CancellationToken cancellationToken = default);
}

/// <summary>
/// The refusal shown to the user, in a window, at the moment they start something the running pickup forbids (opening an entry, choosing an invoice file, adding a product by hand...),
/// before they type anything. Pages ask <see cref="Blocks"/> at the start of such an operation; the layout shows <see cref="Message"/>.
/// </summary>
public static class PickupBlockExtensions
{
    /// <summary>For pages that may run without the prompt registered (tests): false when there is none.</summary>
    public static bool PickupBlocks(this IServiceProvider services, string operation) => services.GetService(typeof(PickupBlockPrompt)) is PickupBlockPrompt prompt && prompt.Blocks(operation);
}

public sealed class PickupBlockPrompt(IPickupGuard guard)
{
    public string? Message { get; private set; }
    public event Action? Changed;

    /// <summary>True (and the window is raised) while a pickup runs: the operation must not go on.</summary>
    public bool Blocks(string operation)
    {
        if (guard.Current is not { } status) return false;
        Message = $"Operațiunea „{operation}” nu se poate face acum. O preluare a facturilor din RO-eFactura este în desfășurare, inițiată de {status.InitiatorName} ({status.Percent}%). Intrările în stoc și preluările manuale de facturi se pot face după finalizare.";
        Changed?.Invoke();
        return true;
    }

    public void Dismiss() { Message = null; Changed?.Invoke(); }
}

/// <summary>Used while the module Anaf is out: nothing runs, nothing is blocked.</summary>
public sealed class NoPickupGuard : IPickupGuard
{
    public PickupStatus? Current => null;
    public event Action? Changed { add { } remove { } }
    public void EnsureFree() { }
    public PickupNotice? PendingNoticeFor(string? username) => null;
    public void AcknowledgeNotice(string id) { }
    public Task StopAsync(PickupStopMode mode, string requestedBy, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
