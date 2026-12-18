using BlazorStoc.Checks;
using BlazorStoc.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PdfSharp.Pdf.IO;
using System.IO.Compression;
using System.Text.Json;


// Reports synchronously in the reporter's own execution context (Progress<T> would post to the thread pool).
sealed class SyncProgress<T>(Action<T> handler) : IProgress<T>
{
    public void Report(T value) => handler(value);
}


static class Assert
{
    // Runs the action and returns the expected exception (null when none, or a different one, was raised).
    public static async Task<TException?> ThrowsAsync<TException>(Func<Task> action) where TException : Exception
    {
        try { await action(); return null; }
        catch (TException exception) { return exception; }
        catch (Exception) { return null; }
    }
}


sealed class ConsoleLogger<T> : ILogger<T>
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        Console.WriteLine($"[{logLevel}] {formatter(state, exception)}");
        if (exception is not null) Console.WriteLine(exception);
    }
}


sealed class ManualTimeProvider : TimeProvider
{
    private DateTimeOffset now = new(2026, 9, 25, 12, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => now;
    public void Advance(TimeSpan span) => now += span;
}


sealed class FakeChangeSource : IChangeEventSource
{
    private readonly List<StoredChange> events = [];
    public bool FailNextRead { get; set; }
    public void Add(string type, string action, string id, int? projectId = null) =>
        events.Add(new(events.Count + 1, type, action, id, projectId, null, null, DateTime.UtcNow));
    public Task EnsureAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task<long> LatestIdAsync(CancellationToken cancellationToken) => Task.FromResult<long>(events.Count);
    public Task<IReadOnlyList<StoredChange>> ReadAfterAsync(long afterId, int limit, CancellationToken cancellationToken)
    {
        if (FailNextRead) { FailNextRead = false; throw new InvalidOperationException("Source unavailable"); }
        return Task.FromResult<IReadOnlyList<StoredChange>>(events.Where(change => change.Id > afterId).Take(limit).ToList());
    }
    public Task PurgeAsync(long throughId, DateTime olderThanUtc, CancellationToken cancellationToken) => Task.CompletedTask;
}


sealed class TestAccessControl(bool administrator, string username, bool productOperator = true) : IAccessControl
{
    public Task<bool> IsAdministratorAsync(CancellationToken cancellationToken = default) => Task.FromResult(administrator);
    public Task<bool> CanManageProductsAsync(CancellationToken cancellationToken = default) => Task.FromResult(productOperator);
    public Task<bool> CanManageBeneficiariesAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
    public Task<string?> GetUsernameAsync(CancellationToken cancellationToken = default) => Task.FromResult<string?>(username);
    public Task EnsureAdministratorAsync(CancellationToken cancellationToken = default) => administrator
        ? Task.CompletedTask
        : Task.FromException(new AccessDeniedException("Test access denied"));
    public Task EnsureProductOperatorAsync(CancellationToken cancellationToken = default) => productOperator ? Task.CompletedTask : Task.FromException(new AccessDeniedException("Test access denied"));
    public Task EnsureBeneficiaryOperatorAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}


sealed class FakeInventoryProductRepository(IReadOnlyList<Product> products, IReadOnlyList<ProductGroup> groups) : IProductRepository
{
    public Task<IReadOnlyList<Product>> GetProductsAsync(CancellationToken cancellationToken = default) => Task.FromResult(products);
    public Task<Product?> GetProductAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult(products.FirstOrDefault(product => product.Id == id));
    public Task<IReadOnlyList<ProductGroup>> GetGroupsAsync(CancellationToken cancellationToken = default) => Task.FromResult(groups);
    public Task CreateCategoryAsync(string category, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<ProductGroup> CreateSubcategoryAsync(string category, string subcategory, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task RenameCategoryAsync(string originalCategory, string newCategory, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<ProductGroup> UpdateSubcategoryAsync(ProductGroup original, string newSubcategory, string targetCategory, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task DeleteCategoryAsync(string category, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task ReorderCategoriesAsync(IReadOnlyList<string> orderedCategories, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task ReorderSubcategoriesAsync(string category, IReadOnlyList<string> orderedSubcategories, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task DeleteSubcategoryAsync(ProductGroup group, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<Product> CreateAsync(ProductInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<Product> UpdateAsync(Product original, ProductInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task DeleteAsync(Product original, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}


sealed class FakeProjectEquipment : IProjectEquipmentRepository
{
    public Task<IReadOnlyList<ProjectMovementEntry>> GetHistoryAsync(int projectId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ProjectMovementEntry>>([]);
    public Task<IReadOnlyList<ProjectProductNet>> GetProductProjectsAsync(int productId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ProjectProductNet>>([]);
}

sealed class FakeInventoryStockMovementRepository(IReadOnlyDictionary<int, int> inVehicles) : IStockMovementRepository
{
    public Task<IReadOnlyDictionary<int, int>> GetQuantitiesInVehiclesAsync(CancellationToken cancellationToken = default) => Task.FromResult(inVehicles);
    public Task<StockMovementPage> GetPageAsync(int productId, StockMovementQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<StockMovement?> GetAsync(int id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<StockMovementHistoryEntry>> GetHistoryAsync(int movementId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<ProjectStockMovement>> GetForProjectAsync(int projectId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<VehicleStock>> GetVehicleStocksAsync(int productId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<VehicleEquipment>> GetVehicleEquipmentAsync(int vehicleId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<StockMovement>> TransferFromVehicleAsync(VehicleTransfer transfer, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyDictionary<int, int>> GetMovementCountsByVehicleAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<StockMovementResult> CreateAsync(int productId, StockMovementInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<StockMovementResult> UpdateAsync(StockMovement original, StockMovementInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<int> DeleteAsync(StockMovement original, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<StockMovementResult> RegularizeNegativeStockAsync(int productId, int realWarehouseQuantity, string context, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<ExitOperationDetails?> GetOperationAsync(int operationId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task VoidExitOperationAsync(int operationId, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<ReturnableExit>> GetReturnableExitsAsync(int productId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ReturnableExit>>([]);
    public Task<IReadOnlyList<BeneficiaryEquipment>> GetBeneficiaryEquipmentAsync(int beneficiaryId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<BeneficiaryEquipment>>([]);
    public Task<IReadOnlyList<NetConsumption>> GetNetConsumptionAsync(int? projectId, int? beneficiaryId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<NetConsumption>>([]);
    public Task<IReadOnlyList<ExitLinePreview>> PreviewExitOperationAsync(IReadOnlyList<ExitOperationLine> lines, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<ExitOperationResult> CreateExitOperationAsync(IReadOnlyList<ExitOperationLine> lines, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<RegularizationItem>> GetToRegularizeAsync(RegularizationQuery? query = null, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<RegularizationItem>>([]);
    public Task<IReadOnlyList<FreeEntry>> GetFreeEntriesAsync(FreeEntryQuery query, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<FreeEntry>>([]);
    public Task<IReadOnlyList<StockMovement>> AttachToInvoiceAsync(IReadOnlyList<StockMovement> entries, int invoiceId, string reason, bool viaPickup = false, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<StockMovement> DetachFromInvoiceAsync(StockMovement entry, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}


// Records every movement CreateAsync receives (Task 1's inventory pickup applier checks), and can be told to fail
// for specific products to exercise partial-failure reporting without touching a real database.
sealed class FakeInventoryPickupMovementRepository(IReadOnlyDictionary<int, int> inVehicles, ISet<int>? failProductIds = null) : IStockMovementRepository
{
    public List<(int ProductId, StockMovementInput Input)> Created { get; } = [];
    // Free entries (Type null = recorded without a reason) and what was tied to an invoice.
    public List<FreeEntry> FreeEntries { get; } = [];
    public List<(IReadOnlyList<StockMovement> Entries, int InvoiceId, string Reason, bool ViaPickup)> Attached { get; } = [];
    public Task<IReadOnlyDictionary<int, int>> GetQuantitiesInVehiclesAsync(CancellationToken cancellationToken = default) => Task.FromResult(inVehicles);
    public Task<StockMovementResult> CreateAsync(int productId, StockMovementInput input, CancellationToken cancellationToken = default)
    {
        if (failProductIds?.Contains(productId) == true) throw new StockMovementOperationException("Esec de test");
        Created.Add((productId, input));
        var movement = new StockMovement(Created.Count, productId, input.Kind, input.Quantity ?? 0,
            input.Date ?? DateOnly.FromDateTime(DateTime.Now), input.Description, null, null, null, null,
            "test", 1, DateTime.UtcNow, DateTime.UtcNow, false, input.Destination);
        return Task.FromResult(new StockMovementResult(movement, 0));
    }
    public Task<StockMovementPage> GetPageAsync(int productId, StockMovementQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<StockMovement?> GetAsync(int id, CancellationToken cancellationToken = default) =>
        FreeEntries.FirstOrDefault(entry => entry.MovementId == id) is { } free
            ? Task.FromResult<StockMovement?>(new StockMovement(free.MovementId, free.ProductId, StockMovementKind.Entry, free.Quantity, free.Date, free.Description, null, null, null, null, free.Operator, 1, DateTime.UtcNow, DateTime.UtcNow))
            : throw new NotSupportedException();
    public Task<IReadOnlyList<StockMovementHistoryEntry>> GetHistoryAsync(int movementId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<ProjectStockMovement>> GetForProjectAsync(int projectId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<VehicleStock>> GetVehicleStocksAsync(int productId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<VehicleEquipment>> GetVehicleEquipmentAsync(int vehicleId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<StockMovement>> TransferFromVehicleAsync(VehicleTransfer transfer, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyDictionary<int, int>> GetMovementCountsByVehicleAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<StockMovementResult> UpdateAsync(StockMovement original, StockMovementInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<int> DeleteAsync(StockMovement original, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<StockMovementResult> RegularizeNegativeStockAsync(int productId, int realWarehouseQuantity, string context, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<ExitOperationDetails?> GetOperationAsync(int operationId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task VoidExitOperationAsync(int operationId, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<ReturnableExit>> GetReturnableExitsAsync(int productId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ReturnableExit>>([]);
    public Task<IReadOnlyList<BeneficiaryEquipment>> GetBeneficiaryEquipmentAsync(int beneficiaryId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<BeneficiaryEquipment>>([]);
    public Task<IReadOnlyList<NetConsumption>> GetNetConsumptionAsync(int? projectId, int? beneficiaryId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<NetConsumption>>([]);
    public Task<IReadOnlyList<ExitLinePreview>> PreviewExitOperationAsync(IReadOnlyList<ExitOperationLine> lines, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<ExitOperationResult> CreateExitOperationAsync(IReadOnlyList<ExitOperationLine> lines, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<RegularizationItem>> GetToRegularizeAsync(RegularizationQuery? query = null, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<RegularizationItem>>([]);
    public Task<IReadOnlyList<FreeEntry>> GetFreeEntriesAsync(FreeEntryQuery query, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<FreeEntry>>([.. FreeEntries.Where(entry => (query.ProductId is null || entry.ProductId == query.ProductId) && (query.Unspecified ? entry.Type is null : entry.Type is not null))]);
    public Task<IReadOnlyList<StockMovement>> AttachToInvoiceAsync(IReadOnlyList<StockMovement> entries, int invoiceId, string reason, bool viaPickup = false, CancellationToken cancellationToken = default)
    {
        Attached.Add((entries, invoiceId, reason, viaPickup));
        foreach (var entry in entries) FreeEntries.RemoveAll(free => free.MovementId == entry.Id);
        return Task.FromResult(entries);
    }
    public Task<StockMovement> DetachFromInvoiceAsync(StockMovement entry, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}


sealed class TestAuditTrail : IAuditTrail
{
    public List<AuditWrite> Entries { get; } = [];
    public Task RecordAsync(AuditWrite entry, CancellationToken cancellationToken = default) { Entries.Add(entry); return Task.CompletedTask; }
    public Task<IReadOnlyList<AuditEvent>> GetEventsAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AuditEvent>>(Array.Empty<AuditEvent>());
    public Task<AuditPage> QueryAsync(AuditQuery query, int page, int pageSize, int? window = null, CancellationToken cancellationToken = default) => Task.FromResult(AuditQueryRules.Page([], query, page, pageSize, window));
    public Task<AuditSummary> SummaryAsync(DateTime todayStartUtc, CancellationToken cancellationToken = default) => Task.FromResult(AuditQueryRules.Summary([], todayStartUtc));
    public Task<IReadOnlyDictionary<string, DateTime>> RemovalTimesAsync(IEnumerable<AuditEvent> events, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyDictionary<string, DateTime>>(new Dictionary<string, DateTime>());
}


sealed class TestWebHostEnvironment(string contentRootPath) : IWebHostEnvironment
{
    public string ApplicationName { get; set; } = "BlazorStoc.Checks";
    public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    public string WebRootPath { get; set; } = contentRootPath;
    public string EnvironmentName { get; set; } = "Test";
    public string ContentRootPath { get; set; } = contentRootPath;
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}


sealed class TestExpirySource(string key, List<ExpiryInstance> instances) : IExpirySource
{
    public bool Fail { get; set; }
    public List<ExpiryInstance> Instances { get; } = instances;
    public string Key => key;
    public string Category => "Categorie test";
    public string EventName => "Eveniment test";
    public IReadOnlyList<ExpiryPlaceholder> Placeholders { get; } = [new("obiect", "Denumirea obiectului", "Obiect test")];
    public Task<IReadOnlyList<ExpiryInstance>> GetInstancesAsync(CancellationToken cancellationToken = default) =>
        Fail ? Task.FromException<IReadOnlyList<ExpiryInstance>>(new InvalidOperationException("source unavailable")) : Task.FromResult<IReadOnlyList<ExpiryInstance>>(Instances.ToArray());
}


sealed class FakeMaintenanceReader(IReadOnlyList<MaintenanceDueItem> due, IReadOnlyList<ContractExpiryItem> expiries) : IMaintenanceNotificationReader
{
    public Task<IReadOnlyList<MaintenanceDueItem>> GetDueAsync(CancellationToken cancellationToken = default) => Task.FromResult(due);
    public Task<IReadOnlyList<ContractExpiryItem>> GetContractExpiriesAsync(CancellationToken cancellationToken = default) => Task.FromResult(expiries);
}


static class MapPinTestExtensions
{
    public static MapPinType With(this MapPinType type, Action<MapPinType> change) { var copy = type.Clone(); change(copy); return copy; }
}

// The two system user types, in memory, for the pages that render the user form.
sealed class FakeUserTypeRepository : IUserTypeRepository
{
    private static readonly UserTypeSummary[] Types =
    [
        new(1, AccessRoles.Administrator, "Acces complet", true, 1, Permissions.AllKeys.Count, 0),
        new(2, AccessRoles.LimitedUser, "Lucru curent", true, 1, Permissions.DefaultUserKeys.Count, 0)
    ];
    public Task<IReadOnlyList<UserTypeSummary>> GetTypesAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<UserTypeSummary>>(Types);
    public Task<UserTypeDetail?> GetAsync(long id, CancellationToken cancellationToken = default) =>
        Task.FromResult<UserTypeDetail?>(Types.Where(type => type.Id == id).Select(type => new UserTypeDetail(type, new HashSet<string>(Permissions.DefaultUserKeys))).FirstOrDefault());
    public Task<UserTypeDetail> CreateAsync(UserTypeInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<UserTypeDetail> UpdateAsync(UserTypeDetail original, UserTypeInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task DeleteAsync(UserTypeDetail original, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}

// In-memory nomenclator of currencies: the three the application starts with.
internal sealed class MemoryCurrencyRepository : ICurrencyRepository
{
    public List<Currency> Items { get; } = [new(1, "Lei", "RON", true, true, 1, 0, 0), new(2, "EURO", "EUR", true, false, 2, 0, 0), new(3, "USD", "USD", true, false, 3, 0, 0)];

    public Task<IReadOnlyList<Currency>> GetAllAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Currency>>([.. Items]);

    private Currency Current(Currency original)
    {
        var current = Items.FirstOrDefault(item => item.Id == original.Id);
        if (current is null || current.Version != original.Version) throw new CurrencyOperationException(CurrencyRules.StaleMessage);
        return current;
    }

    private Currency Put(Currency current, Currency updated) { updated = updated with { Version = current.Version + 1 }; Items[Items.IndexOf(current)] = updated; return updated; }

    public Task<Currency> CreateAsync(string name, string code, CancellationToken cancellationToken = default)
    {
        var text = CurrencyRules.Clean(name); var iso = CurrencyRules.CleanCode(code);
        if (CurrencyRules.Problem(text, iso, Items) is { } problem) throw new CurrencyOperationException(problem);
        var created = new Currency(Items.Count == 0 ? 1 : Items.Max(item => item.Id) + 1, text, iso, true, Items.Count == 0, Items.Count + 1, 0, 0);
        Items.Add(created);
        return Task.FromResult(created);
    }

    public Task<Currency> UpdateAsync(Currency original, string name, string code, string reason, CancellationToken cancellationToken = default)
    {
        var current = Current(original);
        var text = CurrencyRules.Clean(name); var iso = CurrencyRules.CleanCode(code);
        if (text == current.Name && iso == current.Code) throw new CurrencyOperationException(CurrencyRules.NoChangeMessage);
        if (CurrencyRules.Problem(text, iso, Items, current.Id) is { } problem) throw new CurrencyOperationException(problem);
        if (current.InUse && ChangeReasonRules.ValidationError(ChangeReasonRules.Normalize(reason)) is { } reasonError) throw new CurrencyOperationException(reasonError);
        return Task.FromResult(Put(current, current with { Name = text, Code = iso }));
    }

    public Task<Currency> SetActiveAsync(Currency original, bool active, CancellationToken cancellationToken = default)
    {
        var current = Current(original);
        if (!active && current.IsDefault) throw new CurrencyOperationException(CurrencyRules.DefaultCannotDeactivateMessage);
        return Task.FromResult(Put(current, current with { Active = active }));
    }

    public Task<Currency> SetDefaultAsync(Currency original, CancellationToken cancellationToken = default)
    {
        var current = Current(original);
        if (!current.Active) throw new CurrencyOperationException(CurrencyRules.DefaultMustBeActiveMessage);
        foreach (var other in Items.Where(item => item.IsDefault && item.Id != current.Id).ToList()) Put(other, other with { IsDefault = false });
        return Task.FromResult(Put(Current(original), Current(original) with { IsDefault = true }));
    }

    public Task<Currency> MoveAsync(Currency original, int direction, CancellationToken cancellationToken = default)
    {
        var current = Current(original);
        var index = Items.IndexOf(current); var other = index + Math.Sign(direction);
        if (other >= 0 && other < Items.Count) (Items[index], Items[other]) = (Items[other], Items[index]);
        for (var position = 0; position < Items.Count; position++) Items[position] = Items[position] with { SortOrder = position + 1 };
        return Task.FromResult(Items.First(item => item.Id == current.Id));
    }

    public Task DeleteAsync(Currency original, CancellationToken cancellationToken = default)
    {
        var current = Current(original);
        if (current.InUse) throw new CurrencyOperationException(CurrencyRules.DeleteBlockedMessage(current.InvoiceCount));
        if (current.IsDefault) throw new CurrencyOperationException(CurrencyRules.DefaultCannotDeleteMessage);
        Items.Remove(current);
        return Task.CompletedTask;
    }
}
