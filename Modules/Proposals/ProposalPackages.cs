using System.IO.Compression;
using System.Text;
using System.Text.Json;
using BlazorStoc.Services;

namespace BlazorStoc.Modules.Proposals;

// The proposals side of the package server (the contracts are in Services/PackageServerContracts.cs): the package of a proposal is the ZIP of its export (json, text, pictures), and a package of
// another installation is taken in as a new proposal whose description starts with the line that names the package.
public sealed class ProposalPackageSource(IProposalService service, IConfiguration configuration) : IReportPackageSource
{
    public string Kind => "propunere";
    public string Folder => "proposals";
    public string Label => "Propunerea";
    public bool RemoveFromServer(string state) => state == ProposalRules.StateImplemented;

    public async Task<ReportPackage?> BuildAsync(int id, CancellationToken cancellationToken = default)
    {
        if (await service.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } proposal) return null;
        var notes = await service.GetNotesAsync(id, cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var folder = proposal.Number + "/";
            MariaProposalService.Add(zip, folder + "propunere.json", Encoding.UTF8.GetBytes(MariaProposalService.Json(proposal, notes)));
            MariaProposalService.Add(zip, folder + "propunere.txt", Encoding.UTF8.GetBytes(MariaProposalService.Text(proposal, notes)));
            foreach (var file in await service.GetFilesAsync(id, cancellationToken).ConfigureAwait(false))
                if (await service.GetFileContentAsync(file.Id, cancellationToken).ConfigureAwait(false) is { } content)
                    MariaProposalService.Add(zip, folder + $"{file.Id:000}-{ReportImageRules.SafeName(file.FileName, "imagine" + ReportImageRules.Extension(file.ContentType))}", content.Content);
        }
        return new ReportPackage(proposal.Id, proposal.Number, proposal.State, proposal.Title, buffer.ToArray());
    }

    public Task<IReadOnlyList<ReportRef>> ListAsync(CancellationToken cancellationToken = default) => PackageRefs.ReadAsync(configuration, "SELECT id, number, state FROM proposals ORDER BY id", cancellationToken);
}

public sealed class ProposalPackageImporter(IProposalService service) : IReportPackageImporter
{
    public string Folder => "proposals";

    public async Task<string> ImportAsync(byte[] zip, string packageName, CancellationToken cancellationToken = default)
    {
        ZipArchive archive;
        try { archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read); }
        catch (InvalidDataException) { throw new PackageServerOperationException("Pachetul nu este un fișier ZIP valid."); }
        using (archive)
        {
            var json = archive.Entries.FirstOrDefault(entry => entry.Name == "propunere.json") ?? throw new PackageServerOperationException("Pachetul nu conține o propunere validă.");
            string text;
            using (var reader = new StreamReader(json.Open(), Encoding.UTF8)) text = reader.ReadToEnd();
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            string Text(string name) => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
            var marker = PackageRefs.Marker(packageName);
            if ((await service.GetBoardAsync(marker, false, cancellationToken).ConfigureAwait(false)).Any(item => item.Description.Contains(marker, StringComparison.Ordinal)))
                throw new PackageServerOperationException("Acest pachet a fost deja preluat.");
            var area = root.TryGetProperty("Area", out var areaElement) && areaElement.ValueKind == JsonValueKind.Object ? areaElement : default;
            string AreaText(string name) => area.ValueKind == JsonValueKind.Object && area.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
            var images = new List<ReportImage>();
            foreach (var entry in archive.Entries.Where(entry => entry.Length > 0 && IsPicture(entry.Name)).Take(ReportImageRules.MaxImages))
            {
                using var stream = entry.Open();
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                var bytes = buffer.ToArray();
                if (bytes.Length <= ReportImageRules.MaxImageBytes && ReportImageRules.DetectImageType(bytes) is not null) images.Add(new ReportImage(ReportImageRules.KindFile, entry.Name, bytes));
            }
            var kind = ProposalRules.Kinds.Contains(Text("Kind")) ? Text("Kind") : ProposalRules.KindOther;
            var importance = ProposalRules.Importances.Contains(Text("WantedImportance")) ? Text("WantedImportance") : ProposalRules.ImportanceMedium;
            var created = await service.CreateAsync(new ProposalInput(kind, AreaText("AreaRoute"), AreaText("AreaTitle"), Text("Title"), PackageRefs.Header(marker, Text("User"), Text("Created"), Text("State")) + Text("Description"),
                Text("Benefit"), importance, images), cancellationToken).ConfigureAwait(false);
            return created.Number;
        }
    }

    private static bool IsPicture(string name) => name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".gif", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".webp", StringComparison.OrdinalIgnoreCase);
}
