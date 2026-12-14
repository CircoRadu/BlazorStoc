using BlazorStoc.Services;
using Microsoft.Extensions.Configuration;

namespace BlazorStoc.Checks;

// Retention of the downloaded RO-eFactura invoices: the 90-365 days range, nothing removed until a period is saved, only ZIPs older than the period go, the journal and the daily clean-up are wired,
// and the settings panel keeps its sections collapsed and asks before an irreversible removal.
public static class EFacturaRetentionChecks
{
    public static void Run(Action<bool, string> check)
    {
        check(EFacturaRetention.Validate(89) is not null && EFacturaRetention.Validate(90) is null && EFacturaRetention.Validate(365) is null && EFacturaRetention.Validate(366) is not null, "RO-eFactura retention: the period is between 90 and 365 days");
        var root = Path.Combine(Path.GetTempPath(), "efretention-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "efactura-zips"));
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Anaf:LastListPath"] = Path.Combine(root, "efactura-last.json") }).Build();
            var zips = Path.Combine(root, "efactura-zips");
            File.WriteAllBytes(Path.Combine(zips, "1.zip"), new byte[10]);
            File.WriteAllBytes(Path.Combine(zips, "2.zip"), new byte[20]);
            File.WriteAllBytes(Path.Combine(zips, "3.zip"), new byte[30]);
            File.SetLastWriteTimeUtc(Path.Combine(zips, "1.zip"), DateTime.UtcNow.AddDays(-200));
            File.SetLastWriteTimeUtc(Path.Combine(zips, "2.zip"), DateTime.UtcNow.AddDays(-100));
            check(EFacturaRetention.ReadDays(configuration) == 0, "RO-eFactura retention: until a period is saved the value is 0 (nothing is removed)");
            check(EFacturaRetention.RunDailyAsync(configuration, null, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance, default).GetAwaiter().GetResult() == 0 && Directory.GetFiles(zips).Length == 3, "RO-eFactura retention: the daily clean-up removes nothing while no period was saved");
            var preview = EFacturaRetention.Preview(configuration, 90, DateTime.UtcNow);
            check(preview is { Count: 2, Bytes: 30 }, "RO-eFactura retention: 90 days would remove the two invoices downloaded earlier (count and size)");
            check(EFacturaRetention.Preview(configuration, 150, DateTime.UtcNow) is { Count: 1 }, "RO-eFactura retention: a longer period leaves the younger invoice");
            EFacturaRetention.WriteDays(configuration, 150);
            check(EFacturaRetention.ReadDays(configuration) == 150, "RO-eFactura retention: the saved period is read back");
            var removed = EFacturaRetention.RunDailyAsync(configuration, null, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance, default).GetAwaiter().GetResult();
            check(removed == 1 && !File.Exists(Path.Combine(zips, "1.zip")) && File.Exists(Path.Combine(zips, "2.zip")) && File.Exists(Path.Combine(zips, "3.zip")), "RO-eFactura retention: the daily clean-up removes only the invoices older than the saved period");
        }
        finally { try { Directory.Delete(root, recursive: true); } catch (IOException) { } }

        var panel = File.ReadAllText(Path.Combine(Root(), "Modules", "Anaf", "AnafAuthPanel.razor"));
        check(!panel.Contains("anaf-collapse\" open") && panel.Split("<details class=\"anaf-section anaf-collapse\"").Length == 5, "RO-eFactura settings: the four sections are all collapsed when the page opens");
        check(panel.Contains("anaf-retention-warning") && panel.Contains("ireversibilă") && panel.Contains("nu mai pot fi redescărcate") && panel.Contains("Modifică limita de retenție") && panel.Contains("anaf-retention-cancel"), "RO-eFactura retention: a change that removes invoices asks first (irreversible, no new download) with Modifica limita de retentie / Anuleaza");
        var scheduler = File.ReadAllText(Path.Combine(Root(), "Services", "NasBackup.cs"));
        check(scheduler.Contains("EFacturaRetention.RunDailyAsync"), "RO-eFactura retention: the clean-up runs once a day with the clean-up of the old backup packages");
        var audit = File.ReadAllText(Path.Combine(Root(), "Modules", "Journal", "AuditFilters.cs"));
        check(audit.Contains("AuditActions.EFacturaRetentionSet") && audit.Contains("AuditActions.EFacturaRetentionDelete"), "RO-eFactura retention: both journal actions are in the Audit filter");
        var efPage = File.ReadAllText(Path.Combine(Root(), "Modules", "EFactura", "EFacturaPickup.razor"));
        check(efPage.Contains("<SortTh Key=\"number\">NR. FACTURĂ</SortTh>") && !efPage.Contains("CUI EMITENT") && efPage.Contains("NumberCell(message)") && efPage.Contains("<TakenInvoiceDialog"), "RO-eFactura list: the invoice number replaces the issuer CUI column and, for a taken invoice, is a link that shows what was taken");
        var efService = File.ReadAllText(Path.Combine(Root(), "Modules", "EFactura", "AnafEFactura.cs"));
        check(efService.Contains("File.Exists(ZipPath(item.Id)))).ToList();") && efPage.Contains("Facturi descărcate pe server") && !efPage.Contains("Facturi primite ·"), "RO-eFactura list: every invoice downloaded to the server is shown, not only the chosen interval");
        check(efService.Contains("public async Task<EFacturaSavedList?> GetLastListAsync") && efService.Contains("archive.Cif == saved.List.Cif"), "RO-eFactura list: the list kept for the next visit also carries every invoice already downloaded to the server");

        // The same model for the Elcomtur backup files kept on the server.
        check(BlazorStoc.Modules.Elcomtur.ElcomturRetention.Validate(89) is not null && BlazorStoc.Modules.Elcomtur.ElcomturRetention.Validate(90) is null && BlazorStoc.Modules.Elcomtur.ElcomturRetention.Validate(365) is null && BlazorStoc.Modules.Elcomtur.ElcomturRetention.Validate(366) is not null, "Elcomtur retention: the period is between 90 and 365 days");
        var elcRoot = Path.Combine(Path.GetTempPath(), "elcretention-" + Guid.NewGuid().ToString("N"));
        try
        {
            var backups = Path.Combine(elcRoot, "elcomtur-backups");
            Directory.CreateDirectory(backups);
            var elc = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["App:DataRoot"] = elcRoot, ["Database:MariaElcomturBackupsPath"] = backups }).Build();
            File.WriteAllBytes(Path.Combine(backups, "old.elc"), new byte[10]);
            File.WriteAllBytes(Path.Combine(backups, "new.elc"), new byte[20]);
            File.WriteAllBytes(Path.Combine(backups, ".tmp-partial.elc"), new byte[5]);
            File.SetCreationTimeUtc(Path.Combine(backups, "old.elc"), DateTime.UtcNow.AddDays(-120));
            File.SetCreationTimeUtc(Path.Combine(backups, ".tmp-partial.elc"), DateTime.UtcNow.AddDays(-400));
            var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
            check(BlazorStoc.Modules.Elcomtur.ElcomturRetention.ReadDays(elc) == 0 && BlazorStoc.Modules.Elcomtur.ElcomturRetention.RunDailyAsync(elc, null, logger, default).GetAwaiter().GetResult() == 0 && Directory.GetFiles(backups).Length == 3, "Elcomtur retention: nothing is removed until a period was saved");
            check(BlazorStoc.Modules.Elcomtur.ElcomturRetention.Preview(elc, 90, DateTime.UtcNow) is { Count: 1, Bytes: 10 } && BlazorStoc.Modules.Elcomtur.ElcomturRetention.Preview(elc, 150, DateTime.UtcNow).Count == 0, "Elcomtur retention: only the file taken over earlier than the period counts (the partial copy never)");
            BlazorStoc.Modules.Elcomtur.ElcomturRetention.WriteDays(elc, 90);
            check(BlazorStoc.Modules.Elcomtur.ElcomturRetention.ReadDays(elc) == 90 && BlazorStoc.Modules.Elcomtur.ElcomturRetention.RunDailyAsync(elc, null, logger, default).GetAwaiter().GetResult() == 1
                && !File.Exists(Path.Combine(backups, "old.elc")) && File.Exists(Path.Combine(backups, "new.elc")) && File.Exists(Path.Combine(backups, ".tmp-partial.elc")), "Elcomtur retention: the daily clean-up removes only the old backup file");
        }
        finally { try { Directory.Delete(elcRoot, recursive: true); } catch (IOException) { } }
        var elcPanel = File.ReadAllText(Path.Combine(Root(), "Modules", "Elcomtur", "ElcomturAutoPanel.razor"));
        check(elcPanel.Contains("elcomtur-retention-warning") && elcPanel.Contains("ireversibilă") && elcPanel.Contains("Modifică limita de retenție") && elcPanel.Contains("elcomtur-retention-cancel"), "Elcomtur retention: a change that removes files asks first (irreversible) with Modifica limita de retentie / Anuleaza");
        check(File.ReadAllText(Path.Combine(Root(), "Services", "NasBackup.cs")).Contains("ElcomturRetention.RunDailyAsync"), "Elcomtur retention: the clean-up runs once a day with the one of the old backup packages");
    }

    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "BlazorStoc.csproj"))) directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("BlazorStoc.csproj");
    }
}
