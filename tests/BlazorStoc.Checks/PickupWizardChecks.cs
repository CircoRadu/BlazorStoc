using Microsoft.Extensions.Configuration;
using BlazorStoc.Components.Pages;
using BlazorStoc.Services;
using Bunit;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace BlazorStoc.Checks;

// The invoice pickup wizard (Produse -> Preluare factura) with real services on a generated invoice: values that are not numbers, the window
// with the invoice, and the work kept when going back and forth between the steps.
public static class PickupWizardChecks
{
    private sealed class TestTessdata : IWebHostEnvironmentTessdataPath
    {
        public string Path { get; } = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "Tessdata");
    }

    private sealed class NoTemplates : IInvoiceTemplateService
    {
        public Task<IReadOnlyList<InvoiceTemplateRecord>> GetAllAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<InvoiceTemplateRecord>>([]);
        public Task<IReadOnlyList<InvoiceTemplateInfo>> ListAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<InvoiceTemplateRecord?> GetAsync(int id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<InvoiceTemplateModel?> GetModelAsync(int id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<InvoiceTemplateRecord> CreateAsync(InvoiceTemplateInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<InvoiceTemplateRecord> SaveAsync(InvoiceTemplateInfo original, InvoiceTemplateInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<InvoiceTemplateInfo> SetActiveAsync(InvoiceTemplateInfo original, bool active, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<InvoiceTemplateInfo> UpdateDetailsAsync(InvoiceTemplateInfo original, InvoiceTemplateInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteAsync(InvoiceTemplateInfo original, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    public static async Task RunAsync(Action<bool, string> check)
    {
        var access = new TestAccessControl(true, "pickup.admin");
        var store = new InvoiceAnalysisStore(TimeProvider.System);
        var repository = new DemoProductRepository(access);
        var invoice = InvoiceFixtures.Make(new InvoiceSpec("ro-lines", 4, SupplierName: "Furnizor Test SRL", SupplierCui: "RO12345678", Number: "FT 1"), InvoiceFixtures.MakeRows(4, 5));

        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddLogging();
        context.Services.AddSingleton<IAccessControl>(access);
        context.Services.AddSingleton<IInvoiceAnalysisStore>(store);
        context.Services.AddScoped<IInvoiceAnalysisService>(_ => new InvoiceAnalysisService(new InvoicePdfReader(new TestTessdata()), store, access));
        context.Services.AddSingleton<IInvoiceTemplateService>(new NoTemplates());
        context.Services.AddSingleton<IProductRepository>(repository);
        context.Services.AddSingleton<IProductParameterRepository>(new DemoProductParameterRepository());
        context.Services.AddSingleton<IProductTagRepository>(new DemoProductTagRepository());
        context.Services.AddSingleton<ISubcategoryTree>(provider => new DemoSubcategoryTree(provider.GetRequiredService<IProductRepository>()));
        context.Services.AddSingleton<ICatalogSettings, DemoCatalogSettings>();
        context.Services.AddSingleton<IStockMovementRepository>(new FakeInventoryStockMovementRepository(new Dictionary<int, int>()));
        context.Services.AddSingleton<IProductImageStore>(new DemoProductImageStore());
        context.Services.AddSupplierFakes();
        context.Services.AddScoped<UnsavedChanges>();
        context.Services.AddSingleton(new InvoiceLabSettings(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build()));

        var leaveGuard = context.Services.GetRequiredService<UnsavedChanges>();
        var cut = context.Render<InvoicePickup>();
        cut.WaitForAssertion(() => cut.Find("input[type=file]"), TimeSpan.FromSeconds(10));
        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary(invoice.Pdf, "factura-test.pdf", null, "application/pdf"));
        cut.WaitForAssertion(() => { if (!cut.FindAll("button").Any(button => button.TextContent.Contains("Pasul următor") && !button.HasAttribute("aria-disabled"))) throw new Exception("pending"); }, TimeSpan.FromSeconds(60));
        var rowsRead = cut.FindAll("tbody tr").Count;
        check(rowsRead == invoice.Rows.Count, $"Pickup wizard: step 1 reads the rows of the generated invoice ({rowsRead} of {invoice.Rows.Count})");

        void Click(string text) => cut.FindAll("button").First(button => button.TextContent.Contains(text)).Click();
        void WaitStep2() => cut.WaitForAssertion(() => { if (cut.FindAll("table.pickup-match").Count == 0) throw new Exception("pending"); }, TimeSpan.FromSeconds(10));
        AngleSharp.Dom.IElement Cell(int row, string columnTitle) => cut.FindAll("table.pickup-match tbody tr")[row].QuerySelectorAll("input.pickup-cell").First(input => (input.GetAttribute("aria-label") ?? "").StartsWith(columnTitle, StringComparison.OrdinalIgnoreCase));

        Click("Pasul următor");
        WaitStep2();
        var titles = cut.FindAll("table.pickup-match thead th").Select(th => th.TextContent.Trim()).ToArray();
        var quantityTitle = titles.First(title => title.StartsWith("Cantit", StringComparison.OrdinalIgnoreCase));
        var priceTitle = titles.First(title => title.StartsWith("Pre", StringComparison.OrdinalIgnoreCase));
        check(cut.FindAll("input.pickup-cell.invalid").Count == 0, "Pickup wizard: values read as numbers have no red background");

        // Quantity, prices and taxes take only numbers: digits and one comma (the browser refuses the rest as it is typed; the server cleans what arrives).
        check(Cell(0, quantityTitle).HasAttribute("data-numeric") && Cell(0, priceTitle).HasAttribute("data-numeric") && !cut.FindAll("table.pickup-match textarea").Any(area => area.HasAttribute("data-numeric")) &&
              cut.FindAll("table.pickup-match input.pickup-cell[data-numeric]").All(input => (input.GetAttribute("aria-label") ?? "").Split(',')[0] is not ("Cod" or "UM")),
            "Pickup wizard: quantity, price and tax fields are marked as numeric fields (the name, the code and the unit are not)");
        Cell(2, quantityTitle).Change("1a2,3,4b");
        check(Cell(2, quantityTitle).GetAttribute("value") == "12,34", "Pickup wizard: letters and a second comma are removed from a numeric field");
        Cell(2, quantityTitle).Change("1");

        // A quantity and a price that are not numbers turn red; a number turns them back; an empty price is not a number either.
        Cell(0, quantityTitle).Change("doua");
        Cell(1, priceTitle).Change(",");
        check(Cell(0, quantityTitle).ClassList.Contains("invalid") && Cell(1, priceTitle).ClassList.Contains("invalid") && cut.FindAll("input.pickup-cell.invalid").Count == 2,
            "Pickup wizard: a quantity or a price that is not read as a number has a red background (and only those)");
        // One generic message per row, with an exclamation icon, under the name field of the row (not under each red field).
        var warnings = cut.FindAll("table.pickup-match .pickup-row-warning");
        check(warnings.Count == 2 && warnings.All(warning => warning.TextContent.Contains("Atenție: unele valori din acest rând nu sunt numere") && warning.QuerySelector(".pickup-warning-icon")?.TextContent == "!") &&
              warnings.All(warning => warning.ParentElement!.ClassList.Contains("pickup-col-name")),
            "Pickup wizard: a generic warning with an exclamation icon appears under the name field of each row that has a value that is not a number");
        Cell(1, quantityTitle).Change("");
        check(cut.FindAll(".pickup-row-warning").Count == 2, "Pickup wizard: several wrong values on one row give one warning, not one for each");
        Cell(1, quantityTitle).Change("3");
        Cell(0, quantityTitle).Change("2");
        check(!Cell(0, quantityTitle).ClassList.Contains("invalid") && Cell(1, priceTitle).ClassList.Contains("invalid") && cut.FindAll(".pickup-row-warning").Count == 1, "Pickup wizard: correcting the values of a row removes its red backgrounds and its warning");
        Cell(1, priceTitle).Change("");
        check(Cell(1, priceTitle).ClassList.Contains("invalid"), "Pickup wizard: a missing price is red too");
        Cell(1, priceTitle).Change("12,5");

        var link = cut.Find("a[href*='/facturi/preluare-pdf/factura/']");
        var viewerHref = link.GetAttribute("href")!;
        check(link.GetAttribute("target") == "invoice-viewer" && (link.GetAttribute("onclick") ?? "").Contains("window.open") && link.TextContent.Contains("fereastră nouă"),
            "Pickup wizard: step 2 offers the invoice in a window of its own (detachable)");

        // A product prepared for row 0, then back to step 1 and forward again: the corrections and the prepared product are still there.
        // Once the pickup has started, any way out asks first and names the step; staying changes nothing, leaving drops the invoice read.
        leaveGuard.Request(() => Task.CompletedTask);
        var leaveNotice = leaveGuard.Pending?.Notice;
        check(leaveGuard.HasUnsavedChanges && leaveNotice is { Step: 2, StepCount: 4, StepTitle: "Potrivirea produselor" } && leaveNotice.Lost.Count >= 2, "Pickup wizard: leaving the pickup after step 1 started asks first, naming the step and what is lost");
        leaveGuard.Cancel();
        var missingNotes = cut.FindAll("table.pickup-match .pickup-code-note:not(.neutral)").Count;
        check(missingNotes > 0 && cut.FindAll("table.pickup-match .pickup-code-note:not(.neutral)").All(note => note.TextContent.Contains("nu există în gestiune")) && cut.FindAll("table.pickup-match input.pickup-cell.no-match").Count == (cut.FindAll("table.pickup-match thead th.pickup-col-code").Count > 0 ? missingNotes : 0),
            $"Pickup wizard: a taken row whose code is not in the catalog shows the red note under its fields and a red code field (notes {missingNotes}, red fields {cut.FindAll("table.pickup-match input.pickup-cell.no-match").Count}, all notes {cut.FindAll(".pickup-code-note").Count}, rows {cut.FindAll("table.pickup-match tbody tr").Count})");
        cut.FindAll("button").First(button => button.TextContent.Contains("Pregătește un produs nou")).Click();
        cut.WaitForAssertion(() => cut.Find("#product-group"), TimeSpan.FromSeconds(10));
        cut.WaitForAssertion(() => { if (cut.Find("#product-group").GetAttribute("data-subcategory") is null or "") throw new Exception("pending"); }, TimeSpan.FromSeconds(10));
        cut.Find("form").Submit();
        cut.WaitForAssertion(() => { if (!cut.Markup.Contains("Produs nou pregătit")) throw new Exception("pending"); }, TimeSpan.FromSeconds(10));
        check(cut.Markup.Contains("Produs nou pregătit"), "Pickup wizard: a product can be prepared for a row of step 2");
        check(cut.FindAll("table.pickup-match .pickup-code-note:not(.neutral)").Count == missingNotes - 1, "Pickup wizard: the red note of a row goes away once a new product is prepared for it");
        var preparedName = cut.Find(".pickup-exact strong").TextContent;

        Click("Pasul precedent");
        cut.WaitForAssertion(() => cut.Find("#invoice-pickup-file"), TimeSpan.FromSeconds(10));
        Click("Pasul următor");
        WaitStep2();
        check(cut.Markup.Contains("Produs nou pregătit") && cut.Find(".pickup-exact strong").TextContent == preparedName && Cell(0, quantityTitle).GetAttribute("value") == "2" && Cell(1, priceTitle).GetAttribute("value") == "12,5",
            "Pickup wizard: going back to step 1 and forward again keeps the prepared product and the corrected cells");

        // Leaving with a prepared product: the question lists it and offers to create it in the catalog (no quantity); the creation itself is shown below on the guard.
        leaveGuard.Request(() => Task.CompletedTask);
        check(leaveGuard.Pending?.Notice?.Prepared is { Count: 1 } preparedNames && preparedNames[0] == preparedName, "Pickup wizard: leaving with a prepared product lists it in the question");
        leaveGuard.Cancel();
        {
            var guard = new UnsavedChanges();
            var active = false; var attempts = 0; var left = false;
            var tracker = guard.Track(() => active ? "started" : "idle", () => { active = false; return Task.CompletedTask; }, adding: true);
            active = true;   // the pickup started after the tracker opened, as on the page
            tracker.SaveBeforeLeave = () => Task.FromResult<string?>(++attempts == 1 ? "Produsul X: codul există deja." : null);
            guard.Request(() => { left = true; return Task.CompletedTask; });
            await guard.ConfirmAsync(saveFirst: true);
            check(!left && guard.Pending is not null && guard.LeaveError == "Produsul X: codul există deja.", "Leave question: when creating the prepared products fails, the question stays open and says why");
            await guard.ConfirmAsync(saveFirst: true);
            check(left && guard.Pending is null && guard.LeaveError is null && !active && attempts == 2, "Leave question: after the products were created the pickup is left");
        }

        // Step 3 needs the number, the CUI and the date confirmed in step 2; an edited description, then back to step 2 and forward again: nothing is lost.
        SupplierTestServices.ConfirmHeader(cut);
        Click("Pasul următor");
        // Step 3 (type of pickup): the next step is refused until the user says total or partial.
        cut.WaitForAssertion(() => cut.Find("#pickup-type-total"), TimeSpan.FromSeconds(10));
        Click("Pasul următor");
        check(cut.Find("#pickup-type-total") is not null && cut.FindAll(".validation-list li").Any(item => item.TextContent.Contains("total sau parțial")), "Pickup wizard: step 3 asks explicitly for total or partial and does not let the user pass without it");
        SupplierTestServices.PassPickupType(cut);
        cut.WaitForAssertion(() => cut.Find("textarea"), TimeSpan.FromSeconds(10));
        var proposedDescription = cut.Find("textarea").GetAttribute("value") ?? cut.Find("textarea").TextContent;
        check(proposedDescription.Trim().Length > 0 && proposedDescription.StartsWith("Factura ") && proposedDescription.Contains("(preluată din PDF)") || proposedDescription.Trim().Length > 0 && !proposedDescription.Contains("Descriere scrisa"),
            "Pickup wizard: step 3 proposes a description for the entry (the template's, or \"Factura <număr> · <furnizor> (preluată din PDF)\" when it has none), so the entry is not refused for an empty description (\"" + proposedDescription + "\")");
        cut.Find("textarea").Input("Descriere scrisa de utilizator");
        Click("Pasul precedent");
        Click("Pasul precedent");
        WaitStep2();
        check(cut.Markup.Contains("Produs nou pregătit") && Cell(0, quantityTitle).GetAttribute("value") == "2", "Pickup wizard: going from step 3 back to step 2 keeps the work");
        Click("Pasul următor");
        SupplierTestServices.PassPickupType(cut);
        cut.WaitForAssertion(() => cut.Find("textarea"), TimeSpan.FromSeconds(10));
        check(cut.FindAll("textarea").Any(area => area.GetAttribute("value") == "Descriere scrisa de utilizator") && cut.Markup.Contains(preparedName),
            "Pickup wizard: the edited description of step 3 survives going back to step 2 and forward again");

        check(!cut.FindAll("button").Any(button => button.TextContent.Contains("Pasul următor")) && cut.FindAll("button").Any(button => button.TextContent.Contains("Pasul precedent")),
            "Pickup wizard: the last step has no next-step button (only Pasul precedent and Finalizează preluarea)");

        // The window with the invoice: the pages of the file under pickup, for its owner only.
        var sessionId = Guid.Parse(viewerHref.Split('/').Last());
        var viewer = context.Render<InvoiceViewer>(parameters => parameters.Add(p => p.SessionId, sessionId));
        viewer.WaitForAssertion(() => { if (viewer.FindAll("img").Count == 0) throw new Exception("pending"); }, TimeSpan.FromSeconds(10));
        check(viewer.Markup.Contains("factura-test.pdf") && viewer.FindAll("img").All(image => (image.GetAttribute("src") ?? "").StartsWith($"/media/invoice-analysis/{sessionId}/")),
            "Invoice window shows the pages of the file under pickup");
        var gone = context.Render<InvoiceViewer>(parameters => parameters.Add(p => p.SessionId, Guid.NewGuid()));
        gone.WaitForAssertion(() => { if (!gone.Markup.Contains("nu mai este disponibilă")) throw new Exception("pending"); }, TimeSpan.FromSeconds(10));
        check(gone.FindAll("img").Count == 0, "Invoice window of an unknown or expired file shows no pages");
        check(cut.FindAll(".lab-panel").Count == 0, "OCR lab: the laboratory panel is not shown unless it is switched on");

        // The OCR laboratory (Invoices:Lab = true): the reading against the reference, the reference saved from the page.
        var referencesDirectory = Path.Combine(Path.GetTempPath(), "blazorstoc-references-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var labContext = new BunitContext();
            labContext.JSInterop.Mode = JSRuntimeMode.Loose;
            labContext.Services.AddLogging();
            labContext.Services.AddSingleton<IAccessControl>(access);
            labContext.Services.AddSingleton<IInvoiceAnalysisStore>(new InvoiceAnalysisStore(TimeProvider.System));
            labContext.Services.AddScoped<IInvoiceAnalysisService>(provider => new InvoiceAnalysisService(new InvoicePdfReader(new TestTessdata()), provider.GetRequiredService<IInvoiceAnalysisStore>(), access));
            labContext.Services.AddSingleton<IInvoiceTemplateService>(new NoTemplates());
            labContext.Services.AddSingleton<IProductRepository>(repository);
            labContext.Services.AddSingleton<IProductParameterRepository>(new DemoProductParameterRepository());
            labContext.Services.AddSingleton<IProductTagRepository>(new DemoProductTagRepository());
            labContext.Services.AddSingleton<ISubcategoryTree>(provider => new DemoSubcategoryTree(provider.GetRequiredService<IProductRepository>()));
            labContext.Services.AddSingleton<ICatalogSettings, DemoCatalogSettings>();
            labContext.Services.AddSingleton<IStockMovementRepository>(new FakeInventoryStockMovementRepository(new Dictionary<int, int>()));
            labContext.Services.AddSingleton<IProductImageStore>(new DemoProductImageStore());
            labContext.Services.AddSupplierFakes();
            labContext.Services.AddScoped<UnsavedChanges>();
            labContext.Services.AddSingleton(new InvoiceLabSettings(new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                { ["Invoices:Lab"] = "true", ["Invoices:LabReferencesDirectory"] = referencesDirectory }).Build()));

            var lab = labContext.Render<InvoicePickup>();
            lab.WaitForAssertion(() => lab.Find("input[type=file]"), TimeSpan.FromSeconds(10));
            lab.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary(invoice.Pdf, "factura-lab.pdf", null, "application/pdf"));
            lab.WaitForAssertion(() => { if (lab.FindAll(".lab-panel").Count == 0 || lab.FindAll("tbody tr").Count < 4) throw new Exception("pending"); }, TimeSpan.FromSeconds(60));
            var labRows = lab.FindAll(".lab-table tbody tr");
            check(labRows.Count == 1 && lab.Markup.Contains("fără referință pentru acest fișier") && lab.FindAll("input[type=radio]").Count == 0 && lab.FindAll(".lab-table tr.lab-current").Count == 1,
                "OCR lab: the panel shows the reading of the file (without a reference first), with no choice of engine");
            lab.FindAll("button").First(button => button.TextContent.Contains("Salvează ca referință")).Click();
            var referenceFile = Path.Combine(referencesDirectory, "factura-lab.reference.json");
            check(File.Exists(referenceFile) && InvoiceReference.FromJson(File.ReadAllText(referenceFile)) is { } saved && saved.File == "factura-lab.pdf" && saved.RowCount == invoice.Rows.Count && saved.Columns.Count >= 5,
                "OCR lab: \"Salvează ca referință\" writes the columns, the header and the lines of the page into <file>.reference.json");
            lab.WaitForAssertion(() => { if (lab.Markup.Contains("fără referință pentru acest fișier")) throw new Exception("pending"); }, TimeSpan.FromSeconds(10));
            var scored = lab.FindAll(".lab-table tbody tr").Select(row => row.QuerySelectorAll("td")[4].TextContent.Trim()).ToArray();
            check(scored.All(text => double.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out var value) && value > 0.9), "OCR lab: with the reference saved, the reading is measured against it");
        }
        finally { if (Directory.Exists(referencesDirectory)) Directory.Delete(referencesDirectory, recursive: true); }
    }

    private sealed class MemoryTemplates : IInvoiceTemplateService
    {
        private readonly List<InvoiceTemplateRecord> records = [];
        public Task<IReadOnlyList<InvoiceTemplateRecord>> GetAllAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<InvoiceTemplateRecord>>([.. records]);
        public Task<IReadOnlyList<InvoiceTemplateInfo>> ListAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<InvoiceTemplateInfo>>([.. records.Select(item => item.Info)]);
        public Task<InvoiceTemplateRecord?> GetAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult(records.FirstOrDefault(item => item.Info.Id == id));
        public Task<InvoiceTemplateModel?> GetModelAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult<InvoiceTemplateModel?>(null);
        public Task<InvoiceTemplateRecord> CreateAsync(InvoiceTemplateInput input, CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;
            var info = new InvoiceTemplateInfo(records.Count + 1, input.Name.Trim(), input.SupplierName, InvoiceValues.NormalizeCui(input.SupplierCui), input.Definition!.SourceKind, true, 0, "test", now, "test", now);
            var record = new InvoiceTemplateRecord(info, input.Definition);
            records.Add(record);
            return Task.FromResult(record);
        }
        public Task<InvoiceTemplateRecord> SaveAsync(InvoiceTemplateInfo original, InvoiceTemplateInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<InvoiceTemplateInfo> SetActiveAsync(InvoiceTemplateInfo original, bool active, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<InvoiceTemplateInfo> UpdateDetailsAsync(InvoiceTemplateInfo original, InvoiceTemplateInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteAsync(InvoiceTemplateInfo original, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<InvoiceTemplateInfo> LinkSupplierAsync(InvoiceTemplateInfo original, Supplier supplier, CancellationToken cancellationToken = default)
        {
            var index = records.FindIndex(item => item.Info.Id == original.Id);
            var linked = original with { SupplierId = supplier.Id, SupplierName = supplier.Name, SupplierCui = supplier.Cui };
            records[index] = records[index] with { Info = linked };
            return Task.FromResult(linked);
        }
    }


    // A template made before suppliers were tied by id shows "Leagă de furnizor"; the button links it to the supplier of the register with the same CUI.
    public static async Task LinkButtonAsync(Action<bool, string> check)
    {
        var rights = new TestAccessControl(false, "ion");
        var templates = new MemoryTemplates();
        await templates.CreateAsync(new InvoiceTemplateInput { Name = "Vechi", SupplierName = "Furnizor Test", SupplierCui = "12345678", Definition = new InvoiceTemplateDefinition(InvoiceTemplateDefinition.CurrentSchema, InvoiceSources.Text, 595, 842, [], [], null) });
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddLogging();
        context.Services.AddSingleton<IAccessControl>(rights);
        context.Services.AddSingleton<IInvoiceTemplateService>(templates);
        context.Services.AddSupplierFakes();
        var cut = context.Render<BlazorStoc.Components.Shared.InvoiceTemplatesList>();
        cut.WaitForAssertion(() => cut.Find("#invoice-template-1"), TimeSpan.FromSeconds(10));
        var before = cut.FindAll("#invoice-template-1 button").Any(button => (button.GetAttribute("title") ?? "").Contains("Leagă șablonul de un furnizor", StringComparison.Ordinal));
        cut.FindAll("#invoice-template-1 button").First(button => (button.GetAttribute("title") ?? "").Contains("Leagă șablonul de un furnizor", StringComparison.Ordinal)).Click();
        cut.WaitForAssertion(() => { if (!cut.Markup.Contains("a fost legat de furnizorul", StringComparison.Ordinal)) throw new Exception("pending"); }, TimeSpan.FromSeconds(10));
        check(before && !cut.FindAll("#invoice-template-1 button").Any(button => (button.GetAttribute("title") ?? "").Contains("Leagă șablonul de un furnizor", StringComparison.Ordinal)) && cut.Markup.Contains("Furnizor Test SRL", StringComparison.Ordinal),
            "Templates list: the \"Leagă de furnizor\" button links an unlinked template to the supplier of the register (the button then disappears, the supplier's own name is shown)");
    }
    // PROP-0072: an XML template (made from RO-eFactura) can be edited from the list; the editor opens on the template and its stock-entry text says "RO-eFactura".
    public static async Task XmlEditFromListAsync(Action<bool, string> check)
    {
        var rights = new TestAccessControl(false, "ion");
        var templates = new MemoryTemplates();
        await templates.CreateAsync(new InvoiceTemplateInput { Name = "Furnizor Test - xml", SupplierName = "Furnizor Test", SupplierCui = "12345678", Definition = new InvoiceTemplateDefinition(InvoiceTemplateDefinition.CurrentSchema, InvoiceTemplateDefinition.XmlSourceKind, 0, 0, [], [], null, "", InvoiceXmlMapping.Ubl) });
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddLogging();
        context.Services.AddSingleton<IAccessControl>(rights);
        context.Services.AddSingleton<IInvoiceTemplateService>(templates);
        context.Services.AddSupplierFakes();
        var cut = context.Render<BlazorStoc.Components.Shared.InvoiceTemplatesList>();
        cut.WaitForAssertion(() => cut.Find("#invoice-templates-tab-xml"), TimeSpan.FromSeconds(10));
        cut.Find("#invoice-templates-tab-xml").Click();
        cut.WaitForAssertion(() => cut.Find("#invoice-template-1"), TimeSpan.FromSeconds(10));
        var hasEdit = cut.FindAll("#invoice-template-1 button.row-icon.edit").Count == 1;
        cut.Find("#invoice-template-1 button.row-icon.edit").Click();
        cut.WaitForAssertion(() => cut.Find(".invoice-xml-editor"), TimeSpan.FromSeconds(10));
        check(hasEdit && cut.Markup.Contains("Editare șablon XML · Furnizor Test - xml", StringComparison.Ordinal) && cut.FindAll(".template-popup .invoice-xml-editor").Count == 1
            && cut.Find("#invoice-product-description").GetAttribute("value")?.Contains("preluată din RO-eFactura", StringComparison.Ordinal) != false,
            "Templates list: an XML template has the edit icon, which opens the XML editor in a window on that template (new templates are still made only from RO-eFactura)");
    }

    // The saved templates are split in two tabs (OCR - PDF, RO-eFactura - XML); the search by supplier above the tabs works in the open tab.
    public static async Task TemplateTabsAndSearchAsync(Action<bool, string> check)
    {
        var rights = new TestAccessControl(false, "ion");
        var templates = new MemoryTemplates();
        await templates.CreateAsync(new InvoiceTemplateInput { Name = "Alfa pdf", SupplierName = "Alfa Prod SRL", SupplierCui = "11111111", Definition = new InvoiceTemplateDefinition(InvoiceTemplateDefinition.CurrentSchema, InvoiceSources.Text, 595, 842, [], [], null) });
        await templates.CreateAsync(new InvoiceTemplateInput { Name = "Beta pdf", SupplierName = "Beta Ștefan SRL", SupplierCui = "22222222", Definition = new InvoiceTemplateDefinition(InvoiceTemplateDefinition.CurrentSchema, InvoiceSources.Text, 595, 842, [], [], null) });
        await templates.CreateAsync(new InvoiceTemplateInput { Name = "Alfa xml", SupplierName = "Alfa Prod SRL", SupplierCui = "11111111", Definition = new InvoiceTemplateDefinition(InvoiceTemplateDefinition.CurrentSchema, InvoiceTemplateDefinition.XmlSourceKind, 0, 0, [], [], null, "", InvoiceXmlMapping.Ubl) });
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddLogging();
        context.Services.AddSingleton<IAccessControl>(rights);
        context.Services.AddSingleton<IInvoiceTemplateService>(templates);
        context.Services.AddSupplierFakes();
        var cut = context.Render<BlazorStoc.Components.Shared.InvoiceTemplatesList>();
        cut.WaitForAssertion(() => cut.Find("#invoice-templates-tab-ocr"), TimeSpan.FromSeconds(10));
        string Names() => string.Join("|", cut.FindAll("tbody tr[id^=invoice-template-] td:nth-child(2)").Select(cell => cell.TextContent.Trim()));
        check(Names() == "Alfa pdf|Beta pdf" && cut.Find("#invoice-templates-tab-ocr").TextContent.Contains("OCR - PDF", StringComparison.Ordinal) && cut.Find("#invoice-templates-tab-xml").TextContent.Contains("RO-eFactura - XML", StringComparison.Ordinal),
            "Templates list: the saved templates open on the OCR - PDF tab, the XML ones are in the RO-eFactura - XML tab");
        cut.Find("#invoice-templates-tab-xml").Click();
        check(Names() == "Alfa xml", "Templates list: the RO-eFactura - XML tab lists only the XML templates");
        cut.Find("#invoice-templates-search").Input("stefan");
        check(cut.FindAll("#invoice-templates-empty").Count == 1 && cut.Find("#invoice-templates-tab-ocr").TextContent.Contains('1') && cut.Find("#invoice-templates-tab-xml").TextContent.Contains('0'),
            "Templates list: the search by supplier (without case or diacritics) acts on the open tab and the tabs count what matches");
        cut.Find("#invoice-templates-tab-ocr").Click();
        check(Names() == "Beta pdf", "Templates list: the search found the supplier in the other tab");
        cut.Find("#invoice-templates-search").Input("alfa");
        check(Names() == "Alfa pdf", "Templates list: the search narrows the open tab only");
    }

    // A file whose supplier has no template: the pickup warns, offers to create the template in a window over the page (on the file already read)
    // and, once it is saved, goes back to the pickup and reads the file with it.
    public static async Task TemplateFlowAsync(Action<bool, string> check)
    {
        var access = new TestAccessControl(false, "pickup.user");
        var store = new InvoiceAnalysisStore(TimeProvider.System);
        var templates = new MemoryTemplates();
        var invoice = InvoiceFixtures.Make(new InvoiceSpec("ro-lines", 4, SupplierName: "Furnizor Nou SRL", SupplierCui: "RO87654321", Number: "FN 7"), InvoiceFixtures.MakeRows(4, 5));

        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddLogging();
        context.Services.AddSingleton<IAccessControl>(access);
        context.Services.AddSingleton<IInvoiceAnalysisStore>(store);
        context.Services.AddScoped<IInvoiceAnalysisService>(_ => new InvoiceAnalysisService(new InvoicePdfReader(new TestTessdata()), store, access));
        context.Services.AddSingleton<IInvoiceTemplateService>(templates);
        context.Services.AddSingleton<IProductRepository>(new DemoProductRepository(access));
        context.Services.AddSingleton<IProductParameterRepository>(new DemoProductParameterRepository());
        context.Services.AddSingleton<IProductTagRepository>(new DemoProductTagRepository());
        context.Services.AddSingleton<ISubcategoryTree>(provider => new DemoSubcategoryTree(provider.GetRequiredService<IProductRepository>()));
        context.Services.AddSingleton<ICatalogSettings, DemoCatalogSettings>();
        context.Services.AddSingleton<IStockMovementRepository>(new FakeInventoryStockMovementRepository(new Dictionary<int, int>()));
        context.Services.AddSingleton<IProductImageStore>(new DemoProductImageStore());
        var registered = new MemorySupplierRepository();
        registered.Items.Add(new Supplier(1, "Furnizor Test SRL", "12345678"));
        registered.Items.Add(new Supplier(2, "FURNIZOR NOU S.R.L.", "87654321"));
        context.Services.AddSupplierFakes(registered);
        context.Services.AddScoped<UnsavedChanges>();
        context.Services.AddSingleton(new InvoiceLabSettings(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build()));

        var cut = context.Render<InvoicePickup>();
        cut.WaitForAssertion(() => cut.Find("input[type=file]"), TimeSpan.FromSeconds(10));
        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary(invoice.Pdf, "factura-noua.pdf", null, "application/pdf"));
        cut.WaitForAssertion(() => cut.Find(".no-template-warning"), TimeSpan.FromSeconds(60));
        check(cut.Find(".no-template-warning").TextContent.Contains("Furnizor Nou SRL", StringComparison.Ordinal) && cut.FindAll(".template-popup").Count == 0 &&
              cut.FindAll(".no-template-warning button").Any(button => button.TextContent.Contains("Creează șablon", StringComparison.Ordinal)),
            "Pickup template flow: a file whose supplier has no template shows a warning with the supplier and the option to create the template");

        cut.FindAll(".no-template-warning button").First(button => button.TextContent.Contains("Creează șablon", StringComparison.Ordinal)).Click();
        cut.WaitForAssertion(() => { if (cut.FindAll(".template-popup .invoice-head").Count == 0) throw new Exception("pending"); }, TimeSpan.FromSeconds(10));
        check(cut.Find(".template-popup").TextContent.Contains("factura-noua.pdf", StringComparison.Ordinal) && cut.FindAll(".template-popup input[type=file]").Count == 0,
            "Pickup template flow: the template is made in a window over the page, on the file already read (the file is not asked for again)");

        cut.FindAll(".template-popup button.primary").First(button => button.TextContent.Contains("Salvează șablonul", StringComparison.Ordinal)).Click();
        cut.WaitForAssertion(() => { if (cut.FindAll(".template-popup").Count != 0) throw new Exception("pending"); }, TimeSpan.FromSeconds(10));
        var saved = (await templates.GetAllAsync()).SingleOrDefault();
        cut.WaitForAssertion(() => { if (cut.FindAll(".no-template-warning").Count != 0 || !cut.Markup.Contains("Șablon detectat", StringComparison.Ordinal)) throw new Exception("pending"); }, TimeSpan.FromSeconds(10));
        check(saved is not null && saved.Info.SupplierCui == "87654321" && cut.Markup.Contains(saved.Info.Name, StringComparison.Ordinal) && cut.FindAll("tbody tr").Count == invoice.Rows.Count,
            "Pickup template flow: after the template is saved the window closes, the pickup reads the file with the new template and the rows are still there");

        // Rows are chosen with a click anywhere on them; the header has "Selectează tot" (partial while only some rows are chosen).
        cut.FindAll("tr.selectable-row")[0].Click();
        var oneOff = cut.FindAll("tr.selectable-row.row-off").Count == 1 && cut.Find(".row-select-all .row-select").ClassList.Contains("mixed") && cut.Find(".row-select-all").TextContent.Contains("Selectează tot", StringComparison.Ordinal);
        cut.Find(".row-select-all .row-select").Click();
        check(oneOff && cut.FindAll("tr.selectable-row.row-off").Count == 0 && cut.FindAll("tr.selectable-row.selected").Count == invoice.Rows.Count && cut.FindAll("th input[type=checkbox]").Count == 0,
            "Pickup rows: a click on a row takes it out of the import or back in, the header shows a partial mark and \"Selectează tot\" takes every row back");

        // Closing the window without saving leaves the automatic reading and the warning.
        using var second = new BunitContext();
        second.JSInterop.Mode = JSRuntimeMode.Loose;
        second.Services.AddLogging();
        second.Services.AddSingleton<IAccessControl>(access);
        second.Services.AddSingleton<IInvoiceAnalysisStore>(store);
        second.Services.AddScoped<IInvoiceAnalysisService>(_ => new InvoiceAnalysisService(new InvoicePdfReader(new TestTessdata()), store, access));
        second.Services.AddSingleton<IInvoiceTemplateService>(new MemoryTemplates());
        second.Services.AddSingleton<IProductRepository>(new DemoProductRepository(access));
        second.Services.AddSingleton<IProductParameterRepository>(new DemoProductParameterRepository());
        second.Services.AddSingleton<IProductTagRepository>(new DemoProductTagRepository());
        second.Services.AddSingleton<ISubcategoryTree>(provider => new DemoSubcategoryTree(provider.GetRequiredService<IProductRepository>()));
        second.Services.AddSingleton<ICatalogSettings, DemoCatalogSettings>();
        second.Services.AddSingleton<IStockMovementRepository>(new FakeInventoryStockMovementRepository(new Dictionary<int, int>()));
        second.Services.AddSingleton<IProductImageStore>(new DemoProductImageStore());
        second.Services.AddSupplierFakes();
        second.Services.AddScoped<UnsavedChanges>();
        second.Services.AddSingleton(new InvoiceLabSettings(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build()));
        var again = second.Render<InvoicePickup>();
        again.WaitForAssertion(() => again.Find("input[type=file]"), TimeSpan.FromSeconds(10));
        again.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary(invoice.Pdf, "factura-noua.pdf", null, "application/pdf"));
        again.WaitForAssertion(() => again.Find(".no-template-warning"), TimeSpan.FromSeconds(60));
        again.FindAll(".no-template-warning button").First(button => button.TextContent.Contains("Creează șablon", StringComparison.Ordinal)).Click();
        again.WaitForAssertion(() => again.Find(".template-popup .invoice-head"), TimeSpan.FromSeconds(10));
        check(again.FindAll("#template-supplier-missing").Count == 1 && again.Find("#template-supplier-missing").TextContent.Contains("Adaugă furnizorul", StringComparison.Ordinal),
            "Pickup template flow: a supplier missing from the database is flagged in the Save section, with the option to add it");
        again.Find("#template-supplier-missing button").Click();
        check(again.FindAll(".template-popup .invoice-modal #supplier-name, .template-popup .invoice-modal input").Count > 3 && again.Markup.Contains("Adaugă furnizor", StringComparison.Ordinal),
            "Pickup template flow: the add-supplier window opened from the template is filled in (the supplier form with the name and CUI of the invoice)");
        again.Find(".template-popup .invoice-modal .catalog-heading button.danger").Click();
        // The tax id corrected by hand (the invoice was misread) must survive the saving: it is not written back over by the value read from the invoice.
        again.FindAll(".template-popup label").First(label => label.TextContent.Contains("CUI/CIF furnizor", StringComparison.Ordinal)).QuerySelector("input")!.Input("999888777");
        again.FindAll(".template-popup button.primary").First(button => button.TextContent.Contains("Salvează șablonul", StringComparison.Ordinal)).Click();
        check(again.Markup.Contains("Furnizorul nu este în baza de date", StringComparison.Ordinal),
            "Pickup template flow: a template cannot be saved for a supplier that is not in the database");
        check(again.Markup.Contains("CUI reținut: 999888777", StringComparison.Ordinal), "Pickup template flow: a tax id corrected by hand stays after pressing Save (the value read from the invoice does not replace it)");
        again.FindAll(".template-popup button").First(button => button.TextContent.Contains("Închide fără să creezi", StringComparison.Ordinal)).Click();
        again.WaitForAssertion(() => { if (again.FindAll(".template-popup").Count != 0) throw new Exception("pending"); }, TimeSpan.FromSeconds(10));
        check(again.FindAll(".no-template-warning").Count == 1 && again.FindAll("tbody tr").Count == invoice.Rows.Count && store.Count > 0,
            "Pickup template flow: closing the window without saving keeps the file and the automatic reading (the file stays in memory for the page)");

        // Settings: a user without the administrator role reaches only the invoice templates (create and edit), with deleting left out.
        foreach (var administrator in new[] { false })
        {
            var rights = new TestAccessControl(administrator, administrator ? "ana" : "ion");
            using var settingsContext = new BunitContext();
            settingsContext.JSInterop.Mode = JSRuntimeMode.Loose;
            settingsContext.Services.AddLogging();
            settingsContext.Services.AddSingleton<IAccessControl>(rights);
            settingsContext.Services.AddSingleton<IDatabaseAccountService>(new DatabaseSettingsChecks.FakeAccounts(false));
            // The invoice tab sits inside the gate of the invoice module, which works.
            var settingsModules = new BlazorStoc.Modules.ModuleRegistry();
            settingsModules.Add(new BlazorStoc.Modules.Invoices.InvoicesModule(), new ServiceCollection(), new ConfigurationBuilder().Build());
            settingsContext.Services.AddSingleton(settingsModules);
            settingsContext.Services.AddSingleton<IInvoiceAnalysisStore>(new InvoiceAnalysisStore(TimeProvider.System));
            settingsContext.Services.AddScoped<IInvoiceAnalysisService>(provider => new InvoiceAnalysisService(new InvoicePdfReader(new TestTessdata()), provider.GetRequiredService<IInvoiceAnalysisStore>(), rights));
            var withTemplate = new MemoryTemplates();
            await withTemplate.CreateAsync(new InvoiceTemplateInput { Name = "Existent", SupplierName = "Furnizor SRL", SupplierCui = "123456", Definition = new InvoiceTemplateDefinition(InvoiceTemplateDefinition.CurrentSchema, InvoiceSources.Text, 595, 842, [], [], null) });
            settingsContext.Services.AddSingleton<IInvoiceTemplateService>(withTemplate);
            settingsContext.Services.AddSupplierFakes();
            settingsContext.Services.AddScoped<UnsavedChanges>();
            var settings = settingsContext.Render<Settings>();
            settings.WaitForAssertion(() => settings.Find("[role=tablist]"), TimeSpan.FromSeconds(10));
            var tabs = settings.FindAll(".settings-tab").Select(tab => tab.TextContent.Trim()).ToArray();
            settings.FindAll(".settings-subtab").First(tab => tab.TextContent.Contains("Șabloane salvate", StringComparison.Ordinal)).Click();
            settings.WaitForAssertion(() => settings.Find("#subpanel-" + SettingsNavigation.InvoiceTemplatesSubtab + " table"), TimeSpan.FromSeconds(10));
            var deleteButtons = settings.FindAll("button[aria-label='Șterge șablonul']").Count;
            var editButtons = settings.FindAll("button[aria-label='Editează șablonul']").Count;
            check(administrator
                    ? tabs.Length == 4 && deleteButtons == 1 && editButtons == 1
                    : tabs is ["Șabloane facturi"] && deleteButtons == 0 && editButtons == 1 && !settings.Markup.Contains("Preluare date ANAF", StringComparison.Ordinal),
                administrator ? "Settings: the administrator has every tab and can delete a template" : "Settings: a user without the administrator role reaches only the invoice templates (create and edit, no delete)");
        }

    }
}
