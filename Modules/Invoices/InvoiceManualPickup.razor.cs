using System.Globalization;
using BlazorStoc.Components.Shared;
using BlazorStoc.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace BlazorStoc.Components.Pages;

// Preluare manuală factură nouă: the invoice is typed by hand (supplier, number, date, currency, one row for each product) and taken in one go. The price and the currency
// only build the text of the description of the entry; they are not kept anywhere else. The declared kind of the pickup (total or partial) is kept on the invoice.
public partial class InvoiceManualPickup
{
    private static readonly string[] Currencies = ["Lei", "EURO", "USD"];
    private static readonly CultureInfo Ro = CultureInfo.GetCultureInfo("ro-RO");
    private const string RepeatedReason = "Produs repetat pe rânduri separate ale aceleiași facturi, introdus de utilizator la preluarea manuală";

    private sealed class Row
    {
        public int Id { get; init; }
        public int? ProductId { get; set; }
        public int? Quantity { get; set; }
        public string Price { get; set; } = "";
        public string Description { get; set; } = "";
        public bool DescriptionEdited { get; set; }
        public bool Done { get; set; }
        public string? Error { get; set; }
    }

    [Inject] private BlazorStoc.Modules.ModuleRegistry Modules { get; set; } = default!;

    private readonly CancellationTokenSource lifetime = new();
    private UnsavedChangesTracker? tracker;
    private IReadOnlyList<Supplier> supplierList = [];
    private IReadOnlyList<SelectOption> supplierOptions = [];
    private IReadOnlyList<Product> products = [];
    private IReadOnlyList<SelectOption> productOptions = [];
    private IReadOnlyList<ProductGroup> groups = [];
    private readonly List<Row> rows = [];
    private int nextRowId = 1;
    private int? supplierId;
    private string invoiceNumber = "";
    private DateOnly? invoiceDate;
    private string currency = Currencies[0];
    private string commonText = "";
    private bool commonEditedByUser;
    private bool loading = true, busy, choosing, addingSupplier;
    private string? loadError, error, notice, pickupTypeError;
    private string pickupType = "";
    private SupplierInvoice? existingInvoice, createdInvoice;
    private Row? addingProductFor, removingRow;
    private int addSupplierKey, addProductKey;

    private bool SuppliersUp => Modules.IsAvailable("furnizori");
    private string SupplierName => supplierList.FirstOrDefault(supplier => supplier.Id == supplierId)?.Name ?? "—";

    protected override async Task OnInitializedAsync()
    {
        rows.Add(NewRow());
        try
        {
            if (!await Access.HasModuleWriteAsync("preluare-factura", lifetime.Token)) loadError = "Nu ai dreptul să preiei facturi.";
            else await LoadListsAsync();
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception exception)
        {
            Logger.LogError("Manual pickup loading failed ({ErrorType}).", exception.GetType().Name);
            loadError = "Furnizorii și produsele nu au putut fi încărcate. Reîncarcă pagina.";
        }
        loading = false;
    }

    private async Task LoadListsAsync()
    {
        supplierList = SuppliersUp ? await Suppliers.GetSuppliersAsync(lifetime.Token) : [];
        supplierOptions = [.. supplierList.OrderBy(supplier => supplier.Name, StringComparer.CurrentCultureIgnoreCase).Select(supplier => new SelectOption(supplier.Id, supplier.Name, supplier.Cui))];
        await LoadProductsAsync();
        groups = await ProductsRepository.GetGroupsAsync(lifetime.Token);
    }

    private async Task LoadProductsAsync()
    {
        products = await ProductsRepository.GetProductsAsync(lifetime.Token);
        productOptions = [.. products.OrderBy(product => product.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(product => new SelectOption(product.Id, product.Name, product.Description))];   // only the code of the product is shown; the description still helps the search
    }

    private Row NewRow() => new() { Id = nextRowId++ };

    // ---- header -----------------------------------------------------------------------------------------------------------------------------------

    private Task SupplierChanged(int? id) { supplierId = id; return Task.CompletedTask; }

    // "Factura nr. <number>, emisă în <date>, <supplier>" while the three are known and the user did not write his own text.
    private string AutoCommon => supplierId is not null && invoiceNumber.Trim().Length > 0 && invoiceDate is { } issued
        ? $"Factura nr. {invoiceNumber.Trim()}, emisă în {StockMovementRules.DisplayDate(issued)}, {SupplierName}" : "";
    private string CommonText => commonEditedByUser ? commonText : AutoCommon;
    private void CommonEdited(string? value) { commonText = value ?? ""; commonEditedByUser = true; }

    // ---- rows -------------------------------------------------------------------------------------------------------------------------------------

    private void AddRow() => rows.Add(NewRow());

    private bool TryPrice(string text, out decimal price)
    {
        price = 0;
        var normalized = text.Trim().Replace(',', '.');
        return normalized.Length > 0 && decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out price) && price >= 0 && price < 1_000_000_000m;
    }

    // "<Preț> <Monedă>, <descriere comună>" until the user writes the description of the row himself.
    private string AutoDescription(Row row)
    {
        var common = CommonText.Trim();
        if (!TryPrice(row.Price, out var price)) return common;
        var text = $"{price.ToString("0.##", Ro)} {currency}";
        return common.Length == 0 ? text : $"{text}, {common}";
    }

    private string DescriptionOf(Row row) => row.DescriptionEdited ? row.Description : AutoDescription(row);
    private void EditDescription(Row row, string value) { row.Description = value; row.DescriptionEdited = true; }

    private bool HasData(Row row)
    {
        if (row.ProductId is not null || row.Quantity is not null || row.Price.Trim().Length > 0) return true;
        var own = row.Description.Trim();
        return row.DescriptionEdited && own.Length > 0 && own != CommonText.Trim() && own != AutoDescription(row);
    }

    private string RowSummary(Row row)
    {
        var parts = new List<string>();
        if (row.ProductId is { } id && products.FirstOrDefault(product => product.Id == id) is { } product) parts.Add(product.Name);
        if (row.Quantity is { } quantity) parts.Add($"cantitate {quantity}");
        if (row.Price.Trim().Length > 0) parts.Add($"preț {row.Price.Trim()} {currency}");
        if (parts.Count == 0) parts.Add("descriere proprie");
        return string.Join(", ", parts);
    }

    private string RemovedSummary => removingRow is null ? "" : RowSummary(removingRow);

    // An empty row is removed at once; a row that holds data first shows a warning window: "Continuă ștergerea" removes it, "Anulează" keeps it. No word has to be typed.
    private void RemoveRow(Row row)
    {
        if (HasData(row)) { removingRow = row; return; }
        RemoveNow(row);
    }

    private void RemoveNow(Row row)
    {
        rows.Remove(row);
        if (rows.Count == 0) rows.Add(NewRow());
    }

    private void ConfirmRemove()
    {
        if (removingRow is { } row) RemoveNow(row);
        removingRow = null;
    }

    private void CancelRemove() => removingRow = null;

    // ---- popups to add a supplier / a product -----------------------------------------------------------------------------------------------------

    private void OpenAddSupplier() { addSupplierKey++; addingSupplier = true; }
    private void CloseAddSupplier() => addingSupplier = false;

    private async Task SupplierAddedAsync(Supplier saved)
    {
        addingSupplier = false;
        try { await LoadListsAsync(); } catch (Exception exception) when (exception is not OperationCanceledException) { error = "Lista furnizorilor nu a putut fi reîncărcată."; }
        supplierId = saved.Id;
    }

    private void OpenAddProduct(Row row) { addProductKey++; addingProductFor = row; }
    private void CloseAddProduct() => addingProductFor = null;

    private async Task ProductAddedAsync(Product saved)
    {
        var row = addingProductFor;
        addingProductFor = null;
        try { await LoadProductsAsync(); } catch (Exception exception) when (exception is not OperationCanceledException) { error = "Lista produselor nu a putut fi reîncărcată."; }
        if (row is not null && rows.Contains(row)) row.ProductId = saved.Id;
    }

    // ---- the pickup -------------------------------------------------------------------------------------------------------------------------------

    private List<Row> ValidRows => [.. rows.Where(row => !row.Done)];

    // The header and every row are checked first; the window with the choice total/partial opens only for a complete invoice.
    private async Task OpenPickupDialogAsync()
    {
        error = notice = null; pickupTypeError = null;
        foreach (var row in rows) row.Error = null;
        try { SupplierInvoiceRules.Validated(new SupplierInvoiceInput { SupplierId = supplierId, Number = invoiceNumber, Date = invoiceDate }); }
        catch (SupplierInvoiceOperationException exception) { error = exception.Message; return; }
        var pending = ValidRows;
        if (pending.Count == 0) { error = "Adaugă cel puțin un produs."; return; }
        var problems = 0;
        foreach (var row in pending)
        {
            if (row.ProductId is null) row.Error = "Alege produsul.";
            else if (row.Quantity is not > 0 || row.Quantity > StockMovementRules.MaxQuantity) row.Error = $"Cantitatea trebuie să fie între 1 și {StockMovementRules.MaxQuantity}.";
            else if (!TryPrice(row.Price, out _)) row.Error = "Introdu prețul (număr, cu zecimale după virgulă sau punct).";
            else if (DescriptionOf(row).Trim().Length > StockMovementRules.MaxDescriptionLength) row.Error = $"Descrierea poate avea cel mult {StockMovementRules.MaxDescriptionLength} de caractere.";
            if (row.Error is not null) problems++;
        }
        if (problems > 0) { error = problems == 1 ? "Un rând are date lipsă sau greșite." : $"{problems} rânduri au date lipsă sau greșite."; return; }
        try { existingInvoice = createdInvoice ?? await FindInvoiceAsync(); }
        catch (Exception exception) when (exception is SupplierInvoiceOperationException or AccessDeniedException) { error = exception.Message; return; }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { return; }
        catch (Exception exception)
        {
            Logger.LogError("Manual pickup invoice lookup failed ({ErrorType}).", exception.GetType().Name);
            error = "Factura nu a putut fi verificată în registru. Reîncearcă.";
            return;
        }
        pickupType = "";
        choosing = true;
    }

    // The same invoice may be in the register already, also as e-Factura writes its number (EMPTM26 900 for the 900 typed here).
    private async Task<SupplierInvoice?> FindInvoiceAsync()
    {
        var number = invoiceNumber.Trim();
        return await SupplierInvoices.FindAsync(supplierId!.Value, number, lifetime.Token)
            ?? (invoiceDate is { } issued ? (await SupplierInvoices.GetForSupplierAsync(supplierId.Value, lifetime.Token)).FirstOrDefault(item => item.Date == issued && EFacturaNumberMatch.Matches(number, item.Number)) : null);
    }

    private void CancelPickup() { if (!busy) { choosing = false; pickupTypeError = null; } }

    private async Task ConfirmPickupAsync()
    {
        if (busy) return;
        if (SupplierInvoicePickupTypes.Normalize(pickupType).Length == 0) { pickupTypeError = "Alege dacă factura s-a preluat total sau parțial."; return; }
        pickupTypeError = null;
        busy = true;
        error = notice = null;
        StateHasChanged();
        try
        {
            if (!await EnsureInvoiceAsync()) return;
            var pending = ValidRows;
            var seen = rows.Where(row => row.Done && row.ProductId is not null).Select(row => row.ProductId!.Value).ToHashSet();
            foreach (var row in pending)
            {
                var repeated = !seen.Add(row.ProductId!.Value);
                await SaveRowAsync(row, repeated);
                if (row.Error is null) row.Done = true;
            }
            choosing = false;
            if (rows.All(row => row.Done))
            {
                var count = rows.Count;
                var label = createdInvoice!.Label;
                var type = SupplierInvoicePickupTypes.Name(pickupType).ToLowerInvariant();
                await ResetAsync();
                notice = $"Factura {label} a fost preluată {type}: {count} {(count == 1 ? "intrare înregistrată" : "intrări înregistrate")}.";
            }
            else error = "Unele rânduri nu au fost salvate; vezi mesajele de pe rânduri. Cele salvate nu se salvează a doua oară la o nouă încercare.";
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        finally { busy = false; }
    }

    // The invoice is recorded once (a retry after an error reuses it); one that exists already is continued and gets the declared type.
    private async Task<bool> EnsureInvoiceAsync()
    {
        try
        {
            if (createdInvoice is null)
            {
                var found = await FindInvoiceAsync();
                if (found is not null)
                {
                    await SupplierInvoices.SetPickupTypeAsync(found, pickupType, lifetime.Token);
                    createdInvoice = found with { PickupType = pickupType };
                }
                else createdInvoice = await SupplierInvoices.CreateAsync(new SupplierInvoiceInput { SupplierId = supplierId, Number = invoiceNumber, Date = invoiceDate, Source = SupplierInvoiceSources.Manual, PickupType = pickupType }, lifetime.Token);
            }
            else if (createdInvoice.PickupType != pickupType)
            {
                await SupplierInvoices.SetPickupTypeAsync(createdInvoice, pickupType, lifetime.Token);
                createdInvoice = createdInvoice with { PickupType = pickupType };
            }
            return true;
        }
        catch (Exception exception) when (exception is SupplierInvoiceOperationException or AccessDeniedException or PickupInProgressException) { error = exception.Message; choosing = false; return false; }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { return false; }
        catch (Exception exception)
        {
            Logger.LogError("Manual pickup invoice recording failed ({ErrorType}, database error {ErrorCode}).", exception.GetType().Name, (exception as MySqlConnector.MySqlException)?.ErrorCode);
            error = "Factura nu a putut fi înregistrată. Nimic nu a fost salvat; verifică și reîncearcă.";
            choosing = false;
            return false;
        }
    }

    private async Task SaveRowAsync(Row row, bool repeatedOnPage)
    {
        row.Error = null;
        var description = DescriptionOf(row).Trim();
        if (description.Length == 0) description = AutoDescription(row).Trim();
        if (description.Length == 0) description = createdInvoice is { } invoice ? $"Factura nr. {invoice.Number}, {invoice.SupplierName}" : "Preluare manuală factură";
        try
        {
            var input = new StockMovementInput
            {
                Kind = StockMovementKind.Entry, Date = StockMovementRules.Today, Quantity = row.Quantity, Description = description,
                InvoiceId = createdInvoice!.Id, InvoiceQuantity = row.Quantity, DuplicateReason = repeatedOnPage ? RepeatedReason : ""
            };
            await Movements.CreateAsync(row.ProductId!.Value, input, lifetime.Token);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { throw; }
        catch (InvoiceEntryWarningException exception) { row.Error = exception.Message + " Dacă vrei totuși intrarea, adaug-o din pagina produsului, la „Factură existentă”."; }
        catch (Exception exception) when (exception is StockMovementOperationException or AccessDeniedException) { row.Error = exception.Message; }
        catch (Exception exception)
        {
            Logger.LogError("Manual pickup saving failed ({ErrorType}, database error {ErrorCode}).", exception.GetType().Name, (exception as MySqlConnector.MySqlException)?.ErrorCode);
            row.Error = "Salvarea nu a putut fi confirmată; verifică stocul produsului înainte să reîncerci.";
        }
    }

    // The page starts again: after a finished pickup, or when the user leaves the page with data typed and confirms it.
    private async Task ResetAsync()
    {
        supplierId = null; invoiceNumber = ""; invoiceDate = null; currency = Currencies[0]; commonText = ""; commonEditedByUser = false;
        rows.Clear(); rows.Add(NewRow());
        existingInvoice = createdInvoice = null; pickupType = ""; choosing = false; removingRow = null; error = null;
        try { await LoadProductsAsync(); } catch (Exception exception) when (exception is not OperationCanceledException) { /* the lists are read again at the next visit */ }
        tracker?.Rebase();
    }

    private string CurrentSnapshot() => FormSnapshot.Values(supplierId?.ToString(CultureInfo.InvariantCulture) ?? "", invoiceNumber, invoiceDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "", currency,
        commonEditedByUser ? commonText : "", string.Join("|", rows.Select(row => $"{row.ProductId}/{row.Quantity}/{row.Price}/{(row.DescriptionEdited ? row.Description : "")}")));

    public void Dispose() { lifetime.Cancel(); lifetime.Dispose(); }
}
