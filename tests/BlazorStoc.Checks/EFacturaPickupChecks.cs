using BlazorStoc.Services;
using BlazorStoc.Services.Update;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace BlazorStoc.Checks;

// The background pickup of RO-eFactura (EFacturaPickupJob): batches of 100 with a pause between them, never more than 200 downloads in a minute, one pickup at a time, the guard that blocks
// manual pickups and stock entries, pause (resumable, nothing downloaded twice) and termination, a restart, the pause when an update is announced, and the notice for the one who started it.
public static class EFacturaPickupChecks
{
    private sealed class Clock
    {
        public DateTime Now = new(2026, 12, 10, 9, 0, 0);
        public Task Delay(TimeSpan span, CancellationToken token) { Now += span; return Task.CompletedTask; }
    }

    private static List<EFacturaMessage> Messages(int count) => Enumerable.Range(1, count).Select(index => new EFacturaMessage((5000 + index).ToString(), "FACTURA PRIMITA", null, "800000" + index, "9178894", "9" + index, "", "")).ToList();

    private static EFacturaPickupJob Job(Clock clock, string state, Func<EFacturaMessage, CancellationToken, Task<EFacturaFetchResult>> fetch, List<string> journal, UpdateCoordinator? updates = null) =>
        new(null, new ConfigurationBuilder().Build(), NullLogger<EFacturaPickupJob>.Instance, updates,
            new PickupHooks(fetch, () => clock.Now, clock.Delay, state, (user, role, action, target, details) => { lock (journal) journal.Add(action + " | " + details); return Task.CompletedTask; }));

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var wait = 0; wait < 4000 && !condition(); wait++) await Task.Delay(5);
    }

    public static async Task RunAsync(Action<bool, string> check)
    {
        var folder = Path.Combine(Path.GetTempPath(), "efactura-job-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string State(string name) => Path.Combine(folder, name + ".json");
        try
        {
            // 250 invoices: three batches (100, 100, 50), two pauses of 20 s, every invoice fetched once, the journal and the notice of the initiator.
            {
                var clock = new Clock();
                var journal = new List<string>();
                var fetched = new List<string>();
                var job = Job(clock, State("a"), (item, _) => { lock (fetched) fetched.Add(item.Id); return Task.FromResult(new EFacturaFetchResult(EFacturaFetchOutcome.Fetched)); }, journal);
                var started = job.TryStart("ana", "Ana P.", "Administrator", Messages(250), 30);
                await WaitAsync(() => job.Current is null);
                var notice = job.PendingNoticeFor("ana");
                check(started.Started && notice is { Outcome: PickupOutcome.Completed, Total: 250, Fetched: 250, Failed: 0 } && fetched.Distinct().Count() == 250 && fetched.Count == 250, "Pickup RO-eFactura: 250 invoices are all downloaded, once each, and the initiator gets the end notice");
                check(clock.Now - new DateTime(2026, 12, 10, 9, 0, 0) >= TimeSpan.FromSeconds(40), "Pickup RO-eFactura: a pause of 20 s separates the batches of 100 (two pauses for 250 invoices)");
                check(journal.Count == 2 && journal[0].StartsWith(AuditActions.StartEFacturaPickup) && journal[1].StartsWith(AuditActions.EndEFacturaPickup) && journal[1].Contains("250 descărcate"), "Pickup RO-eFactura: the journal names the start and the end of the pickup with the counts");
                job.AcknowledgeNotice(notice!.Id);
                check(job.PendingNoticeFor("ana") is null && job.PendingNoticeFor("bob") is null, "Pickup RO-eFactura: the notice is kept for the initiator only and goes away when acknowledged");
            }
            // Guard and one pickup at a time.
            {
                var clock = new Clock();
                var hold = new TaskCompletionSource();
                var reached = new TaskCompletionSource();
                var job = Job(clock, State("b"), async (item, _) => { if (item.Id == "5003") { reached.TrySetResult(); await hold.Task; } return new EFacturaFetchResult(EFacturaFetchOutcome.Fetched); }, []);
                job.TryStart("ana", "Ana P.", "Administrator", Messages(10), 30);
                await reached.Task;
                var blocked = false;
                try { job.EnsureFree(); } catch (PickupInProgressException exception) { blocked = exception.Message.Contains("Ana P.") && exception.Status.Total == 10; }
                var second = job.TryStart("bob", "Bob", "Utilizator", Messages(5), 30);
                check(blocked && job.Current is { Initiator: "ana", Total: 10 } && !second.Started && second.Existing?.InitiatorName == "Ana P.", "Pickup RO-eFactura: while it runs the guard blocks manual pickups and stock entries, and a second user is told who started it");
                hold.SetResult();
                await WaitAsync(() => job.Current is null);
                var free = true;
                try { job.EnsureFree(); } catch (PickupInProgressException) { free = false; }
                check(free && job.Paused is null, "Pickup RO-eFactura: the guard is released when the pickup ends");
            }
            // Pause keeps the plan; resume continues with what is left, nothing is downloaded twice; a termination drops the plan.
            {
                var clock = new Clock();
                var fetched = new List<string>();
                EFacturaPickupJob? job = null;
                job = Job(clock, State("c"), async (item, _) =>
                {
                    lock (fetched) fetched.Add(item.Id);
                    if (item.Id == "5030") await job!.StopAsync(PickupStopMode.Pause, "un utilizator");
                    return new EFacturaFetchResult(EFacturaFetchOutcome.Fetched);
                }, []);
                job.TryStart("ana", "Ana P.", "Administrator", Messages(120), 30);
                await WaitAsync(() => job.Current is null);
                var paused = job.Paused;
                check(paused is { Total: 120, Position: 30, Remaining: 90 } && job.PendingNoticeFor("ana") is { Outcome: PickupOutcome.Paused }, "Pickup RO-eFactura: a pause finishes the invoice in progress, keeps the plan and tells the initiator");
                File.Exists(State("c"));
                var reloaded = Job(clock, State("c"), (item, _) => { lock (fetched) fetched.Add(item.Id); return Task.FromResult(new EFacturaFetchResult(EFacturaFetchOutcome.Fetched)); }, []);
                var resumed = reloaded.TryResume("ana", "Ana P.", "Administrator");
                await WaitAsync(() => reloaded.Current is null);
                check(resumed.Started && fetched.Count == 120 && fetched.Distinct().Count() == 120 && reloaded.Paused is null && reloaded.PendingNoticeFor("ana") is { Outcome: PickupOutcome.Completed, Fetched: 120 }, "Pickup RO-eFactura: the paused pickup is resumed also from a new instance (after an update) and nothing is downloaded twice");

                var clock2 = new Clock();
                EFacturaPickupJob? ending = null;
                ending = Job(clock2, State("d"), async (item, _) => { if (item.Id == "5005") await ending!.StopAsync(PickupStopMode.Terminate, "Dev"); return new EFacturaFetchResult(EFacturaFetchOutcome.Fetched); }, []);
                ending.TryStart("ana", "Ana P.", "Administrator", Messages(50), 30);
                await WaitAsync(() => ending.Current is null);
                check(ending.Paused is null && ending.PendingNoticeFor("ana") is { Outcome: PickupOutcome.Interrupted, Fetched: 5 }, "Pickup RO-eFactura: a termination drops the plan and what was downloaded stays counted");
            }
            // At most 200 downloads in any window of 60 seconds.
            {
                var clock = new Clock();
                var times = new List<DateTime>();
                var job = Job(clock, State("e"), (item, _) => { times.Add(clock.Now); return Task.FromResult(new EFacturaFetchResult(EFacturaFetchOutcome.Fetched)); }, []);
                job.TryStart("ana", "Ana P.", "Administrator", Messages(450), 30);
                await WaitAsync(() => job.Current is null);
                var worst = times.Select(start => times.Count(other => other >= start && other < start + TimeSpan.FromSeconds(60))).DefaultIfEmpty(0).Max();
                check(times.Count == 450 && worst <= 200, "Pickup RO-eFactura: never more than 200 downloads in a minute");
            }
            // ANAF says a limit is exceeded: the pickup stops at once.
            {
                var clock = new Clock();
                var job = Job(clock, State("f"), (item, _) => Task.FromResult(item.Id == "5004" ? new EFacturaFetchResult(EFacturaFetchOutcome.LimitReached, "limită") : new EFacturaFetchResult(EFacturaFetchOutcome.Fetched)), []);
                job.TryStart("ana", "Ana P.", "Administrator", Messages(20), 30);
                await WaitAsync(() => job.Current is null);
                check(job.PendingNoticeFor("ana") is { Outcome: PickupOutcome.LimitReached, Fetched: 3 }, "Pickup RO-eFactura: a limit answered by ANAF stops the pickup");
            }
            // No usable sign-in to ANAF: the pickup stops at once and keeps its plan; ten failures in a row stop it too.
            {
                var job = Job(new Clock(), State("i"), (item, _) => Task.FromResult(new EFacturaFetchResult(EFacturaFetchOutcome.NotAvailable, "ANAF nu este conectat")), []);
                job.TryStart("ana", "Ana P.", "Administrator", Messages(30), 30);
                await WaitAsync(() => job.Current is null);
                check(job.PendingNoticeFor("ana") is { Outcome: PickupOutcome.Failed, Failed: 0 } && job.Paused is { Remaining: 30 }, "Pickup RO-eFactura: without a usable ANAF sign-in the pickup stops at the first invoice and the plan is kept");
                var failing = Job(new Clock(), State("j"), (item, _) => Task.FromResult(new EFacturaFetchResult(EFacturaFetchOutcome.Failed, "eroare")), []);
                failing.TryStart("ana", "Ana P.", "Administrator", Messages(50), 30);
                await WaitAsync(() => failing.Current is null);
                check(failing.PendingNoticeFor("ana") is { Outcome: PickupOutcome.Failed, Failed: 10 } && failing.Paused is { Remaining: 40 }, "Pickup RO-eFactura: ten failures in a row stop the pickup (ANAF is not hammered) and it can be resumed later");
            }
            // A restart while it ran: the plan stays, marked as interrupted by the restart, and can be resumed.
            {
                File.WriteAllText(State("g"), """{"Plan":{"Id":"x","Initiator":"ana","InitiatorName":"Ana P.","InitiatorRole":"Administrator","StartedAt":"2026-12-10T09:00:00","Days":30,"Position":2,"Fetched":2,"Existing":0,"Failed":0,"Paused":false,"Messages":[{"Id":"1"},{"Id":"2"},{"Id":"3"}]},"Notices":[]}""");
                var job = Job(new Clock(), State("g"), (item, _) => Task.FromResult(new EFacturaFetchResult(EFacturaFetchOutcome.Fetched)), []);
                await job.StartAsync(CancellationToken.None);
                check(job.Paused is { Remaining: 1 } && job.PendingNoticeFor("ana") is { Outcome: PickupOutcome.Restarted }, "Pickup RO-eFactura: after a restart the plan is kept as paused and the initiator is told");
            }
            // An announced update pauses the running pickup and no new pickup starts meanwhile.
            {
                var coordinator = new UpdateCoordinator(null!, null!, null!, TimeProvider.System, NullLogger<UpdateCoordinator>.Instance);
                var clock = new Clock();
                var hold = new TaskCompletionSource();
                var reached = new TaskCompletionSource();
                var job = Job(clock, State("h"), async (item, _) => { if (item.Id == "5003") { reached.TrySetResult(); await hold.Task; } return new EFacturaFetchResult(EFacturaFetchOutcome.Fetched); }, [], coordinator);
                job.TryStart("ana", "Ana P.", "Administrator", Messages(10), 30);
                await reached.Task;
                coordinator.TrySchedule(new UpdateRequestDocument("u1", UpdateRequestKinds.Apply, "p.bsu", "sha", "dev", "test", DateTime.UtcNow), "0.6.1", "0.6.2", TimeSpan.FromHours(1));
                check(job.Current is { StopRequested: true }, "Pickup RO-eFactura: an announced update asks the running pickup to pause (it finishes the invoice in progress)");
                hold.SetResult();
                await WaitAsync(() => job.Current is null);
                var refused = job.TryResume("ana", "Ana P.", "Administrator");
                var fresh = job.TryStart("bob", "Bob", "Utilizator", Messages(3), 30);
                check(job.PendingNoticeFor("ana") is { Outcome: PickupOutcome.Paused } && !refused.Started && refused.Refusal is not null && !fresh.Started && fresh.Refusal is not null, "Pickup RO-eFactura: the pickup ends paused and neither a new one nor a resume starts while an update is announced");
                coordinator.Cancel();
                var after = job.TryResume("ana", "Ana P.", "Administrator");
                await WaitAsync(() => job.Current is null);
                check(after.Started && job.PendingNoticeFor("ana") is { Outcome: PickupOutcome.Completed }, "Pickup RO-eFactura: once the update is cancelled the paused pickup can be resumed");
            }
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }
}
