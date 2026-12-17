using Microsoft.Extensions.Configuration;
using MySqlConnector;
using BlazorStoc.Services;

namespace BlazorStoc.Checks;

public static partial class MariaExtendedChecks
{
    private static async Task CurrenciesAsync(IConfiguration configuration, IAccessControl admin, IAuditTrail audit, MySqlConnection probe)
    {
        var suffix = Suffix();
        var started = DateTime.UtcNow.AddSeconds(-1);
        var repository = new MariaCurrencyRepository(configuration, admin, audit);
        var invoices = new MariaSupplierInvoiceRepository(configuration, admin, audit);
        var suppliers = new MariaSupplierRepository(configuration, admin, audit);
        var created = new List<int>();
        // What the application writes at startup: the first three currencies (the first one is the default).
        var seeded = await CurrencySeeder.EnsureAsync(configuration);
        var seededList = await repository.GetAllAsync();
        Check(seeded.Seeded is 0 or 3 && seededList.Count >= 3 && seededList.Count(item => item.IsDefault) == 1 && seededList.Any(item => item.Name == "Lei" && item.Code == "RON") && seededList.Any(item => item.Name == "EURO" && item.Code == "EUR") && seededList.Any(item => item.Name == "USD" && item.Code == "USD"),
            "The nomenclator starts with Lei (RON), EURO (EUR) and USD (USD), one of them the default");
        int? supplierId = null;
        try
        {
            async Task<bool> Journaled(string action, int target) => (await audit.GetEventsAsync()).Any(item => item.TimestampUtc >= started && item.Action == action && item.EntityId == target.ToString());
            // Letters of the suffix make a code of three letters that is unique to this run.
            var letters = new string(suffix.Where(char.IsLetter).Concat("QXZ").Take(3).ToArray()).ToUpperInvariant();
            var first = await repository.CreateAsync($"Moneda Ext {suffix}", letters);
            created.Add(first.Id);
            var duplicateName = await Rejects<CurrencyOperationException>(() => repository.CreateAsync($"MONEDA-ext {suffix}", "AAA"), "A name equal to another one (ignoring case and separators) is refused");
            var duplicateCode = await Rejects<CurrencyOperationException>(() => repository.CreateAsync($"Alta Ext {suffix}", letters.ToLowerInvariant()), "A code already used is refused");
            var badCode = await Rejects<CurrencyOperationException>(() => repository.CreateAsync($"Cod Rau {suffix}", "AB1"), "A code that is not three letters is refused");
            Check(duplicateName is not null && duplicateCode is not null && badCode is not null && first.Active && !first.IsDefault && first.InvoiceCount == 0,
                "A currency has a unique name and a unique code of three letters; a new one is active, not default and unused");

            var all = await repository.GetAllAsync();
            Check(all.Count(item => item.IsDefault) == 1, "Exactly one currency is the default one");
            var defaultCurrency = all.Single(item => item.IsDefault);
            await Rejects<CurrencyOperationException>(() => repository.SetActiveAsync(defaultCurrency, false), "The default currency cannot be deactivated");
            await Rejects<CurrencyOperationException>(() => repository.DeleteAsync(defaultCurrency), "The default currency cannot be deleted");

            // Used by an invoice: the foreign key and the rule refuse the deletion; changing it needs a reason.
            var supplier = await suppliers.CreateAsync(new SupplierInput { Name = $"Furnizor Moneda {suffix}", Cui = SupplierChecks.ValidCui(Random.Shared.Next(1_000_000, 9_999_999)) });
            supplierId = supplier.Id;
            var invoice = await invoices.CreateAsync(new SupplierInvoiceInput { SupplierId = supplier.Id, Number = $"MON-{suffix}", Date = DateOnly.FromDateTime(DateTime.Now), Source = SupplierInvoiceSources.Manual, CurrencyId = first.Id });
            var read = (await invoices.GetForSupplierAsync(supplier.Id)).Single();
            first = (await repository.GetAllAsync()).Single(item => item.Id == first.Id);
            Check(invoice.CurrencyId == first.Id && read.CurrencyId == first.Id && read.Currency == first.Name && first.InvoiceCount == 1 && first.InUse,
                "An invoice keeps its currency; the nomenclator counts the invoices that use it");
            var blocked = await Rejects<CurrencyOperationException>(() => repository.DeleteAsync(first), "A currency used by an invoice cannot be deleted");
            var noReason = await Rejects<CurrencyOperationException>(() => repository.UpdateAsync(first, $"Moneda Ext2 {suffix}", letters, ""), "Changing a used currency needs a reason");
            Check(blocked is not null && noReason is not null, "A used currency is not deleted and is not changed without a reason");
            var renamed = await repository.UpdateAsync(first, $"Moneda Ext2 {suffix}", letters, "Corectare denumire in test");
            var unusedEdit = await repository.CreateAsync($"Nefolosita Ext {suffix}", "ZZY");
            created.Add(unusedEdit.Id);
            var unusedRenamed = await repository.UpdateAsync(unusedEdit, $"Nefolosita Ext2 {suffix}", "ZZY", "");
            Check(renamed.Name == $"Moneda Ext2 {suffix}" && unusedRenamed.Name == $"Nefolosita Ext2 {suffix}", "A used currency is changed with a reason, an unused one without");
            var stale = await Rejects<CurrencyOperationException>(() => repository.UpdateAsync(first, $"Veche Ext {suffix}", letters, "x"), "A change made on an old version is refused");
            Check(stale is not null, "A stale version is refused");

            // Active, default, order, delete of an unused one; every operation has its own journal action.
            var inactive = await repository.SetActiveAsync(unusedRenamed, false);
            var cannotDefault = await Rejects<CurrencyOperationException>(() => repository.SetDefaultAsync(inactive), "An inactive currency cannot become the default one");
            var active = await repository.SetActiveAsync(inactive, true);
            var before = (await repository.GetAllAsync()).Select(item => item.Id).ToList();
            await repository.MoveAsync(active, -1);
            var after = (await repository.GetAllAsync()).Select(item => item.Id).ToList();
            Check(cannotDefault is not null && after.IndexOf(active.Id) == before.IndexOf(active.Id) - 1, "A currency is deactivated, reactivated and moved in the order; an inactive one cannot be the default");
            var oldDefault = (await repository.GetAllAsync()).Single(item => item.IsDefault);
            var newDefault = await repository.SetDefaultAsync((await repository.GetAllAsync()).Single(item => item.Id == active.Id));
            Check(newDefault.IsDefault && (await repository.GetAllAsync()).Count(item => item.IsDefault) == 1, "Setting the default currency leaves exactly one default");
            await repository.SetDefaultAsync((await repository.GetAllAsync()).Single(item => item.Id == oldDefault.Id));
            await repository.DeleteAsync((await repository.GetAllAsync()).Single(item => item.Id == active.Id));
            created.Remove(active.Id);
            Check(await Journaled(AuditActions.AddCurrency, first.Id) && await Journaled(AuditActions.EditCurrency, first.Id) && await Journaled(AuditActions.DeactivateCurrency, active.Id)
                  && await Journaled(AuditActions.ActivateCurrency, active.Id) && await Journaled(AuditActions.MoveCurrency, active.Id) && await Journaled(AuditActions.SetDefaultCurrency, active.Id)
                  && await Journaled(AuditActions.DeleteCurrency, active.Id),
                "The journal names each operation on the currencies (add, edit, deactivate, activate, move, default, delete)");
            Check((await audit.GetEventsAsync()).Any(item => item.TimestampUtc >= started && item.Action == AuditActions.EditCurrency && item.EntityId == first.Id.ToString() && item.Motif.Contains("Corectare", StringComparison.Ordinal)),
                "The journal keeps the reason of the change of a used currency");

            // The foreign key refuses the deletion even when the rule is bypassed.
            var fk = false;
            try { await ExecuteAsync(probe, "DELETE FROM currencies WHERE id=@id", ("@id", first.Id)); } catch (MySqlException) { fk = true; }
            Check(fk, "The database itself refuses to delete a currency an invoice uses");

            // Completing the invoices taken by hand before the currency was kept: only when every entry names the same currency.
            var products = new MariaProductRepository(configuration, admin, audit);
            var movements = new MariaStockMovementRepository(configuration, admin, audit);
            var category = $"Ext Moneda Cat {suffix}"; var subcategory = $"Ext Moneda Sub {suffix}";
            await products.CreateCategoryAsync(category);
            await products.CreateSubcategoryAsync(category, subcategory);
            var product = await products.CreateAsync(new ProductInput { Name = $"Ext Moneda Produs {suffix}", Category = category, Subcategory = subcategory });
            try
            {
                async Task<SupplierInvoice> OldInvoice(string number, string source, params string[] descriptions)
                {
                    var made = await invoices.CreateAsync(new SupplierInvoiceInput { SupplierId = supplier.Id, Number = number, Date = DateOnly.FromDateTime(DateTime.Now), Source = source });
                    foreach (var description in descriptions)
                    {
                        var input = new StockMovementInput { Kind = StockMovementKind.Entry, Date = DateOnly.FromDateTime(DateTime.Now), Quantity = 1, Description = description, FreeType = FreeEntryType.Donation };
                        var entry = await movements.CreateAsync(product.Id, input);
                        await movements.AttachToInvoiceAsync([entry.Movement], made.Id, "Test moneda", true);
                    }
                    return made;
                }
                var sure = await OldInvoice($"OLD-EUR-{suffix}", SupplierInvoiceSources.Manual, "12,5 EURO, Factura nr. A", "3 EURO, Factura nr. A");
                var mixed = await OldInvoice($"OLD-MIX-{suffix}", SupplierInvoiceSources.Manual, "12,5 EURO, Factura nr. B", "3 USD, Factura nr. B");
                var ocr = await OldInvoice($"OLD-OCR-{suffix}", SupplierInvoiceSources.Ocr, "Cablu UTP, Preț: 7,5 EUR", "Priza, 3 ron");
                var xml = await OldInvoice($"OLD-XML-{suffix}", SupplierInvoiceSources.EFactura, "Intrare fara pret", "Camera 120 USD");
                var typed = await OldInvoice($"OLD-TXT-{suffix}", SupplierInvoiceSources.Manual, "descriere scrisa de utilizator");
                var result = await CurrencySeeder.EnsureAsync(configuration, audit);
                var byNumber = (await invoices.GetForSupplierAsync(supplier.Id)).ToDictionary(item => item.Number);
                Check(byNumber[sure.Number].Currency == "EURO" && byNumber[xml.Number].Currency == "USD" && byNumber[ocr.Number].CurrencyId is null && byNumber[mixed.Number].CurrencyId is null && byNumber[typed.Number].CurrencyId is null && result.Completed >= 1 && result.Seeded == 0,
                    "An old invoice (manual, OCR or e-Factura) whose entries that name a currency all name the same one gets it; a mixed one (EUR and RON) or one without a currency in any entry stays without (idempotent)");
                var second = await CurrencySeeder.EnsureAsync(configuration);
                Check(second.Completed == 0, "The completion writes nothing the second time");
                Check((await audit.GetEventsAsync()).Any(item => item.TimestampUtc >= started && item.Action == AuditActions.SetInvoiceCurrencies), "The journal names the completion of the currency on the old invoices");
            }
            finally
            {
                await DeleteMovementsNewestFirstAsync(movements, product.Id);
                await products.DeleteAsync((await products.GetProductAsync(product.Id))!, "Ext curatare");
                await ExecuteAsync(probe, "DELETE FROM subcategories WHERE name=@n", ("@n", subcategory));
                await ExecuteAsync(probe, "DELETE FROM categories WHERE name=@n", ("@n", category));
            }
        }
        finally
        {
            if (supplierId is { } owner)
            {
                await ExecuteAsync(probe, "DELETE FROM supplier_invoices WHERE supplier_id=@id", ("@id", owner));
                await ExecuteAsync(probe, "DELETE FROM suppliers WHERE id=@id", ("@id", owner));
            }
            foreach (var id in created) await ExecuteAsync(probe, "DELETE FROM currencies WHERE id=@id", ("@id", id));
        }
    }
}
