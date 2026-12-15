using BlazorStoc.Services;
using BlazorStoc.Startup;

namespace BlazorStoc.Modules.Invoices;

// 0.6.55: the XML invoice templates are made only from the invoice taken through RO-eFactura (the manual XML editor of Setari -> Facturi is gone). The XML templates made before that, by hand,
// are removed once per installation (with their versions and sample files: the foreign keys cascade), each with an entry in the journal; the ones made afterwards from RO-eFactura stay.
// The marker file in the data folder keeps it from running again at the next start.
public static class LegacyXmlTemplateCleanup
{
    private const string MarkerName = "xml-templates-removed.txt";
    private const string Reason = "Eliminare la actualizarea 0.6.55: șabloanele XML se fac doar din Preluare RO-eFactura";

    public static async Task<int> RunOnceAsync(IServiceProvider services, IConfiguration configuration, CancellationToken cancellationToken = default)
    {
        var marker = AppDataRoot.DataFile(configuration, MarkerName);
        if (File.Exists(marker)) return 0;
        int removed;
        await using (var scope = services.CreateAsyncScope())
        {
            var store = scope.ServiceProvider.GetService<IInvoiceTemplateStore>();
            if (store is null) return 0;
            removed = await RemoveAsync(store, scope.ServiceProvider.GetService<IAuditTrail>(), cancellationToken).ConfigureAwait(false);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
        await File.WriteAllTextAsync(marker, $"{DateTime.Now:yyyy-MM-dd HH:mm} {removed} sabloane XML eliminate{Environment.NewLine}", cancellationToken).ConfigureAwait(false);
        return removed;
    }

    /// <summary>Deletes every XML template (the versions and sample files go with it) and records each deletion in the journal; the others (PDF, OCR) are not touched.</summary>
    public static async Task<int> RemoveAsync(IInvoiceTemplateStore store, IAuditTrail? audit, CancellationToken cancellationToken = default)
    {
        var access = new PickupSystemAccess("Actualizare 0.6.55", "Sistem");
        var removed = 0;
        foreach (var template in await store.GetAllAsync(cancellationToken).ConfigureAwait(false))
        {
            if (!template.Definition.IsXml) continue;
            var info = template.Info;
            await store.DeleteAsync(info, cancellationToken).ConfigureAwait(false);
            var supplier = info.SupplierName.Length == 0 && info.SupplierCui.Length == 0 ? "—" : $"{info.SupplierName} (CUI {(info.SupplierCui.Length == 0 ? "necunoscut" : info.SupplierCui)})".Trim();
            await AuditRecorder.RecordActionAsync(audit, access, AuditEntities.InvoiceTemplate, AuditActions.DeleteInvoiceTemplate, info.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), info.Name,
                AuditDetails.Identification(("Furnizor", supplier)), Reason, cancellationToken).ConfigureAwait(false);
            removed++;
        }
        return removed;
    }
}
