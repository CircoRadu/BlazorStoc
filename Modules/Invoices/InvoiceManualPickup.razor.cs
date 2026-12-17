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
    // The currencies of Nomenclator -> Monede (active ones, by their order); the default one is preselected. An empty nomenclator falls back to the three the pickup always offered.
    private IReadOnlyList<Currency> currencyList = [];
    private IEnumerable<(string Name, int? Id)> CurrencyChoices => currencyList.Count > 0
        ? currencyList.Select(item => (item.Name, (int?)item.Id)) : [("Lei", null), ("EURO", null), ("USD", null)];
    private int? CurrencyIdOf(string name) => currencyList.FirstOrDefault(item => item.Name == name)?.Id;
    private static readonly CultureInfo Ro = CultureInfo.GetCultureInfo("ro-RO");
    private const string RepeatedReason = "Produs repetat pe rânduri separate ale aceleiași facturi, introdus de utilizator la preluarea manuală";
    private const string FreeEntryReason = "Preluare manuală factură: intrarea liberă a fost legată de factură de utilizator";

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
        // Not null: the row stands for existing free entries of the product (tied to the invoice at the pickup), not for a new entry.
        public List<FreeEntry>? Free { get; set; }
        public bool IsFree => Free is not null;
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
    private string currency = "Lei";
    private string commonText = "";
    private bool commonEditedByUser;
    private bool loading = true, busy, choosing, addingSupplier, freeWizardOpen;
    private string? loadError, error, notice, pickupTypeError;
    private IReadOnlyList<ValidationItem>? validation;   // what the form lacks: the validation popup lists all of it at once
    private string pickupType = "";
    private SupplierInvoice? existingInvoice, createdInvoice;
    private Row? addingProductFor, removingRow, editingFree;
    private int addSupplierKey, addProductKey;

    private bool SuppliersUp => Modules.IsAvailable("furnizori");
    private string SupplierName => supplierList.FirstOrDefault(supplier => supplier.Id == supplierId)?.Name ?? "—";

    protected override async Task OnInitializedAsync()
    {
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
        currencyList = [.. (await CurrencyRepository.GetAllAsync(lifetime.Token)).Where(item => item.Active)];
        if (currencyList.Count > 0 && currencyList.All(item => item.Name != currency)) currency = (currencyList.FirstOrDefault(item => item.IsDefault) ?? currencyList[0]).Name;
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

    // ---- free entries ("Preia intrări libere") ----------------------------------------------------------------------------------------------------

    private IReadOnlySet<int> TakenEntryIds => rows.Where(row => row.IsFree).SelectMany(row => row.Free!).Select(entry => entry.MovementId).ToHashSet();
    private IReadOnlySet<int> FreeProductIds => rows.Where(row => row.IsFree && row.ProductId is not null).Select(row => row.ProductId!.Value).ToHashSet();
    private string ProductName(int? id) => products.FirstOrDefault(product => product.Id == id)?.Name ?? "—";

    private void OpenFreeWizard() { error = notice = null; freeWizardOpen = true; }
    private void CloseFreeWizard() => freeWizardOpen = false;

    // One row for each product: a product that already has a row of free entries on the invoice gets the new entries added to it.
    private Task FreeWizardDoneAsync(IReadOnlyList<FreeEntryPick> picks)
    {
        foreach (var pick in picks)
        {
            if (rows.FirstOrDefault(row => row.IsFree && row.ProductId == pick.ProductId) is { } existing)
            {
                var known = existing.Free!.Select(entry => entry.MovementId).ToHashSet();
                existing.Free.AddRange(pick.Entries.Where(entry => !known.Contains(entry.MovementId)));
                existing.Quantity = existing.Free.Sum(entry => entry.Quantity);
            }
            else rows.Add(new Row { Id = nextRowId++, ProductId = pick.ProductId, Free = [.. pick.Entries], Quantity = pick.Entries.Sum(entry => entry.Quantity) });
        }
        freeWizardOpen = false;
        return Task.CompletedTask;
    }

    private void EditFreeRow(Row row) { error = null; editingFree = row; }
    private void CloseFreeEdit() => editingFree = null;

    private Task FreeRowEditedAsync(IReadOnlyList<FreeEntry> entries)
    {
        if (editingFree is { } row && rows.Contains(row)) { row.Free = [.. entries]; row.Quantity = entries.Sum(entry => entry.Quantity); row.Error = null; }
        editingFree = null;
        return Task.CompletedTask;
    }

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
        if (row.IsFree) return true;
        if (row.ProductId is not null || row.Quantity is not null || row.Price.Trim().Length > 0) return true;
        var own = row.Description.Trim();
        return row.DescriptionEdited && own.Length > 0 && own != CommonText.Trim() && own != AutoDescription(row);
    }

    private string RowSummary(Row row)
    {
        var parts = new List<string>();
        if (row.IsFree) return $"{ProductName(row.ProductId)}, {row.Free!.Count} {(row.Free.Count == 1 ? "intrare liberă" : "intrări libere")}, {row.Quantity} buc.";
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

    // "2 rânduri noi devin intrări în stoc, iar 3 rânduri cu intrări libere se leagă de factură."
    private string PickupSummary
    {
        get
        {
            var pending = ValidRows;
            var free = pending.Count(row => row.IsFree);
            var fresh = pending.Count - free;
            var parts = new List<string>();
            if (fresh > 0) parts.Add($"{fresh} {(fresh == 1 ? "rând devine intrare în stoc" : "rânduri devin intrări în stoc")}");
            if (free > 0) parts.Add($"{free} {(free == 1 ? "rând cu intrări libere se leagă" : "rânduri cu intrări libere se leagă")} de factură");
            return string.Join(", iar ", parts) + ".";
        }
    }

    // The header and every row are checked first; the window with the choice total/partial opens only for a complete invoice.
    private async Task OpenPickupDialogAsync()
    {
        error = notice = null; pickupTypeError = null; validation = null;
        foreach (var row in rows) row.Error = null;
        // Everything the form lacks is collected first (the invoice and every row), then shown at once in the validation popup.
        var items = SupplierInvoiceRules.Problems(new SupplierInvoiceInput { SupplierId = supplierId, Number = invoiceNumber, Date = invoiceDate })
            .Select(text => new ValidationItem("Factura", text)).ToList();
        var pending = ValidRows;
        if (pending.Count == 0) items.Add(new ValidationItem("Produsele facturii", "Adaugă cel puțin un produs."));
        foreach (var row in pending)
        {
            var label = $"Rândul {rows.IndexOf(row) + 1}" + (row.ProductId is { } chosen ? $" ({ProductName(chosen)})" : "");
            var rowProblems = new List<string>();
            if (row.IsFree) { if (row.Free!.Count == 0) rowProblems.Add("nicio intrare liberă aleasă"); }
            else
            {
                if (row.ProductId is null) rowProblems.Add("alege produsul");
                if (row.Quantity is not > 0 || row.Quantity > StockMovementRules.MaxQuantity) rowProblems.Add($"cantitatea trebuie să fie între 1 și {StockMovementRules.MaxQuantity}");
                if (!TryPrice(row.Price, out _)) rowProblems.Add("introdu prețul (număr, cu zecimale după virgulă sau punct)");
                if (DescriptionOf(row).Trim().Length > StockMovementRules.MaxDescriptionLength) rowProblems.Add($"descrierea poate avea cel mult {StockMovementRules.MaxDescriptionLength} de caractere");
            }
            if (rowProblems.Count == 0) continue;
            row.Error = char.ToUpper(rowProblems[0][0]) + rowProblems[0][1..] + ".";
            items.AddRange(rowProblems.Select(problem => new ValidationItem("Produsele facturii", $"{label}: {problem}.")));
        }
        if (items.Count > 0) { validation = items; return; }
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
            var seen = rows.Where(row => row.Done && !row.IsFree && row.ProductId is not null).Select(row => row.ProductId!.Value).ToHashSet();
            foreach (var row in pending)
            {
                if (row.IsFree) await SaveFreeRowAsync(row);
                else await SaveRowAsync(row, !seen.Add(row.ProductId!.Value));
                if (row.Error is null) row.Done = true;
            }
            choosing = false;
            if (rows.All(row => row.Done))
            {
                var count = rows.Sum(row => row.IsFree ? row.Free!.Count : 1);
                var label = createdInvoice!.Label;
                var type = pickupType == SupplierInvoicePickupTypes.Partial ? "parțial" : "total";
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
                else createdInvoice = await SupplierInvoices.CreateAsync(new SupplierInvoiceInput { SupplierId = supplierId, Number = invoiceNumber, Date = invoiceDate, Source = SupplierInvoiceSources.Manual, PickupType = pickupType, CurrencyId = CurrencyIdOf(currency) }, lifetime.Token);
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

    // The free entries of the row are tied to the invoice (the stock does not change); one that was taken meanwhile is reported on the row.
    private async Task SaveFreeRowAsync(Row row)
    {
        row.Error = null;
        try
        {
            var found = new List<StockMovement>();
            foreach (var entry in row.Free!)
                if (await Movements.GetAsync(entry.MovementId, lifetime.Token) is { } movement) found.Add(movement);
            if (found.Count == 0) { row.Error = StockMovementRules.NothingToAttachMessage; return; }
            await Movements.AttachToInvoiceAsync(found, createdInvoice!.Id, FreeEntryReason, true, lifetime.Token);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { throw; }
        catch (Exception exception) when (exception is StockMovementOperationException or AccessDeniedException or PickupInProgressException) { row.Error = exception.Message; }
        catch (Exception exception)
        {
            Logger.LogError("Manual pickup free entries tying failed ({ErrorType}, database error {ErrorCode}).", exception.GetType().Name, (exception as MySqlConnector.MySqlException)?.ErrorCode);
            row.Error = "Legarea intrărilor libere nu a putut fi confirmată; verifică intrările produsului înainte să reîncerci.";
        }
    }

    // The page starts again: after a finished pickup, or when the user leaves the page with data typed and confirms it.
    private async Task ResetAsync()
    {
        supplierId = null; invoiceNumber = ""; invoiceDate = null; currency = (currencyList.FirstOrDefault(item => item.IsDefault) ?? currencyList.FirstOrDefault())?.Name ?? "Lei"; commonText = ""; commonEditedByUser = false;
        rows.Clear(); freeWizardOpen = false; editingFree = null;
        existingInvoice = createdInvoice = null; pickupType = ""; choosing = false; removingRow = null; error = null;
        try { await LoadProductsAsync(); } catch (Exception exception) when (exception is not OperationCanceledException) { /* the lists are read again at the next visit */ }
        tracker?.Rebase();
    }

    private string CurrentSnapshot() => FormSnapshot.Values(supplierId?.ToString(CultureInfo.InvariantCulture) ?? "", invoiceNumber, invoiceDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "", currency,
        commonEditedByUser ? commonText : "", string.Join("|", rows.Select(row => $"{row.ProductId}/{row.Quantity}/{row.Price}/{(row.DescriptionEdited ? row.Description : "")}/{(row.IsFree ? string.Join(",", row.Free!.Select(entry => entry.MovementId)) : "")}")));

    public void Dispose() { lifetime.Cancel(); lifetime.Dispose(); }
}
