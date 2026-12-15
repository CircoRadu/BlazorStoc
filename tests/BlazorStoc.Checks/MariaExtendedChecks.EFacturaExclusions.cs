using Microsoft.Extensions.Configuration;
using MySqlConnector;
using BlazorStoc.Services;

namespace BlazorStoc.Checks;

public static partial class MariaExtendedChecks
{
    private sealed class BusyGuard : IPickupGuard
    {
        public PickupStatus? Current { get; } = new("p", "ana", "Ana P.", DateTime.Now, DateTime.Now, 10, 3, 0, 0, 1, 1, 1, 10, PickupPhase.Downloading, null, null, false);
        public event Action? Changed { add { } remove { } }
        public void EnsureFree() => throw new PickupInProgressException(Current!);
        public PickupNotice? PendingNoticeFor(string? username) => null;
        public void AcknowledgeNotice(string id) { }
        public Task StopAsync(PickupStopMode mode, string requestedBy, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    // While the background pickup runs, entries into the stock and attaching entries to an invoice are refused with the name of the initiator.
    private static async Task PickupBlocksStockEntriesAsync(IConfiguration configuration, IAccessControl admin, IAuditTrail audit)
    {
        var repository = new MariaStockMovementRepository(configuration, admin, audit, null, new BusyGuard());
        var refused = "";
        try { await repository.CreateAsync(1, new StockMovementInput { Kind = StockMovementKind.Entry, Quantity = 1 }); } catch (StockMovementOperationException exception) { refused = exception.Message; }
        Check(refused.Contains("Ana P."), "While the RO-eFactura pickup runs a stock entry is refused and names who started it");
        var attach = "";
        try { await repository.AttachToInvoiceAsync([], 1, "motiv de test"); } catch (StockMovementOperationException exception) { attach = exception.Message; }
        Check(attach.Contains("Ana P."), "While the RO-eFactura pickup runs entries cannot be attached to an invoice");
    }

    // Nomenclator -> Emitenti exclusi din preluare RO-eFactura: add (CUI normalised, name, verified flag), no duplicates, remove, journal with its own actions, permission.
    private static async Task EFacturaExclusionsAsync(IConfiguration configuration, IAccessControl admin, IAuditTrail audit, MySqlConnection probe)
    {
        var service = new MariaEFacturaExclusions(configuration, admin, audit);
        var since = DateTime.UtcNow;
        await Task.Delay(30);
        try
        {
            await using (var clear = new MySqlCommand("DELETE FROM efactura_excluded_issuers WHERE cui IN ('7000000011','7000000012')", probe)) await clear.ExecuteNonQueryAsync();
            var added = await service.ExcludeAsync(" RO 7000000011 ", "Emitent Test SRL", true);
            await service.ExcludeAsync("7000000011", "Emitent Test SRL", true);   // twice: one row, one journal entry
            await service.ExcludeAsync("7000000012", "", false);
            var list = (await service.ListAsync()).Where(item => item.Cui.StartsWith("70000000")).ToList();
            Check(added.Cui == "7000000011" && list.Count == 2 && list.Any(item => item.Cui == "7000000011" && item.Verified && item.Name == "Emitent Test SRL") && list.Any(item => item.Cui == "7000000012" && !item.Verified), "Excluded issuers: the CUI is normalised, saved with the name and the verified flag, never twice");
            var refused = false;
            try { await service.ExcludeAsync("1", "x", false); await service.ExcludeAsync("abc", "x", false); } catch (ProductOperationException) { refused = true; }
            Check(refused, "Excluded issuers: a value that is not a CUI is refused");
            Check(await service.IncludeAsync("7000000011") && !await service.IncludeAsync("7000000011") && (await service.ListAsync()).All(item => item.Cui != "7000000011"), "Excluded issuers: removing puts the issuer back once; removing again does nothing");
            var events = (await audit.GetEventsAsync()).Where(item => item.TimestampUtc > since).ToList();
            Check(events.Count(item => item.Action == AuditActions.ExcludeEFacturaIssuer) == 2 && events.Count(item => item.Action == AuditActions.IncludeEFacturaIssuer) == 1, "Excluded issuers: each exclusion and re-inclusion is journaled once with its own action");
        }
        finally
        {
            await using var clear = new MySqlCommand("DELETE FROM efactura_excluded_issuers WHERE cui IN ('7000000011','7000000012')", probe);
            await clear.ExecuteNonQueryAsync();
        }
    }
}
