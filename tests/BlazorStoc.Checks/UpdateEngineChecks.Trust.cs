using System.Text.Json;
using BlazorStoc.Updater;

namespace BlazorStoc.Checks;

// Stages 2-3 of docs/PROPUNERE_CHEI_AMPRENTARE.md at the updater: the request file (.bsr) of a machine, the statement (.bst) another machine that the server trusts signs for it, how it is verified
// (signature, signer in the list, this server, time, once) and how the REAL request processor applies it to the list of trusted keys and leaves the answer for the application.
public static partial class UpdateEngineChecks
{
    private static async Task TrustStatementsAsync(Action<bool, string> check, string folder, SigningKeyStore keys, SigningKeyStore keysOther, string signer)
    {
        var subjectStore = keysOther;
        if (!subjectStore.Exists) subjectStore.Generate();
        var subject = SigningKeyStore.Fingerprint(subjectStore.LoadPublic());
        var now = DateTime.UtcNow;

        // the request file of a machine
        var requestText = TrustStatements.CreateRequest(subjectStore, "Laptop Ana", now);
        var (request, requestProblem) = TrustStatements.ReadRequest(requestText);
        var tampered = TrustStatements.ReadRequest(requestText.Replace("Laptop Ana", "Laptop Eva"));
        var badName = false;
        try { TrustStatements.CreateRequest(subjectStore, "a/b", now); } catch (ArgumentException) { badName = true; }
        check(request is not null && requestProblem is null && request.Fingerprint == subject && request.Name == "Laptop Ana" && tampered.Request is null && tampered.Problem is not null && badName && TrustStatements.ReadRequest("nu e json").Request is null,
            "Trust statements: a request file carries the fingerprint and name of the machine, is signed by it, and a changed or foreign file is refused");

        // the statement of a trusted machine, checked for one server
        var world = await World.InstalledAsync(Path.Combine(folder, "w-trust"), keys, signer, "2.0.0");
        var serverId = ServerIdentity.Ensure(world.Layout);
        var again = ServerIdentity.Ensure(world.Layout);
        check(TrustStatements.IsServerId(serverId) && serverId == again && File.ReadAllText(ServerIdentity.AnchorFile(world.Layout)).Trim() == serverId && !TrustStatements.IsServerId("XYZ"),
            "Trust statements: the server makes its identifier once and publishes a copy the application can read");
        var statement = TrustStatements.Issue(keys, subject, "Laptop Ana", serverId, now);
        var trustedList = new[] { signer };
        var ok = TrustStatements.Verify(statement, trustedList, serverId, now);
        var otherServer = TrustStatements.Verify(statement, trustedList, new string('a', 32), now);
        var expired = TrustStatements.Verify(statement, trustedList, serverId, now + TimeSpan.FromDays(3));
        var notTrustedSigner = TrustStatements.Verify(TrustStatements.Issue(subjectStore, new string('b', 64), "Altul", serverId, now), trustedList, serverId, now);
        var changed = TrustStatements.Verify(statement.Replace(subject, new string('c', 64)), trustedList, serverId, now);
        var alreadyTrusted = TrustStatements.Verify(statement, [signer, subject], serverId, now);
        var future = TrustStatements.Verify(TrustStatements.Issue(keys, subject, "Laptop Ana", serverId, now + TimeSpan.FromHours(2)), trustedList, serverId, now);
        var hugeFile = TrustStatements.Verify(new string(' ', TrustStatements.MaximumBytes + 1), trustedList, serverId, now);
        var tooLong = false;
        try { TrustStatements.Issue(keys, subject, "Laptop Ana", serverId, now, TimeSpan.FromDays(30)); } catch (ArgumentException) { tooLong = true; }
        check(ok is { Ok: true, Statement: not null } && ok.Statement!.SubjectFingerprint == subject && ok.Statement.SignerFingerprint == signer,
            "Trust statements: a statement signed by a trusted machine, for this server and in time, is valid");
        check(!otherServer.Ok && otherServer.Problem!.Contains("alt server", StringComparison.Ordinal) && !expired.Ok && expired.Problem!.Contains("expirat", StringComparison.Ordinal)
            && !notTrustedSigner.Ok && notTrustedSigner.Problem!.Contains("nu are încredere", StringComparison.Ordinal) && !changed.Ok && !alreadyTrusted.Ok && !future.Ok && !hugeFile.Ok && tooLong,
            "Trust statements: another server, an expired or future one, a signer the server does not trust, a changed file, a key already trusted, a huge file and a validity over 7 days are refused");

        // the real request processor applies it once
        var id = Guid.NewGuid().ToString("N");
        var staged = Path.Combine(world.Layout.StagedFolder, RequestProcessor.StatementFileName(id));
        Directory.CreateDirectory(world.Layout.StagedFolder);
        File.WriteAllText(staged, statement);
        Request(world, RequestKinds.Trust, RequestProcessor.StatementFileName(id), reason: "declaratie", actor: "dev.test", id: id);
        await new RequestProcessor(world.Layout, world.Engine(), world.Log).ProcessAsync();
        var result = ReadTrustResult(world, id);
        var list = new TrustedKeys(world.Layout.TrustedKeysFile, world.Layout.TrustAnchorFile);
        check(result is { Ok: true } && result.Fingerprint == subject && result.Name == "Laptop Ana" && list.Contains(subject) && list.Contains(signer) && File.ReadAllText(world.Layout.TrustAnchorFile).Contains(subject, StringComparison.Ordinal)
            && !File.Exists(staged) && list.Load().First(key => key.Fingerprint == subject) is { Note: "Laptop Ana", AddedBy: var addedBy } && addedBy.Contains("dev.test", StringComparison.Ordinal),
            "Trust statements: the updater adds the fingerprint of the machine to the trusted keys, publishes the copy for the application, answers, and removes the statement");

        // the same statement works once
        list.Remove(subject);
        var second = Guid.NewGuid().ToString("N");
        File.WriteAllText(Path.Combine(world.Layout.StagedFolder, RequestProcessor.StatementFileName(second)), statement);
        Request(world, RequestKinds.Trust, RequestProcessor.StatementFileName(second), actor: "dev.test", id: second);
        await new RequestProcessor(world.Layout, world.Engine(), world.Log).ProcessAsync();
        check(ReadTrustResult(world, second) is { Ok: false } reused && reused.Message.Contains("deja folosită", StringComparison.Ordinal) && !list.Contains(subject), "Trust statements: a statement that was used cannot be used again");

        // a statement for another server, a damaged one and a request with a forged name
        var foreign = Guid.NewGuid().ToString("N");
        File.WriteAllText(Path.Combine(world.Layout.StagedFolder, RequestProcessor.StatementFileName(foreign)), TrustStatements.Issue(keys, subject, "Laptop Ana", new string('d', 32), DateTime.UtcNow));
        Request(world, RequestKinds.Trust, RequestProcessor.StatementFileName(foreign), id: foreign);
        var garbage = Guid.NewGuid().ToString("N");
        File.WriteAllText(Path.Combine(world.Layout.StagedFolder, RequestProcessor.StatementFileName(garbage)), "{ not json");
        Request(world, RequestKinds.Trust, RequestProcessor.StatementFileName(garbage), id: garbage);
        await new RequestProcessor(world.Layout, world.Engine(), world.Log).ProcessAsync();
        var forgedId = new string('e', 32);
        check(ReadTrustResult(world, foreign) is { Ok: false } && ReadTrustResult(world, garbage) is { Ok: false } && !list.Contains(subject)
            && RequestProcessor.Validate(new UpdateRequestFile(forgedId, "trust", "..\\x.bst", null, "dev", "", DateTime.UtcNow)) is not null
            && RequestProcessor.Validate(new UpdateRequestFile(forgedId, "trust", "upload-1.bsu", null, "dev", "", DateTime.UtcNow)) is not null
            && RequestProcessor.Validate(new UpdateRequestFile(forgedId, "trust", RequestProcessor.StatementFileName(forgedId), null, "dev", "", DateTime.UtcNow)) is null,
            "Trust statements: a statement for another server and a damaged one change nothing; a trust request can only name its own trust-<id>.bst file");

        // names in the list, and the revocation asked for by the application
        list.Add(subject, "dev.test", "test", DateTime.UtcNow, "Laptop Ana");
        var anchor = File.ReadAllText(world.Layout.TrustAnchorFile);
        list.SetName(subject, "  Laptop Ana 2 ");
        var renamed = list.Load().First(key => key.Fingerprint == subject).Name;
        var revoke = Guid.NewGuid().ToString("N");
        Request(world, RequestKinds.Untrust, subject, actor: "dev.test", id: revoke);
        await new RequestProcessor(world.Layout, world.Engine(), world.Log).ProcessAsync();
        var revoked = ReadTrustResult(world, revoke);
        var revokeAgain = Guid.NewGuid().ToString("N");
        Request(world, RequestKinds.Untrust, subject, actor: "dev.test", id: revokeAgain);
        await new RequestProcessor(world.Layout, world.Engine(), world.Log).ProcessAsync();
        check(anchor.Contains("\"names\"", StringComparison.Ordinal) && anchor.Contains("Laptop Ana", StringComparison.Ordinal) && renamed == "Laptop Ana 2" && !list.SetName(new string('a', 64), "x"),
            "Trust list: a key carries the name of its machine, the copy for the application publishes the names, a name can be changed");
        check(revoked is { Ok: true } && !list.Contains(subject) && list.Contains(signer) && !File.ReadAllText(world.Layout.TrustAnchorFile).Contains(subject, StringComparison.Ordinal)
            && ReadTrustResult(world, revokeAgain) is { Ok: false },
            "Trust list: a key is revoked on request of the application (the copy for the application is rewritten); revoking it again is refused");
        foreach (var key in list.Load().Where(key => key.Fingerprint != signer).ToList()) list.Remove(key.Fingerprint);
        var last = Guid.NewGuid().ToString("N");
        Request(world, RequestKinds.Untrust, signer, actor: "dev.test", id: last);
        await new RequestProcessor(world.Layout, world.Engine(), world.Log).ProcessAsync();
        check(ReadTrustResult(world, last) is { Ok: false } refusedLast && refusedLast.Message.Contains("singura", StringComparison.Ordinal) && list.Contains(signer)
            && RequestProcessor.Validate(new UpdateRequestFile(last, "untrust", "not-a-fingerprint", null, "dev", "", DateTime.UtcNow)) is not null
            && RequestProcessor.Validate(new UpdateRequestFile(last, "untrust", signer, null, "dev", "", DateTime.UtcNow)) is null,
            "Trust list: the last trusted key is never revoked by a request, and an untrust request must name a fingerprint");
    }

    private static TrustResultDocument? ReadTrustResult(World world, string id)
    {
        var path = Path.Combine(world.Layout.StateFolder, RequestProcessor.TrustResultFileName(id));
        return File.Exists(path) ? JsonSerializer.Deserialize<TrustResultDocument>(File.ReadAllText(path), InstallLayout.Json) : null;
    }
}
