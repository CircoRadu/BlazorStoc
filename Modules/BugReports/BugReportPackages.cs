using System.IO.Compression;
using System.Text;
using System.Text.Json;
using BlazorStoc.Services;

namespace BlazorStoc.Modules.BugReports;

// The bug reports side of the package server (the contracts are in Services/PackageServerContracts.cs): the package of a report is the ZIP of its export (json, text, pictures), and a package of
// another installation is taken in as a new report whose description starts with the line that names the package.
public sealed class BugPackageSource(IBugReportService service, IConfiguration configuration) : IReportPackageSource
{
    public string Kind => "bug";
    public string Folder => "bugs";
    public string Label => "Raportul de eroare";
    public bool RemoveFromServer(string state) => state == BugReportRules.StateResolved;

    public async Task<ReportPackage?> BuildAsync(int id, CancellationToken cancellationToken = default)
    {
        var report = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (report is null) return null;
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var folder = report.Number + "/";
            MariaBugReportService.Add(zip, folder + "raport.json", Encoding.UTF8.GetBytes(MariaBugReportService.Json(report)));
            MariaBugReportService.Add(zip, folder + "raport.txt", Encoding.UTF8.GetBytes(MariaBugReportService.Text(report)));
            foreach (var file in await service.GetFilesAsync(id, cancellationToken).ConfigureAwait(false))
                if (await service.GetFileContentAsync(file.Id, cancellationToken).ConfigureAwait(false) is { } content)
                    MariaBugReportService.Add(zip, folder + $"{file.Id:000}-{BugReportRules.SafeName(file.FileName, "imagine" + BugReportRules.Extension(file.ContentType))}", content.Content);
        }
        return new ReportPackage(report.Id, report.Number, report.State, report.Title, buffer.ToArray());
    }

    // The service has no read by id: the reports of the user (an author) and, for a developer, the pages of all of them are searched.
    private async Task<BugReport?> FindAsync(int id, CancellationToken cancellationToken)
    {
        var mine = await service.GetMineAsync(cancellationToken).ConfigureAwait(false);
        if (mine.FirstOrDefault(item => item.Id == id) is { } own) return own;
        try
        {
            for (var page = 1; page <= 200; page++)
            {
                var result = await service.QueryAsync(new BugReportQuery(), page, 100, cancellationToken).ConfigureAwait(false);
                if (result.Items.FirstOrDefault(item => item.Id == id) is { } found) return found;
                if (result.Items.Count < 100) break;
            }
        }
        catch (AccessDeniedException) { }
        return null;
    }

    public Task<IReadOnlyList<ReportRef>> ListAsync(CancellationToken cancellationToken = default) => PackageRefs.ReadAsync(configuration, "SELECT id, number, state FROM bug_reports ORDER BY id", cancellationToken);
}

public sealed class BugPackageImporter(IBugReportService service) : IReportPackageImporter
{
    private const int MaxMarkerScan = 400;
    public string Folder => "bugs";

    public async Task<string> ImportAsync(byte[] zip, string packageName, CancellationToken cancellationToken = default)
    {
        ZipArchive archive;
        try { archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read); }
        catch (InvalidDataException) { throw new PackageServerOperationException("Pachetul nu este un fișier ZIP valid."); }
        using (archive)
        {
            var json = archive.Entries.FirstOrDefault(entry => entry.Name == "raport.json") ?? throw new PackageServerOperationException("Pachetul nu conține un raport valid.");
            string text;
            using (var reader = new StreamReader(json.Open(), Encoding.UTF8)) text = reader.ReadToEnd();
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            string Text(string name) => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
            var marker = PackageRefs.Marker(packageName);
            for (var page = 1; page <= MaxMarkerScan / 100; page++)
            {
                var result = await service.QueryAsync(new BugReportQuery(), page, 100, cancellationToken).ConfigureAwait(false);
                if (result.Items.Any(item => item.Description.Contains(marker, StringComparison.Ordinal))) throw new PackageServerOperationException("Acest pachet a fost deja preluat.");
                if (result.Items.Count < 100) break;
            }
            var images = new List<BugReportImage>();
            foreach (var entry in archive.Entries.Where(entry => entry.Length > 0 && IsPicture(entry.Name)).Take(ReportImageRules.MaxImages))
            {
                using var stream = entry.Open();
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                var bytes = buffer.ToArray();
                if (bytes.Length <= ReportImageRules.MaxImageBytes && ReportImageRules.DetectImageType(bytes) is not null) images.Add(new BugReportImage(ReportImageRules.KindFile, entry.Name, bytes));
            }
            var severity = BugReportRules.Severities.Contains(Text("Severity")) ? Text("Severity") : BugReportRules.SeverityImportant;
            var tech = root.TryGetProperty("Technical", out var technical) && technical.ValueKind != JsonValueKind.Null ? technical.GetRawText() : "";
            var created = await service.CreateAsync(new BugReportInput(Text("Title"), PackageRefs.Header(marker, Text("User"), Text("Created"), Text("State")) + Text("Description"), severity, Text("Route"), Text("PageTitle"), tech, images),
                cancellationToken).ConfigureAwait(false);
            return created.Number;
        }
    }

    private static bool IsPicture(string name) => name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".gif", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".webp", StringComparison.OrdinalIgnoreCase);
}
