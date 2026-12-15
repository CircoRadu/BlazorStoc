using BlazorStoc.Startup;
using System.Text;
using System.Text.Json;
using BlazorStoc.Services.Update;
using Microsoft.Extensions.Hosting;

namespace BlazorStoc.Services;

// The pickup of the invoices of RO-eFactura: every invoice of a list that is not on the disk yet is downloaded from ANAF, once, in batches of 100 with a pause between batches and never more than
// 200 downloads in a minute (the other programs of the firm read the same messages). It runs on the server, apart from the page that started it: closing the window does not stop it, another
// user sees it and is told who started it, and while it runs nobody takes invoices by hand or enters goods into the stock (IPickupGuard). The invoice being downloaded always finishes:
// a stop (a user, an update of the application, the application stopping) is looked at between invoices only, and a ZIP is written to a temporary file first. A pause keeps the plan
// (efactura-job.json) so the pickup can go on after an update; a termination drops it. What is already on the disk stays in every case.

public sealed record PickupStartResult(bool Started, PickupStatus? Existing, string? Refusal);

/// <summary>A pickup stopped to be resumed: what is left of it.</summary>
public sealed record PickupPausedPlan(string Initiator, string InitiatorName, int Total, int Position, DateTime PausedAt)
{
    public int Remaining => Math.Max(0, Total - Position);
}

/// <summary>The hooks that tests replace: the download of one message, the clock, the wait, the file of the plan and the journal.</summary>
public sealed record PickupHooks(Func<EFacturaMessage, CancellationToken, Task<EFacturaFetchResult>>? Fetch = null, Func<DateTime>? Now = null, Func<TimeSpan, CancellationToken, Task>? Delay = null,
    string? StatePath = null, Func<string, string, string, string, string, Task>? Journal = null);

public sealed class EFacturaPickupJob : IPickupGuard, IHostedService
{
    public const int BatchSize = 100;
    public const int MaxPerMinute = 200;
    public const int MaxConsecutiveFailures = 10;
    public static readonly TimeSpan PauseBetweenBatches = TimeSpan.FromSeconds(20);

    private sealed class Plan
    {
        public string Id { get; set; } = "";
        public string Initiator { get; set; } = "";
        public string InitiatorName { get; set; } = "";
        public string InitiatorRole { get; set; } = "";
        public DateTime StartedAt { get; set; }
        public int Days { get; set; }
        public int Position { get; set; }
        public int Fetched { get; set; }
        public int Existing { get; set; }
        public int Failed { get; set; }
        public bool Paused { get; set; }
        public DateTime? PausedAt { get; set; }
        public List<EFacturaMessage> Messages { get; set; } = [];
    }

    private sealed class StateFile
    {
        public Plan? Plan { get; set; }
        public List<PickupNotice> Notices { get; set; } = [];
    }

    private readonly IServiceScopeFactory? scopes;
    private readonly ILogger<EFacturaPickupJob> logger;
    private readonly UpdateCoordinator? updates;
    private readonly PickupHooks hooks;
    private readonly string statePath;
    private readonly object sync = new();
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    private Plan? running;
    private Task? runTask;
    private PickupStopMode? stopMode;
    private string stopBy = "";
    private bool stopForRestart;
    private PickupPhase phase;
    private DateTime? pauseUntil;
    private int batchIndex, batchFrom, batchTo;
    private double fetchSeconds;
    private int fetchSamples;
    private StateFile state = new();

    public EFacturaPickupJob(IServiceScopeFactory? scopes, IConfiguration configuration, ILogger<EFacturaPickupJob> logger, UpdateCoordinator? updates = null, PickupHooks? hooks = null)
    {
        this.scopes = scopes;
        this.logger = logger;
        this.updates = updates;
        this.hooks = hooks ?? new PickupHooks();
        statePath = this.hooks.StatePath ?? Path.GetFullPath(AppDataRoot.DataFile(configuration, "efactura-job.json"));
        state = ReadState();
        if (updates is not null) updates.Changed += OnUpdateChanged;
    }

    public event Action? Changed;

    private DateTime Now => hooks.Now?.Invoke() ?? DateTime.Now;
    private Task Wait(TimeSpan time, CancellationToken token) => hooks.Delay is { } delay ? delay(time, token) : Task.Delay(time, token);

    // ---- the state on the disk: the plan of the running (or paused) pickup and the notices of the ones that ended ----
    private StateFile ReadState()
    {
        try { if (File.Exists(statePath)) return JsonSerializer.Deserialize<StateFile>(File.ReadAllText(statePath), Json) ?? new StateFile(); }
        catch (Exception exception) when (exception is IOException or JsonException) { }
        return new StateFile();
    }

    private void WriteState()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(statePath)!);
            var temp = statePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(state, Json), new UTF8Encoding(false));
            File.Move(temp, statePath, true);
        }
        catch (IOException exception) { logger.LogWarning(exception, "The state of the e-Factura pickup could not be kept"); }
    }

    // ---- IHostedService: after a restart a pickup that was running is marked as stopped by the restart (its plan stays, it can be resumed); at stop the job finishes the invoice in progress ----
    public Task StartAsync(CancellationToken cancellationToken)
    {
        lock (sync)
        {
            if (state.Plan is { Paused: false } plan)
            {
                plan.Paused = true;
                plan.PausedAt = Now;
                state.Notices.Add(new PickupNotice(plan.Id, plan.Initiator, plan.InitiatorName, PickupOutcome.Restarted, plan.Messages.Count, plan.Fetched, plan.Existing, plan.Failed, TimeSpan.Zero, Now,
                    "Aplicația s-a oprit în timpul preluării. Ce s-a descărcat rămâne pe disc; preluarea poate fi reluată."));
                WriteState();
            }
        }
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        Task? task;
        lock (sync) { task = runTask; if (running is not null) { stopMode = PickupStopMode.Pause; stopForRestart = true; stopBy = "oprirea aplicației"; } }
        if (task is not null) { try { await task.WaitAsync(TimeSpan.FromSeconds(25), cancellationToken); } catch (Exception exception) when (exception is TimeoutException or OperationCanceledException) { } }
    }

    // ---- IPickupGuard ----
    public PickupStatus? Current
    {
        get
        {
            lock (sync)
            {
                if (running is not { } plan) return null;
                var done = plan.Fetched + plan.Existing + plan.Failed;
                var batches = Math.Max(1, (int)Math.Ceiling(plan.Messages.Count / (double)BatchSize));
                TimeSpan? remaining = null;
                if (fetchSamples > 0)
                {
                    var perInvoice = fetchSeconds / fetchSamples;
                    var left = plan.Messages.Count - done;
                    var batchesLeft = Math.Max(0, batches - batchIndex);
                    remaining = TimeSpan.FromSeconds(left * perInvoice + batchesLeft * PauseBetweenBatches.TotalSeconds);
                }
                return new PickupStatus(plan.Id, plan.Initiator, plan.InitiatorName, plan.StartedAt, Now, plan.Messages.Count, plan.Fetched, plan.Existing, plan.Failed, batchIndex, batches, batchFrom, batchTo,
                    stopMode is not null ? PickupPhase.Stopping : phase, pauseUntil, remaining, stopMode is not null);
            }
        }
    }

    public void EnsureFree()
    {
        if (Current is { } status) throw new PickupInProgressException(status);
    }

    public PickupNotice? PendingNoticeFor(string? username)
    {
        if (string.IsNullOrEmpty(username)) return null;
        lock (sync) return state.Notices.LastOrDefault(item => string.Equals(item.Initiator, username, StringComparison.OrdinalIgnoreCase));
    }

    public void AcknowledgeNotice(string id)
    {
        lock (sync) { if (state.Notices.RemoveAll(item => item.Id == id) > 0) WriteState(); }
        Changed?.Invoke();
    }

    /// <summary>The pickup that was paused (by a user, an update or a restart) and can be resumed; null when there is none.</summary>
    public PickupPausedPlan? Paused
    {
        get { lock (sync) return running is null && state.Plan is { Paused: true } plan ? new PickupPausedPlan(plan.Initiator, plan.InitiatorName, plan.Messages.Count, plan.Position, plan.PausedAt ?? plan.StartedAt) : null; }
    }

    public Task StopAsync(PickupStopMode mode, string requestedBy, CancellationToken cancellationToken = default)
    {
        lock (sync)
        {
            if (running is null) return Task.CompletedTask;
            // A termination wins over a pause that was asked earlier; a pause never downgrades a termination.
            if (stopMode is null || (stopMode == PickupStopMode.Pause && mode == PickupStopMode.Terminate)) { stopMode = mode; stopBy = requestedBy; }
        }
        Changed?.Invoke();
        return Task.CompletedTask;
    }

    /// <summary>Discards the plan of a paused pickup (nobody will resume it).</summary>
    public void DiscardPaused()
    {
        lock (sync) { if (running is not null || state.Plan is null) return; state.Plan = null; WriteState(); }
        Changed?.Invoke();
    }

    // An update of the application was announced: the pickup pauses by itself before the application stops (the plan is kept; the one who started it is told).
    private void OnUpdateChanged()
    {
        if (updates?.Current is not null && Current is not null) _ = StopAsync(PickupStopMode.Pause, "actualizarea aplicației");
    }

    // ---- starting ----
    public PickupStartResult TryStart(string initiator, string initiatorName, string role, IReadOnlyList<EFacturaMessage> missing, int days)
    {
        if (missing.Count == 0) return new(false, null, "Nu sunt facturi de descărcat.");
        lock (sync)
        {
            if (running is not null) return new(false, Current, null);
            if (updates?.Current is { } update) return new(false, null, $"O actualizare a aplicației este anunțată pentru {update.StartsUtc.ToLocalTime():HH:mm}; preluarea nu pornește acum.");
            state.Plan = new Plan { Id = Guid.NewGuid().ToString("N"), Initiator = initiator, InitiatorName = initiatorName, InitiatorRole = role, StartedAt = Now, Days = days, Messages = [.. missing] };
            state.Notices.RemoveAll(item => string.Equals(item.Initiator, initiator, StringComparison.OrdinalIgnoreCase));
            Begin(state.Plan);
        }
        Changed?.Invoke();
        return new(true, Current, null);
    }

    public PickupStartResult TryResume(string initiator, string initiatorName, string role)
    {
        lock (sync)
        {
            if (running is not null) return new(false, Current, null);
            if (state.Plan is not { Paused: true } plan) return new(false, null, "Nu există o preluare în pauză.");
            if (updates?.Current is { } update) return new(false, null, $"O actualizare a aplicației este anunțată pentru {update.StartsUtc.ToLocalTime():HH:mm}; preluarea nu pornește acum.");
            plan.Paused = false;
            plan.PausedAt = null;
            plan.Initiator = initiator; plan.InitiatorName = initiatorName; plan.InitiatorRole = role;
            state.Notices.RemoveAll(item => string.Equals(item.Initiator, initiator, StringComparison.OrdinalIgnoreCase));
            Begin(plan, resumed: true);
        }
        Changed?.Invoke();
        return new(true, Current, null);
    }

    private void Begin(Plan plan, bool resumed = false)
    {
        running = plan;
        stopMode = null; stopBy = ""; stopForRestart = false;
        phase = PickupPhase.Downloading;
        pauseUntil = null;
        fetchSeconds = 0; fetchSamples = 0;
        SetBatch(plan);
        WriteState();
        runTask = Task.Run(() => RunAsync(plan, resumed));
    }

    private void SetBatch(Plan plan)
    {
        batchIndex = plan.Position / BatchSize + 1;
        batchFrom = plan.Position + 1;
        batchTo = Math.Min(plan.Position + BatchSize - plan.Position % BatchSize, plan.Messages.Count);
    }

    // ---- the run ----
    private async Task RunAsync(Plan plan, bool resumed)
    {
        var outcome = PickupOutcome.Completed;
        var message = "";
        var started = Now;
        var starts = new Queue<DateTime>();
        var consecutiveFailures = 0;
        IServiceScope? scope = null;
        try
        {
            await JournalAsync(plan, resumed ? AuditActions.ResumeEFacturaPickup : AuditActions.StartEFacturaPickup, resumed ? $"Reluare: au rămas {plan.Messages.Count - plan.Position} din {plan.Messages.Count} facturi" : $"{plan.Messages.Count} facturi de descărcat (interval {plan.Days} zile)");
            var fetch = hooks.Fetch;
            if (fetch is null)
            {
                scope = scopes!.CreateScope();
                var access = new PickupSystemAccess(plan.Initiator, plan.InitiatorRole);
                var auth = ActivatorUtilities.CreateInstance<AnafAuthService>(scope.ServiceProvider, access);
                var service = ActivatorUtilities.CreateInstance<AnafEFacturaService>(scope.ServiceProvider, auth, access);
                fetch = (item, token) => service.FetchToDiskAsync(item, token);
            }
            while (plan.Position < plan.Messages.Count)
            {
                lock (sync) { SetBatch(plan); phase = PickupPhase.Downloading; pauseUntil = null; }
                Changed?.Invoke();
                var batchEnd = Math.Min(plan.Position + BatchSize - plan.Position % BatchSize, plan.Messages.Count);
                while (plan.Position < batchEnd)
                {
                    if (stopMode is not null) goto Stopped;
                    await ThrottleAsync(starts);
                    var item = plan.Messages[plan.Position];
                    var clock = Now;
                    EFacturaFetchResult result;
                    // The invoice in progress finishes whatever happens: no cancellation token reaches the download.
                    try { result = await fetch(item, CancellationToken.None); }
                    catch (Exception exception) when (exception is AnafException or AccessDeniedException) { result = new(EFacturaFetchOutcome.Failed, exception.Message); }
                    lock (sync)
                    {
                        if (result.Outcome != EFacturaFetchOutcome.NotAvailable) plan.Position++;
                        switch (result.Outcome)
                        {
                            case EFacturaFetchOutcome.Fetched: plan.Fetched++; fetchSeconds += Math.Max(0.001, (Now - clock).TotalSeconds); fetchSamples++; break;
                            case EFacturaFetchOutcome.Existing: plan.Existing++; break;
                            case EFacturaFetchOutcome.NotAvailable: break;
                            default: plan.Failed++; break;
                        }
                        if (result.Outcome is EFacturaFetchOutcome.Fetched or EFacturaFetchOutcome.Failed or EFacturaFetchOutcome.LimitReached) starts.Enqueue(Now);
                        if (plan.Position % 10 == 0) WriteState();
                    }
                    Changed?.Invoke();
                    consecutiveFailures = result.Outcome == EFacturaFetchOutcome.Failed ? consecutiveFailures + 1 : 0;
                    if (result.Outcome == EFacturaFetchOutcome.LimitReached) { outcome = PickupOutcome.LimitReached; message = result.Error; goto Ended; }
                    if (result.Outcome == EFacturaFetchOutcome.NotAvailable) { outcome = PickupOutcome.Failed; message = "Preluarea s-a oprit: " + result.Error; goto Ended; }
                    if (consecutiveFailures >= MaxConsecutiveFailures) { var lastFault = result.Error; outcome = PickupOutcome.Failed; message = $"Preluarea s-a oprit după {MaxConsecutiveFailures} erori la rând (ultima: {lastFault}). Reia-o mai târziu."; goto Ended; }
                }
                if (plan.Position < plan.Messages.Count)
                {
                    lock (sync) { SetBatch(plan); phase = PickupPhase.Pause; pauseUntil = Now + PauseBetweenBatches; }
                    Changed?.Invoke();
                    while (Now < pauseUntil && stopMode is null)
                    {
                        await Wait(TimeSpan.FromSeconds(1), CancellationToken.None);
                        Changed?.Invoke();
                    }
                }
            }
            goto Ended;
        Stopped:
            outcome = stopMode == PickupStopMode.Terminate ? PickupOutcome.Interrupted : stopForRestart ? PickupOutcome.Restarted : PickupOutcome.Paused;
            message = outcome switch
            {
                PickupOutcome.Interrupted => $"Preluarea a fost întreruptă de {stopBy}. Ce s-a descărcat rămâne pe disc.",
                PickupOutcome.Restarted => "Aplicația s-a oprit; preluarea poate fi reluată.",
                _ => $"Preluarea a fost pusă în pauză ({stopBy}); poate fi reluată. Ce s-a descărcat rămâne pe disc."
            };
        Ended:;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The e-Factura pickup failed");
            outcome = PickupOutcome.Failed;
            message = "Preluarea s-a oprit cu o eroare neașteptată. Ce s-a descărcat rămâne pe disc.";
        }
        finally { scope?.Dispose(); }
        await FinishAsync(plan, outcome, message, started);
    }

    // At most MaxPerMinute downloads in any window of 60 seconds.
    private async Task ThrottleAsync(Queue<DateTime> starts)
    {
        while (true)
        {
            var now = Now;
            while (starts.Count > 0 && now - starts.Peek() >= TimeSpan.FromSeconds(60)) starts.Dequeue();
            if (starts.Count < MaxPerMinute || stopMode is not null) return;
            await Wait(TimeSpan.FromSeconds(1), CancellationToken.None);
        }
    }

    private async Task FinishAsync(Plan plan, PickupOutcome outcome, string message, DateTime started)
    {
        var keepPlan = outcome is PickupOutcome.Paused or PickupOutcome.Restarted or PickupOutcome.Failed or PickupOutcome.LimitReached && plan.Position < plan.Messages.Count;
        var duration = Now - started;
        var notice = new PickupNotice(plan.Id, plan.Initiator, plan.InitiatorName, outcome, plan.Messages.Count, plan.Fetched, plan.Existing, plan.Failed, duration, Now, message);
        lock (sync)
        {
            if (keepPlan) { plan.Paused = true; plan.PausedAt = Now; state.Plan = plan; }
            else if (ReferenceEquals(state.Plan, plan)) state.Plan = null;
            state.Notices.RemoveAll(item => string.Equals(item.Initiator, plan.Initiator, StringComparison.OrdinalIgnoreCase));
            state.Notices.Add(notice);
            running = null;
            runTask = null;
            stopMode = null;
            WriteState();
        }
        var action = outcome switch { PickupOutcome.Paused or PickupOutcome.Restarted => AuditActions.PauseEFacturaPickup, PickupOutcome.Interrupted => AuditActions.TerminateEFacturaPickup, _ => AuditActions.EndEFacturaPickup };
        await JournalAsync(plan, action, $"{notice.Title}: {plan.Fetched} descărcate, {plan.Existing} deja pe disc, {plan.Failed} cu eroare din {plan.Messages.Count}, durată {PickupStatus.Duration(duration)}" + (message.Length > 0 ? ". " + message : ""));
        Changed?.Invoke();
    }

    private async Task JournalAsync(Plan plan, string action, string details)
    {
        try
        {
            if (hooks.Journal is { } journal) { await journal(plan.Initiator, plan.InitiatorRole, action, "Preluare RO-eFactura", details); return; }
            if (scopes is null) return;
            using var scope = scopes.CreateScope();
            var trail = scope.ServiceProvider.GetService<IAuditTrail>();
            await AuditRecorder.RecordActionAsync(trail, new PickupSystemAccess(plan.Initiator, plan.InitiatorRole), "IntegrareANAF", action, "efactura", "Preluare RO-eFactura", details, "", CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OperationCanceledException) { logger.LogWarning(exception, "The e-Factura pickup could not be journaled"); }
    }
}

/// <summary>The rights of the pickup that runs apart from any page: everything is allowed, in the name of the user who started it (so the journal names them).</summary>
internal sealed class PickupSystemAccess(string username, string role) : IAccessControl
{
    public Task<bool> IsAdministratorAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
    public Task<bool> CanManageProductsAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
    public Task<bool> CanManageBeneficiariesAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
    public Task<string?> GetUsernameAsync(CancellationToken cancellationToken = default) => Task.FromResult<string?>(username);
    public Task<string?> GetRoleAsync(CancellationToken cancellationToken = default) => Task.FromResult<string?>(role);
    public Task EnsureAdministratorAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task EnsureProductOperatorAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task EnsureBeneficiaryOperatorAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}
