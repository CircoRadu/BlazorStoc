using System.Net;
using System.Net.Sockets;
using BlazorStoc.Modules.PackageServer;
using BlazorStoc.PackageServer;
using BlazorStoc.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;

namespace BlazorStoc.Checks;

// The package server module of the application: the validation of the settings, the names of the packages, the client against a real server (in this process), the queue of the packages of
// proposals and bug reports (what is queued, what is sent, what waits while the server is out, what is taken from the server) and the hand upload of one item and of all.
public static class PackageSyncChecks
{
    private const string Read = "read-token-0123456789", Write = "write-token-0123456789", Admin = "admin-token-0123456789";

    private sealed class MemorySettings(PackageServerSettings settings) : IPackageServerSettingsStore
    {
        public PackageServerSettings Value { get; set; } = settings;
        public Task<PackageServerSettings> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(Value);
        public Task<PackageServerSettingsView> GetViewAsync(CancellationToken cancellationToken = default) => Task.FromResult(new PackageServerSettingsView(Value.Address, Value.Port, Value.Token.Length > 0, Value.InstanceName, Value.AutoSync, "", null));
        public Task SaveAsync(PackageServerSettings settings, string updatedBy, DateTime updatedUtc, CancellationToken cancellationToken = default) { Value = settings; return Task.CompletedTask; }
    }

    private sealed class MemoryQueue : IPackageQueueStore
    {
        public List<PackageQueueItem> Items { get; } = [];
        public Dictionary<int, (int Attempts, string Error, DateTime Next)> Failed { get; } = [];
        private int nextId = 1;
        public Task UpsertAsync(string kind, int entityId, string number, string action, byte[]? payload, DateTime nowUtc, CancellationToken cancellationToken = default)
        {
            Items.RemoveAll(item => item.Kind == kind && item.EntityId == entityId);
            Items.Add(new PackageQueueItem(nextId++, kind, entityId, number, action, payload, 0, nowUtc));
            return Task.CompletedTask;
        }
        public Task<IReadOnlyList<PackageQueueItem>> DueAsync(DateTime nowUtc, int max, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PackageQueueItem>>([.. Items.Where(item => !Failed.TryGetValue(item.Id, out var failed) || failed.Next <= nowUtc).Take(max)]);
        public Task CompleteAsync(PackageQueueItem item, CancellationToken cancellationToken = default) { Items.RemoveAll(other => other.Id == item.Id); return Task.CompletedTask; }
        public Task FailAsync(PackageQueueItem item, string error, DateTime nextTryUtc, CancellationToken cancellationToken = default)
        {
            Failed[item.Id] = ((Failed.TryGetValue(item.Id, out var known) ? known.Attempts : 0) + 1, error, nextTryUtc);
            return Task.CompletedTask;
        }
        public Task RemoveAsync(string kind, int entityId, CancellationToken cancellationToken = default) { Items.RemoveAll(item => item.Kind == kind && item.EntityId == entityId); return Task.CompletedTask; }
        public Task<PackageQueueStatus> StatusAsync(CancellationToken cancellationToken = default) => Task.FromResult(new PackageQueueStatus(Items.Count, Failed.Count, ""));
    }

    private sealed class FakeSource(string kind, string folder, string closedState) : IReportPackageSource
    {
        public List<ReportRef> Items { get; } = [];
        public string Kind => kind;
        public string Folder => folder;
        public string Label => kind;
        public bool RemoveFromServer(string state) => state == closedState;
        public Task<ReportPackage?> BuildAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(item => item.Id == id) is { } item ? new ReportPackage(item.Id, item.Number, item.State, "titlu", System.Text.Encoding.UTF8.GetBytes($"zip:{item.Number}:{item.State}")) : null);
        public Task<IReadOnlyList<ReportRef>> ListAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ReportRef>>([.. Items]);
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    public static async Task RunAsync(Action<bool, string> check)
    {
        Rules(check);
        Wiring(check);
        await DevMachineKeyAsync(check);
        await TrustServiceAsync(check);
        var root = Path.Combine(Path.GetTempPath(), "bsu-sync-" + Guid.NewGuid().ToString("N"), "BlazorStoc");
        var port = FreePort();
        var app = PackageServerHost.Build(new PackageServerOptions(root, Read, Write, Admin, "127.0.0.1", port));
        await app.StartAsync();
        try
        {
            var settings = new MemorySettings(new PackageServerSettings("127.0.0.1", port, Write, "ESP-1", true));
            var client = new PackageServerClient(settings);
            await ClientAsync(check, client, settings, port);
            await SyncAsync(check, client, settings, root);
            await UpdatesAsync(check, client, settings, root);
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
            try { Directory.Delete(Path.GetDirectoryName(root)!, recursive: true); } catch (IOException) { }
        }
    }

    // The services of proposals and bug reports tell the package server module when an item changes, and that module reads the items through the same services: the services must be
    // created without a circular dependency (the hook is looked up when it is called, not when the service is created).
    // Setari -> Dezvoltare -> Chei de amprentare: the key of a development machine is made once (never replaced), in a temporary folder here (never the key of the real machine); a server installed by
    // the updater signs nothing and only shows the signers it trusts.
    private static async Task DevMachineKeyAsync(Action<bool, string> check)
    {
        var folder = Path.Combine(Path.GetTempPath(), "bsu-devkey-" + Guid.NewGuid().ToString("N"));
        try
        {
            var audit = new TestAuditTrail();
            var service = new DevMachineKeyService(new BlazorStoc.Services.Update.UpdateInstallation((string?)null), new TestAccessControl(true, "dev"), audit, Path.Combine(folder, "key"));
            var before = await service.GetAsync();
            var fingerprint = await service.FingerprintThisMachineAsync();
            var after = await service.GetAsync();
            check(!before.IsServer && !before.HasKey && before.Fingerprint is null && after.HasKey && after.Fingerprint == fingerprint && fingerprint.Length == 64
                && audit.Entries.Count == 1 && audit.Entries[0].Action == AuditActions.DevMachineFingerprinted, "Chei de amprentare: o cheie nouă se face o singură dată, se arată amprenta și se jurnalizează");
            var again = false;
            try { await service.FingerprintThisMachineAsync(); } catch (PackageServerOperationException) { again = true; }
            check(again && (await service.GetAsync()).Fingerprint == fingerprint && audit.Entries.Count == 1, "Chei de amprentare: o cheie existentă nu se înlocuiește");

            var install = Path.Combine(folder, "install");
            Directory.CreateDirectory(Path.Combine(install, "releases")); Directory.CreateDirectory(Path.Combine(install, "trust"));
            var server = new DevMachineKeyService(new BlazorStoc.Services.Update.UpdateInstallation(install), new TestAccessControl(true, "dev"), audit, Path.Combine(folder, "key2"));
            var missing = await server.GetAsync();
            File.WriteAllText(Path.Combine(install, "trust", "signers.json"), "{\"signers\":[\"" + fingerprint + "\"],\"names\":{\"" + fingerprint + "\":\"ESP-TEST\"}}");
            var listed = await server.GetAsync();
            var refused = false;
            try { await server.FingerprintThisMachineAsync(); } catch (PackageServerOperationException) { refused = true; }
            check(missing.IsServer && missing.ServerListProblem is not null && listed.IsServer && listed.TrustedOnServer.SequenceEqual([fingerprint]) && listed.TrustedNames is { } listedNames && listedNames[fingerprint] == "ESP-TEST" && refused && !Directory.Exists(Path.Combine(folder, "key2")),
                "Chei de amprentare: pe un server instalat se arată lista de încredere (doar citire) și nu se face nicio cheie");
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }

    private sealed class MemoryLabels : IDevMachineKeyStore
    {
        private readonly Dictionary<string, DevMachineLabel> items = [];
        public Task<IReadOnlyList<DevMachineLabel>> ListAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<DevMachineLabel>>([.. items.Values.OrderBy(item => item.Name)]);
        public Task SaveAsync(DevMachineLabel label, string createdBy, CancellationToken cancellationToken = default) { items[label.Fingerprint] = label; return Task.CompletedTask; }
        public Task<bool> DeleteAsync(string fingerprint, CancellationToken cancellationToken = default) => Task.FromResult(items.Remove(fingerprint));
    }

    // A stand-in for the updater task: when started it answers every trust request that waits in updates/staged (the real processor is exercised in UpdateEngineChecks.Trust).
    private sealed class AnsweringLauncher(string root, bool ok) : BlazorStoc.Services.Update.IUpdateLauncher
    {
        public Task<string?> StartAsync(CancellationToken cancellationToken)
        {
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "updates", "staged"), "request-*.json"))
            {
                var id = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file)).RootElement.GetProperty("id").GetString()!;
                Directory.CreateDirectory(Path.Combine(root, "state"));
                File.WriteAllText(Path.Combine(root, "state", $"trust-{id}.json"), System.Text.Json.JsonSerializer.Serialize(new BlazorStoc.Services.Update.TrustResultView(id, ok, ok ? "Cheia a fost adăugată." : "Declarația a expirat.", new string('a', 64), "Laptop Ana", new string('b', 64), "dev", DateTime.UtcNow), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
            }
            return Task.FromResult<string?>(null);
        }
    }

    // Setari -> Dezvoltare -> Chei de amprentare, stages 2-3: names, the request file, the approval of another machine and the upload of a statement on the server.
    private static async Task TrustServiceAsync(Action<bool, string> check)
    {
        var folder = Path.Combine(Path.GetTempPath(), "bsu-trustsvc-" + Guid.NewGuid().ToString("N"));
        try
        {
            var audit = new TestAuditTrail();
            var access = new TestAccessControl(true, "dev");
            var labels = new MemoryLabels();
            var machineKey = new BlazorStoc.Modules.PackageServer.Keys.SigningKeyStore(Path.Combine(folder, "key-a"));
            var subjectKey = new BlazorStoc.Modules.PackageServer.Keys.SigningKeyStore(Path.Combine(folder, "key-b"));
            var development = new BlazorStoc.Services.Update.UpdateInstallation((string?)null);
            var service = new TrustStatementService(development, new AnsweringLauncher(folder, true), labels, access, audit, TimeProvider.System, Path.Combine(folder, "key-a"));

            var noKey = false;
            try { await service.CreateRequestAsync("Laptop Ana"); } catch (PackageServerOperationException) { noKey = true; }
            machineKey.Generate(); subjectKey.Generate();
            var (requestFile, requestContent) = await service.CreateRequestAsync("Laptop Ana");
            var (readFingerprint, readName) = await service.ReadRequestAsync(requestContent);
            var machineFingerprint = BlazorStoc.Modules.PackageServer.Keys.SigningKeyStore.Fingerprint(machineKey.LoadPublic());
            check(noKey && requestFile == "Laptop-Ana.bsr" && readFingerprint == machineFingerprint && readName == "Laptop Ana" && audit.Entries.Any(entry => entry.Action == AuditActions.DevMachineRequestMade),
                "Chei de amprentare: fără cheie nu se face cererea; cererea .bsr are amprenta și numele calculatorului și se jurnalizează");

            var subject = BlazorStoc.Modules.PackageServer.Keys.SigningKeyStore.Fingerprint(subjectKey.LoadPublic());
            var serverId = new string('f', 32);
            var (statementFile, statement) = await service.ApproveAsync(subject, "Laptop Eva", serverId, 48);
            var verified = BlazorStoc.Modules.PackageServer.Keys.TrustStatements.Verify(statement, [machineFingerprint], serverId, DateTime.UtcNow);
            var bad = 0;
            foreach (var attempt in new Func<Task>[] { () => service.ApproveAsync(subject, "Laptop Eva", "nu-e-id", 48), () => service.ApproveAsync(subject, "Laptop Eva", serverId, 0), () => service.ApproveAsync("abc", "Laptop Eva", serverId, 48), () => service.ApproveAsync(subject, "a/b", serverId, 48) })
            {
                try { await attempt(); } catch (PackageServerOperationException) { bad++; }
            }
            check(statementFile == "Laptop-Eva.bst" && verified.Ok && verified.Statement!.SubjectFingerprint == subject && verified.Statement.ServerId == serverId && bad == 4
                && audit.Entries.Any(entry => entry.Action == AuditActions.DevMachineApproved && entry.Details.Contains(serverId, StringComparison.Ordinal)) && (await service.LabelsAsync()).Any(item => item.Fingerprint == subject && item.Name == "Laptop Eva"),
                "Chei de amprentare: aprobarea semnează o declarație pentru un singur server, refuză date greșite, jurnalizează și păstrează numele");

            await service.SaveLabelAsync(subject, "Laptop Eva 2", "birou");
            var renamed = (await service.LabelsAsync()).Single(item => item.Fingerprint == subject);
            await service.DeleteLabelAsync(subject);
            var invalid = false;
            try { await service.SaveLabelAsync("abc", "x", ""); } catch (PackageServerOperationException) { invalid = true; }
            check(renamed.Name == "Laptop Eva 2" && renamed.Note == "birou" && !(await service.LabelsAsync()).Any() && invalid && audit.Entries.Any(entry => entry.Action == AuditActions.DevMachineNamed) && audit.Entries.Any(entry => entry.Action == AuditActions.DevMachineNameRemoved),
                "Chei de amprentare: numele calculatoarelor se adaugă, se modifică și se șterg, cu jurnal; o amprentă greșită se refuză");

            // on a server: only from the server itself, and the updater answers
            var install = Path.Combine(folder, "install");
            Directory.CreateDirectory(Path.Combine(install, "releases")); Directory.CreateDirectory(Path.Combine(install, "updates", "staged")); Directory.CreateDirectory(Path.Combine(install, "trust"));
            File.WriteAllText(Path.Combine(install, "trust", "server-id.txt"), serverId);
            var managed = new BlazorStoc.Services.Update.UpdateInstallation(install);
            var onServer = new TrustStatementService(managed, new AnsweringLauncher(install, true), labels, access, audit, TimeProvider.System, Path.Combine(folder, "key-s")) { Poll = TimeSpan.FromMilliseconds(20) };
            var notLocal = false;
            try { await onServer.UploadStatementAsync(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(statement)), serverLocal: false); } catch (PackageServerOperationException exception) { notLocal = exception.Message.Contains("127.0.0.1", StringComparison.Ordinal); }
            var tooBig = false;
            try { await onServer.UploadStatementAsync(new MemoryStream(new byte[20000]), serverLocal: true); } catch (PackageServerOperationException) { tooBig = true; }
            var onDevelopment = false;
            try { await service.UploadStatementAsync(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(statement)), serverLocal: true); } catch (PackageServerOperationException) { onDevelopment = true; }
            var answer = await onServer.UploadStatementAsync(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(statement)), serverLocal: true);
            var refusing = new TrustStatementService(managed, new AnsweringLauncher(install, false), labels, access, audit, TimeProvider.System) { Poll = TimeSpan.FromMilliseconds(20) };
            var refusingRevoke = refusing;
            var refused = await refusing.UploadStatementAsync(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(statement)), serverLocal: true);
            var revokeRefusedRemote = false;
            try { await onServer.RevokeAsync(subject, serverLocal: false); } catch (PackageServerOperationException) { revokeRefusedRemote = true; }
            var revokeOnDevelopment = false;
            try { await service.RevokeAsync(subject, serverLocal: true); } catch (PackageServerOperationException) { revokeOnDevelopment = true; }
            var revokeBadFingerprint = false;
            try { await onServer.RevokeAsync("abc", serverLocal: true); } catch (PackageServerOperationException) { revokeBadFingerprint = true; }
            var revokedOk = await onServer.RevokeAsync(subject, serverLocal: true);
            var revokedRefused = await refusingRevoke.RevokeAsync(subject, serverLocal: true);
            check(revokeRefusedRemote && revokeOnDevelopment && revokeBadFingerprint && revokedOk.Ok && !revokedRefused.Ok && audit.Entries.Count(entry => entry.Action == AuditActions.TrustKeyRevoked) == 1
                && audit.Entries.First(entry => entry.Action == AuditActions.TrustKeyRevoked).Details.Contains(BlazorStoc.Modules.PackageServer.Keys.SigningKeyStore.Display(subject), StringComparison.Ordinal),
                "Chei de amprentare: o cheie se revocă numai de pe serverul însuși, doar pe un server instalat, cu amprentă validă; răspunsul Updater-ului se arată și revocarea reușită se jurnalizează");
            check(notLocal && tooBig && onDevelopment && answer.Ok && !refused.Ok && managed.ServerId() == serverId && audit.Entries.Count(entry => entry.Action == AuditActions.TrustStatementUploaded) == 2,
                "Chei de amprentare: declarația se încarcă numai de pe serverul însuși, doar pe un server instalat, se predă Updater-ului și răspunsul lui se arată și se jurnalizează");
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }

    private static void Wiring(Action<bool, string> check)
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();
        var registry = new BlazorStoc.Modules.ModuleRegistry();
        services.AddSingleton(registry);
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IAccessControl>(new TestAccessControl(true, "dev"));
        services.AddSingleton<IAuditTrail>(new TestAuditTrail());
        services.AddSingleton<TimeProvider>(TimeProvider.System);
        services.AddLogging();
        services.AddDataProtection();
        check(registry.Add(new BlazorStoc.Modules.Proposals.ProposalsModule(), services, configuration) && registry.Add(new BlazorStoc.Modules.BugReports.BugReportsModule(), services, configuration)
            && registry.Add(new PackageServerModule(), services, configuration), "Package server: the modules of proposals, bug reports and the package server register together");
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();
        var ok = false;
        try
        {
            var proposals = scope.ServiceProvider.GetService(typeof(BlazorStoc.Modules.Proposals.IProposalService));
            var bugs = scope.ServiceProvider.GetService(typeof(BlazorStoc.Modules.BugReports.IBugReportService));
            var sync = scope.ServiceProvider.GetService(typeof(PackageSyncService));
            var hook = scope.ServiceProvider.GetService(typeof(IPackageSyncHook));
            var importer = scope.ServiceProvider.GetService(typeof(PackageImportService));
            var upload = scope.ServiceProvider.GetService(typeof(IPackageUpload));
            ok = proposals is not null && bugs is not null && sync is not null && hook is not null && importer is not null && ReferenceEquals(sync, hook) && ReferenceEquals(sync, upload) && ((IEnumerable<IReportPackageImporter>)scope.ServiceProvider.GetService(typeof(IEnumerable<IReportPackageImporter>))!).Count() == 2;
        }
        catch (InvalidOperationException) { ok = false; }
        check(ok, "Package server: the services of proposals and bug reports and the sync service are created without a circular dependency");
    }

    private static void Rules(Action<bool, string> check)
    {
        var current = new PackageServerSettings("srv", 8099, "token-aaaaaaaaaaaaaaaa", "ESP-1", false);
        check(PackageServerRules.Validate("192.168.100.20", 8099, "", "ESP-2-RADU", true, current) is { Token: "token-aaaaaaaaaaaaaaaa", Address: "192.168.100.20", AutoSync: true },
            "Package server settings: a valid form is accepted and an empty token keeps the saved one");
        bool Refused(Action action) { try { action(); return false; } catch (PackageServerOperationException) { return true; } }
        check(Refused(() => PackageServerRules.Validate("http://srv", 8099, "", "ESP", false, current)) && Refused(() => PackageServerRules.Validate("srv", 0, "", "ESP", false, current))
            && Refused(() => PackageServerRules.Validate("srv", 8099, "scurt", "ESP", false, current)) && Refused(() => PackageServerRules.Validate("srv", 8099, "", "nume cu spatii", false, current))
            && Refused(() => PackageServerRules.Validate("srv", 8099, "", "ESP", false, PackageServerSettings.Empty)),
            "Package server settings: an address with a scheme, a bad port, a short token, a bad installation name and a missing token are refused");
        check(PackageServerRules.PackageName("ESP-1", "PROP-0034") == "ESP-1_PROP-0034.zip" && PackageServerRules.ParseName("ESP-1_PROP-0034.zip") is { Instance: "ESP-1", Number: "PROP-0034" }
            && PackageServerRules.ParseName("fara-prefix.zip") is null && PackageServerRules.ParseName("ESP_BUG-1.txt") is null, "Package server: the name of a package holds the installation and the number, and is read back");
        check(PackageSyncService.Backoff(0) == TimeSpan.FromSeconds(30) && PackageSyncService.Backoff(3) == TimeSpan.FromSeconds(240) && PackageSyncService.Backoff(50) == TimeSpan.FromSeconds(3600),
            "Package server: a failed send waits 30 s, then doubling, at most an hour");
        check(ServerUpdateService.StateOf("0.6.30", "0.6.29") == ServerUpdate.Newer && ServerUpdateService.StateOf("0.6.29", "0.6.29") == ServerUpdate.Installed && ServerUpdateService.StateOf("0.6.9", "0.6.29") == ServerUpdate.Older,
            "Package server: an update package is marked newer, installed or older than the running version (numbers compared, not text)");
    }

    private static async Task ClientAsync(Action<bool, string> check, PackageServerClient client, MemorySettings settings, int port)
    {
        await client.PutAsync("proposals", "ESP-1_PROP-0001.zip", [1, 2, 3, 4]);
        var listed = await client.ListAsync("proposals");
        check(listed is [{ Name: "ESP-1_PROP-0001.zip", Size: 4 }] && (await client.ReadAllAsync("proposals", "ESP-1_PROP-0001.zip")).SequenceEqual(new byte[] { 1, 2, 3, 4 }),
            "Package client: a package is sent, listed and read back");
        await client.DeleteAsync("proposals", "ESP-1_PROP-0001.zip");
        await client.DeleteAsync("proposals", "ESP-1_PROP-0001.zip");   // a package that is not there is not an error
        check((await client.ListAsync("proposals")).Count == 0, "Package client: deleting a package, also one that is not there, leaves the folder empty without an error");
        async Task<string> Said(Func<Task> call) { try { await call(); return ""; } catch (PackageServerOperationException exception) { return exception.Message; } }
        var test = await client.TestAsync();
        check(test.Contains("tokenul este acceptat", StringComparison.Ordinal), "Package client: the test says that the server answers and the token is accepted");
        var good = settings.Value;
        settings.Value = good with { Token = "alt-token-0123456789" };
        check((await Said(() => client.TestAsync())).Contains("nu acceptă tokenul", StringComparison.Ordinal), "Package client: a wrong token is said in words");
        settings.Value = good with { Port = FreePort() };
        check((await Said(() => client.TestAsync())).Contains("nu răspunde", StringComparison.Ordinal), "Package client: a server that is out is said in words");
        settings.Value = good with { Address = "" };
        check((await Said(() => client.TestAsync())).Contains("nu este configurat", StringComparison.Ordinal), "Package client: without settings it says the server is not configured");
        settings.Value = good;
        check((await Said(() => client.PutAsync("update", "BlazorStoc-9.9.9.bsu", [1]))).Contains("nu are dreptul", StringComparison.Ordinal), "Package client: the update folder needs the developer token (the Write token is refused in words)");
    }

    private sealed class FakeChecker : IUpdatePackageChecker
    {
        public byte[]? Received { get; private set; }
        public string? Name { get; private set; }
        public async Task<BlazorStoc.Services.Update.PackageCheckDocument> UploadAndCheckAsync(Stream package, string fileName, CancellationToken cancellationToken = default)
        {
            using var buffer = new MemoryStream();
            await package.CopyToAsync(buffer, cancellationToken);
            Received = buffer.ToArray();
            Name = fileName;
            return new BlazorStoc.Services.Update.PackageCheckDocument("check-1", fileName, "", Received.Length, true, [], "0.6.99", "0.6.26", null, null, null, null, null, null, null, true, null, null, 1, Received.Length, "", DateTime.UtcNow);
        }
    }

    // The manual check of the server for a newer version and the download of the chosen package into the check of the updater (no installation needed: the check is a seam).
    private static async Task UpdatesAsync(Action<bool, string> check, PackageServerClient client, MemorySettings settings, string root)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes("pachet de actualizare de test");
        var admin = new PackageServerClient(new MemorySettings(settings.Value with { Token = Admin }));
        await admin.PutAsync("update", "BlazorStoc-99.0.1.bsu", bytes);
        await admin.PutAsync("update", "BlazorStoc-99.0.1.json", System.Text.Encoding.UTF8.GetBytes("{\"version\":\"99.0.1\",\"notes\":\"### Diverse\\n- Pachet de test.\"}"));
        await admin.PutAsync("update", "BlazorStoc-0.0.1.bsu", bytes);
        await admin.PutAsync("update", "readme.txt.bsu", bytes);   // a name that is not a package of the application is ignored
        var checker = new FakeChecker();
        var server = new ServerUpdateService(client, checker, new TestAccessControl(true, "admin"), new TestAuditTrail());
        var listed = await server.ListAsync();
        check(listed.Count == 2 && listed[0].Version == "99.0.1" && listed[0].State == ServerUpdate.Newer && listed[0].Notes.Contains("Pachet de test", StringComparison.Ordinal) && listed.First(item => item.Version == "0.0.1").State == ServerUpdate.Older,
            "Server updates: the list holds the packages named BlazorStoc-x.y.z.bsu with their notes and says which are newer / older than the running version");
        var report = await server.DownloadAndCheckAsync("BlazorStoc-99.0.1.bsu");
        check(report.Ok && checker.Name == "BlazorStoc-99.0.1.bsu" && checker.Received!.SequenceEqual(bytes), "Server updates: the chosen package is downloaded and given to the check of the updater with its name, byte for byte");
        async Task<string> Said(Func<Task> call) { try { await call(); return ""; } catch (PackageServerOperationException exception) { return exception.Message; } }
        check((await Said(() => server.DownloadAndCheckAsync("BlazorStoc-77.0.0.bsu"))).Contains("nu mai este pe server", StringComparison.Ordinal)
            && (await Said(() => server.DownloadAndCheckAsync("../evil.bsu"))).Contains("Alege un pachet", StringComparison.Ordinal), "Server updates: a package that is not on the server and a name that is not a package are refused in words");
        var denied = false;
        try { await new ServerUpdateService(client, checker, new TestAccessControl(false, "operator", productOperator: false), new TestAuditTrail()).ListAsync(); } catch (AccessDeniedException) { denied = true; }
        check(denied, "Server updates: listing the server needs the permission to apply updates");
        foreach (var name in new[] { "BlazorStoc-99.0.1.bsu", "BlazorStoc-99.0.1.json", "BlazorStoc-0.0.1.bsu", "readme.txt.bsu" }) await admin.DeleteAsync("update", name);
    }

    private static async Task SyncAsync(Action<bool, string> check, PackageServerClient client, MemorySettings settings, string root)
    {
        var clock = new ManualTimeProvider();
        var queue = new MemoryQueue();
        var proposals = new FakeSource("propunere", "proposals", "Implementată");
        var bugs = new FakeSource("bug", "bugs", "Rezolvat");
        proposals.Items.AddRange([new ReportRef(1, "PROP-0001", "Nouă"), new ReportRef(2, "PROP-0002", "Acceptată"), new ReportRef(3, "PROP-0003", "Implementată")]);
        bugs.Items.Add(new ReportRef(7, "BUG-0007", "Nou"));
        var audit = new TestAuditTrail();
        var service = new PackageSyncService(settings, client, queue, [proposals, bugs], new TestAccessControl(true, "dev"), audit, clock, new PackageSyncSignal());

        // The hooks: a created or changed item queues its package, an implemented one queues the removal.
        await service.OnChangedAsync("propunere", 1);
        await service.OnChangedAsync("propunere", 3);
        check(queue.Items.Count == 2 && queue.Items.First(item => item.EntityId == 1) is { Action: "put", Payload.Length: > 0 } && queue.Items.First(item => item.EntityId == 3) is { Action: "delete", Payload: null },
            "Package sync: a changed item queues its package; an implemented one queues the removal");
        await service.OnChangedAsync("propunere", 1);
        check(queue.Items.Count(item => item.EntityId == 1) == 1, "Package sync: a later change of the same item replaces the waiting operation (one per item)");
        // The sending is always automatic once the server is configured (the switch is gone); without a configured server nothing is queued.
        var configuredSettings = settings.Value;
        settings.Value = configuredSettings with { Address = "" };
        await service.OnChangedAsync("bug", 7);
        check(!queue.Items.Any(item => item.Kind == "bug"), "Package sync: with the server not configured nothing is queued");
        settings.Value = configuredSettings with { AutoSync = false };
        await service.OnChangedAsync("bug", 7);
        check(queue.Items.Any(item => item.Kind == "bug"), "Package sync: a created or changed bug report is queued automatically (the old switch no longer matters)");
        settings.Value = configuredSettings with { AutoSync = true };

        // The worker: the queued package goes to the server and the operation leaves the queue.
        var done = await service.ProcessDueAsync();
        check(done == 3 && queue.Items.Count == 0 && (await client.ListAsync("proposals")).Select(item => item.Name).SequenceEqual(["ESP-1_PROP-0001.zip"])
            && audit.Entries.Any(entry => entry.Action == AuditActions.PackageSent && entry.ActorUsername == "sistem"), "Package sync: the worker sends the package, applies the removal and journals it as the system");

        // The server is out: the operation stays, is tried again later with a growing pause, and is sent when the server is back.
        var port = settings.Value.Port;
        settings.Value = settings.Value with { Port = FreePort() };
        await service.OnChangedAsync("propunere", 2);
        check(await service.ProcessDueAsync() == 0 && queue.Items.Count == 1 && queue.Failed.Count == 1 && queue.Failed.Values.First().Next > clock.GetUtcNow().UtcDateTime,
            "Package sync: while the server is out the operation waits with a pause (nothing is lost)");
        check(await service.ProcessDueAsync() == 0, "Package sync: an operation is not tried again before its pause ends");
        settings.Value = settings.Value with { Port = port };
        clock.Advance(TimeSpan.FromMinutes(2));
        check(await service.ProcessDueAsync() == 1 && queue.Items.Count == 0 && (await client.ListAsync("proposals")).Count == 2, "Package sync: when the server is back the waiting operation is sent");

        // Reconcile: the packages of this installation whose item is implemented or gone are taken away; the others (and the packages of other installations) stay.
        await client.PutAsync("proposals", "ESP-1_PROP-0003.zip", [9]);
        await client.PutAsync("proposals", "ESP-1_PROP-0099.zip", [9]);
        await client.PutAsync("proposals", "ALTA-INSTALARE_PROP-0003.zip", [9]);
        var removed = await service.ReconcileAsync("propunere", journal: false);
        var left = (await client.ListAsync("proposals")).Select(item => item.Name).OrderBy(name => name).ToList();
        check(removed == 2 && left.SequenceEqual(["ALTA-INSTALARE_PROP-0003.zip", "ESP-1_PROP-0001.zip", "ESP-1_PROP-0002.zip"]),
            "Package sync: the reconciliation takes away the packages of this installation whose item is implemented or deleted, and leaves the others");

        // By hand: one item, an implemented item (refused in words) and all items.
        check((await service.UploadAsync("bug", 7)).Contains("BUG-0007", StringComparison.Ordinal) && (await client.ListAsync("bugs")).Any(item => item.Name == "ESP-1_BUG-0007.zip"), "Package sync: the upload icon sends the package of one item");
        string refusal = "";
        try { await service.UploadAsync("propunere", 3); } catch (PackageServerOperationException exception) { refusal = exception.Message; }
        check(refusal.Contains("nu se țin pe server", StringComparison.Ordinal), "Package sync: an implemented item is not uploaded and the answer says why");
        var all = await service.UploadAllAsync("propunere");
        check(all is { Sent: 2, Skipped: 1, Failed: 0 }, "Package sync: \"upload all\" sends every item that is not implemented and skips the implemented ones");
        var plain = new PackageSyncService(settings, client, queue, [proposals, bugs], new TestAccessControl(false, "operator", productOperator: false), audit, clock, new PackageSyncSignal());
        bool Denied = false;
        try { await plain.UploadAsync("bug", 7); } catch (AccessDeniedException) { Denied = true; }
        check(Denied, "Package sync: sending by hand needs the permission of the module");
    }
}
