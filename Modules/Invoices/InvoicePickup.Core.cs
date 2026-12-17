using System.Globalization;
using BlazorStoc.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using Microsoft.Extensions.Logging;

namespace BlazorStoc.Components.Pages;

public partial class InvoicePickup
{
    private async Task NextStep()
    {
        if (step >= StepTitles.Length) return;
        // A step that cannot be left says why only now, when the user tries to leave it.
        if (NextBlocked) { validation = [.. NextBlockedReasons().Select(reason => new ValidationItem($"Pasul {step}: {StepTitles[step - 1]}", reason))]; return; }
        validation = null;
        step++;
        if (step == 2) { await BuildPickAsync(); await LoadSuppliersAsync(); }
        else if (step == 4) PrepareSummary();
    }

    private void PreviousStep() { if (step > 1) { step--; validation = null; } }
    protected override void OnInitialized()
    {
        reference = DotNetObjectReference.Create(this);
        // Once the pickup has started (an invoice is open in step 1) and until it is finished, ANY way out of the flow asks first, naming the step; nothing is saved by leaving.
        leaveTracker = LeaveGuard.Track(() => FlowStarted ? "pickup-started" : "pickup-idle", DiscardFlowAsync, adding: true);
        leaveTracker.Notice = BuildLeaveNotice;
        leaveTracker.SaveBeforeLeave = CreatePreparedProductsAsync;
    }

    private EditTracker? leaveTracker;
    private bool FlowStarted => !finished && (session is not null || pick.Count > 0);

    // "Părăsesc preluarea fără salvare": the invoice read is dropped from memory and the pickup returns to its start; the answer then goes on to where the user was heading.
    private Task DiscardFlowAsync()
    {
        DiscardSession();
        ClearReading();
        step = 1;
        return Task.CompletedTask;
    }

    private static readonly string[] StepDescriptions =
    [
        "Factura a fost deschisă și rândurile citite sunt în lucru.",
        "Rândurile citite au fost verificate și li se potrivesc produsele din catalog.",
        "Ai ales cum se preia factura (tip preluare).",
        "Rezumatul preluării este pregătit; mai lipsește confirmarea."
    ];

    private LeaveNotice? BuildLeaveNotice()
    {
        if (!FlowStarted) return null;
        var subject = string.Join(" · ", new[] { invoiceNumber.Trim() is { Length: > 0 } number ? "Factura " + number : null, invoiceSupplierName.Trim() is { Length: > 0 } supplier ? supplier : null,
            session?.IsXml == true ? "sursă RO-eFactura (XML)" : "sursă PDF (OCR)" }.Where(text => text is not null));
        var lost = new List<string>();
        lost.Add(step == 1 ? "rândurile citite din factură și corecțiile făcute pe ele" : "corecțiile făcute pe rândurile citite din factură");
        if (excluded.Count > 0) lost.Add("rândurile debifate (excluse din preluare)");
        if (step >= 2) lost.Add("produsele alese pentru fiecare rând din catalog");
        if (step >= 3) lost.Add("tipul de preluare ales");
        if (step >= 4) lost.Add("intrările în stoc pregătite pentru confirmare");
        return new LeaveNotice("Părăsești preluarea facturii?", subject, step, StepTitles.Length, StepTitles[step - 1], StepDescriptions[step - 1], lost,
            [.. PreparedLines.Select(line => line.Staged!.Input.Name)]);
    }

    // The new products prepared for the rows that are taken and not created yet.
    private IEnumerable<PickRow> PreparedLines => pick.Where(line => !IsOff(line) && line.Staged is not null && line.CreatedProductId is null);

    // "Creez produsele în catalog și părăsesc": the prepared products are added to the catalog with no quantity (no stock entry); returns null when all were created, else what failed.
    private async Task<string?> CreatePreparedProductsAsync()
    {
        var failures = new List<string>();
        foreach (var line in PreparedLines.ToList())
        {
            var staged = line.Staged!;
            try
            {
                var created = await ProductsRepository.CreateAsync(staged.Input, CancellationToken.None);
                line.CreatedProductId = created.Id;
                if (staged.Image is { } image) await ImageStore.SaveAsync(created.Id, image, CancellationToken.None);
                if (staged.TagIds is { Count: > 0 } tagIds) await TagRepository.SetProductTagsAsync(created.Id, tagIds, CancellationToken.None);
            }
            catch (Exception exception) when (exception is ProductOperationException or AccessDeniedException) { failures.Add($"{staged.Input.Name}: {exception.Message}"); }
            catch (Exception exception)
            {
                Logger.LogError("Creating the prepared product on leaving the pickup failed ({ErrorType}).", exception.GetType().Name);
                failures.Add($"{staged.Input.Name}: produsul nu a putut fi salvat; verifică în catalog înainte să reîncerci.");
            }
        }
        return failures.Count == 0 ? null : "Nu s-au creat toate produsele. " + string.Join(" ", failures) + " Cele create rămân în catalog.";
    }

    protected override async Task OnInitializedAsync()
    {
        if (!await Access.HasModuleWriteAsync("preluare-factura", lifetime.Token)) loadError = "Nu ai dreptul să preiei facturi.";
        else if (!await Access.HasAsync("facturi.add")) loadError = "Nu ai dreptul să adaugi facturi, deci nu poți prelua facturi.";
        else canAddSupplier = await Access.HasAsync("furnizori.add");
        loading = false;
        // A running RO-eFactura pickup forbids taking invoices by hand: told at once, with a window, not after the file was chosen.
        if (loadError is null && Services.PickupBlocks("Preluare factură")) return;
        if (loadError is null && Handoff.Take() is { } handedOver) await OpenHandedOverAsync(handedOver);
    }

    private bool canAddSupplier;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        leaveTracker?.NotifyRendered();
        if (!firstRender) return;
        try { await JS.InvokeVoidAsync("blazorStocInvoiceSeparators.register", reference); }
        catch (Exception exception) when (exception is JSException or InvalidOperationException or TaskCanceledException or JSDisconnectedException) { }
    }

    private void DiscardSession()
    {
        if (session is not null) Analysis.Discard(session.Id);
    }

    private Task DiscardAsync()
    {
        DiscardSession();
        ClearReading();
        notice = "Fișierul a fost eliminat din memorie.";
        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        lifetime.Cancel();
        DiscardSession();
        try { await JS.InvokeVoidAsync("blazorStocInvoiceSeparators.unregister"); }
        catch (Exception exception) when (exception is JSException or InvalidOperationException or TaskCanceledException or JSDisconnectedException) { }
        leaveTracker?.Dispose();
        reference?.Dispose();
        lifetime.Dispose();
    }
}
