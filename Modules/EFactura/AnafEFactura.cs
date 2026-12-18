using BlazorStoc.Startup;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace BlazorStoc.Services;

// The invoices of e-Factura (SPV of ANAF) seen with the token of the authentication (Setari -> ANAF -> E-Factura): the list of the messages of the last days (received or sent
// invoices, errors, answers) and the download of one message (a ZIP with the XML of the invoice and the signature). Read only: nothing is changed at ANAF and nothing is written here.
// The addresses are those of the OAuth gateway of ANAF (api.anaf.ro, production or test; the older host webserviceapl.anaf.ro refuses the TLS handshake of .NET); the token goes in the Authorization header.

/// <summary>One message of the list. <see cref="Id"/> is the download id; <see cref="UploadId"/> the id of the upload (id_incarcare) the details speak about.</summary>
public sealed record EFacturaMessage(string Id, string Type, DateTime? CreatedAt, string IssuerCif, string BuyerCif, string UploadId, string Details, string RequestId, string IssuerName = "", decimal? Total = null, string Currency = "", string Number = "", DateOnly? IssueDate = null, string ReadProblem = "");

// Errors: what ANAF answered with an error while the names of the issuers were read (shown once, in a window, when the list is loaded; not kept with the saved list).
public sealed record EFacturaList(IReadOnlyList<EFacturaMessage> Messages, string Cif, int Days, string Filter, IReadOnlyList<string>? Errors = null, string? Notice = null);

/// <summary>The last list read from e-Factura, kept on the server so the page shows it again without asking ANAF.</summary>
public sealed record EFacturaSavedList(EFacturaList List, DateTime FetchedAt);

/// <summary>Was a listed e-Factura invoice already taken? Yes: tied to the message, or the same number (EFacturaNumberMatch) and the same date; Maybe: the number matches, the date does not (to be checked).</summary>
public enum EFacturaTaken { No, Yes, Maybe }

public sealed record EFacturaMatch(EFacturaTaken State, IReadOnlyList<SupplierInvoice> Invoices);

public sealed record EFacturaDownload(byte[] Content, string FileName);

/// <summary>The result of bringing one message to the disk: Fetched (downloaded now), Existing (already on the disk), Refused (not asked: refused today or the daily limit of the invoice is spent), LimitReached (ANAF said a limit is exceeded: stop), Failed.</summary>
public enum EFacturaFetchOutcome { Fetched, Existing, Refused, LimitReached, Failed, NotAvailable }

public sealed record EFacturaFetchResult(EFacturaFetchOutcome Outcome, string Error = "");

/// <summary>The downloads asked from ANAF today, by message id, and the daily limit for one invoice (Setari).</summary>
public sealed record EFacturaDownloadStats(IReadOnlyDictionary<string, int> Counts, int Limit)
{
    public int CountOf(string id) => Counts.GetValueOrDefault(id);
}

public static class EFacturaRules
{
    public const int MaxDays = 60;
    public const int DefaultDays = 2;

    /// <summary>The filters of the list: ANAF letters (P received invoices, T sent invoices, E errors, R messages of the buyer) and "" = every kind.</summary>
    public static readonly IReadOnlyList<(string Code, string Name)> Filters = [("P", "Facturi primite"), ("T", "Facturi trimise"), ("E", "Erori"), ("R", "Mesaje cumpărător"), ("", "Toate")];

    public static string FilterName(string? code) => Filters.FirstOrDefault(item => item.Code == (code ?? "")).Name ?? "Toate";

    public static string BaseUrl(string environment) =>
        environment == AnafAuthRules.Test ? "https://api.anaf.ro/test/FCTEL/rest/" : "https://api.anaf.ro/prod/FCTEL/rest/";

    /// <summary>The CUI of the firm as digits (a leading "RO" and spaces are dropped). Null when it is not a CUI (2-10 digits).</summary>
    public static string? NormalizeCif(string? text)
    {
        var value = (text ?? "").Trim().Replace(" ", "");
        if (value.StartsWith("RO", StringComparison.OrdinalIgnoreCase)) value = value[2..];
        return Regex.IsMatch(value, @"^\d{2,10}$") ? value : null;
    }

    public static int? SupplierIdByCif(IEnumerable<Supplier> suppliers, string? cif)
    {
        var digits = SupplierRules.CuiDigits(cif);
        return digits.Length == 0 ? null : suppliers.FirstOrDefault(item => SupplierRules.CuiDigits(item.Cui) == digits)?.Id;
    }

    public static EFacturaMatch Classify(EFacturaMessage message, IReadOnlyList<SupplierInvoice> taken, int? supplierId)
    {
        if (message.Id.Length > 0 && taken.Where(item => item.EFacturaId == message.Id).ToList() is { Count: > 0 } linked) return new(EFacturaTaken.Yes, linked);
        if (supplierId is null || message.Number.Length == 0) return new(EFacturaTaken.No, []);
        var candidates = EFacturaNumberMatch.Candidates(taken, supplierId.Value, message.Number);
        if (candidates.Count == 0) return new(EFacturaTaken.No, []);
        if (message.IssueDate is { } day && candidates.Where(item => item.Date == day).ToList() is { Count: > 0 } same) return new(EFacturaTaken.Yes, same);
        return new(EFacturaTaken.Maybe, candidates);
    }

    public static string? Validate(string? cif, int days, string? filter)
    {
        if (NormalizeCif(cif) is null) return "CUI-ul firmei trebuie să aibă între 2 și 10 cifre (fără RO).";
        if (days < 1 || days > MaxDays) return $"Numărul de zile trebuie să fie între 1 și {MaxDays}.";
        if (!Filters.Any(item => item.Code == (filter ?? ""))) return "Tipul de mesaje nu este cunoscut.";
        return null;
    }

    public static string ListUrl(string environment, string cif, int days, string? filter) =>
        BaseUrl(environment) + "listaMesajeFactura?zile=" + days.ToString(CultureInfo.InvariantCulture) + "&cif=" + Uri.EscapeDataString(cif)
        + (string.IsNullOrEmpty(filter) ? "" : "&filtru=" + Uri.EscapeDataString(filter));

    public static string DownloadUrl(string environment, string id) => BaseUrl(environment) + "descarcare?id=" + Uri.EscapeDataString(id);

    /// <summary>The id of a message is only digits (it goes into an address and into a file name).</summary>
    public static bool IsMessageId(string? id) => !string.IsNullOrEmpty(id) && id.Length <= 24 && id.All(char.IsAsciiDigit);

    /// <summary>The answer of listaMesajeFactura: {"mesaje":[{data_creare, cif, id_solicitare, detalii, tip, id}], ...} or {"eroare": "...", "titlu": "..."}.</summary>
    public static IReadOnlyList<EFacturaMessage> ParseList(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new AnafException("ANAF a returnat un răspuns necitibil.");
        if (root.TryGetProperty("eroare", out var error) && error.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(error.GetString()))
            throw new AnafException("ANAF: " + error.GetString());
        var list = new List<EFacturaMessage>();
        if (!root.TryGetProperty("mesaje", out var messages) || messages.ValueKind != JsonValueKind.Array) return list;
        foreach (var item in messages.EnumerateArray())
        {
            string Text(string name) => item.TryGetProperty(name, out var value) ? value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : value.ToString() : "";
            var details = Text("detalii");
            list.Add(new EFacturaMessage(Text("id"), Text("tip"), ParseDate(Text("data_creare")), Detail(details, "cif_emitent"), Detail(details, "cif_beneficiar"),
                Detail(details, "id_incarcare"), details, Text("id_solicitare")));
        }
        return list.OrderByDescending(message => message.CreatedAt ?? DateTime.MinValue).ToList();
    }

    // "Factura cu id_incarcare=5001234567 emisa de cif_emitent=8000000000 pentru cif_beneficiar=3000000000"
    private static string Detail(string details, string key)
    {
        var match = Regex.Match(details, Regex.Escape(key) + @"\s*=\s*([^\s,;]+)");
        return match.Success ? match.Groups[1].Value : "";
    }

    /// <summary>ANAF writes the creation time as yyyyMMddHHmm (local time of Romania).</summary>
    public static DateTime? ParseDate(string text) =>
        DateTime.TryParseExact(text, ["yyyyMMddHHmm", "yyyyMMddHHmmss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var value) ? value : null;

    public static string ToCsv(EFacturaList list)
    {
        var builder = new StringBuilder();
        builder.Append('﻿').AppendLine("Data;Tip;CUI emitent;Nume emitent;Valoare totală;Moneda;Id încărcare;Id descărcare;Detalii");
        foreach (var message in list.Messages)
            builder.AppendLine(string.Join(';', Csv(message.CreatedAt?.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) ?? ""), Csv(message.Type), Csv(message.IssuerCif),
                Csv(message.IssuerName), Csv(message.Total?.ToString("0.00", CultureInfo.InvariantCulture) ?? ""), Csv(message.Currency), Csv(message.UploadId), Csv(message.Id), Csv(message.Details)));
        return builder.ToString();
    }

    /// <summary>The name of the issuer (supplier) written in the invoice of a message: the ZIP of ANAF holds the invoice XML (UBL) and the signature; the name is the RegistrationName of the
    /// AccountingSupplierParty (else its PartyName). Empty when the ZIP has no readable invoice (an error message, a signature only).</summary>
    public static string ReadSupplierName(byte[] zip) => ReadSummary(zip).Name;

    public static readonly (string Name, decimal? Total, string Currency, string Number, DateOnly? Date) NoSummary = ("", null, "", "", null);

    /// <summary>The issuer name and the total of the invoice (LegalMonetaryTotal/TaxInclusiveAmount, else PayableAmount: the payable amount is 0 for an invoice already paid) with its currency, read from the invoice XML of the ZIP.</summary>
    public static (string Name, decimal? Total, string Currency, string Number, DateOnly? Date) ReadSummary(byte[] zip) => Inspect(zip).Summary;

    /// <summary>Like <see cref="ReadSummary"/>, but also says why the data could not be read (empty while they could).</summary>
    public static ((string Name, decimal? Total, string Currency, string Number, DateOnly? Date) Summary, string Problem) Inspect(byte[] zip)
    {
        var problem = "Arhiva ZIP nu conține niciun fișier XML de factură.";
        try
        {
            using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
            foreach (var entry in archive.Entries.Where(item => item.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !item.Name.StartsWith("semnatura", StringComparison.OrdinalIgnoreCase)))
            {
                if (entry.Length > 5_000_000) continue;
                using var stream = entry.Open();
                var document = XDocument.Load(stream, LoadOptions.None);
                var supplier = document.Descendants().FirstOrDefault(element => element.Name.LocalName == "AccountingSupplierParty");
                if (supplier is null) { problem = $"Fișierul {entry.Name} nu conține furnizorul facturii (AccountingSupplierParty)."; continue; }
                string? Find(string name) => supplier.Descendants().FirstOrDefault(element => element.Name.LocalName == name && !string.IsNullOrWhiteSpace(element.Value))?.Value.Trim();
                var found = Find("RegistrationName") ?? Find("Name") ?? "";
                if (found.Length > 200) found = found[..200];
                var monetary = document.Descendants().FirstOrDefault(element => element.Name.LocalName == "LegalMonetaryTotal");
                var amount = monetary?.Elements().FirstOrDefault(element => element.Name.LocalName == "TaxInclusiveAmount") ?? monetary?.Elements().FirstOrDefault(element => element.Name.LocalName == "PayableAmount");
                decimal? total = amount is not null && decimal.TryParse(amount.Value.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
                string RootChild(string name) => document.Root?.Elements().FirstOrDefault(element => element.Name.LocalName == name)?.Value.Trim() ?? "";
                DateOnly? issued = DateOnly.TryParseExact(RootChild("IssueDate"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
                var number = RootChild("ID");
                var summary = (found, total, (string?)amount?.Attribute("currencyID") ?? "", number, issued);
                return found.Length > 0 || total is not null || number.Length > 0 ? (summary, "") : (NoSummary, $"Fișierul {entry.Name} nu are emitent, număr sau total de citit.");
            }
        }
        catch (System.Xml.XmlException exception) { problem = "XML-ul facturii este necitibil: " + exception.Message; }
        catch (InvalidDataException exception) { problem = "Arhiva ZIP este invalidă sau deteriorată: " + exception.Message; }
        catch (IOException exception) { problem = "Arhiva nu a putut fi citită: " + exception.Message; }
        return (NoSummary, problem);
    }

    private static string Csv(string value)
    {
        // Text that a spreadsheet could read as a formula is prefixed; quotes are doubled.
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@') value = "'" + value;
        return value.Contains(';') || value.Contains('"') || value.Contains('\n') ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }
}

public interface IAnafEFacturaService
{
    Task<EFacturaList> ListAsync(string? cif, int days, string? filter, CancellationToken cancellationToken = default);
    Task<EFacturaDownload> DownloadAsync(string id, CancellationToken cancellationToken = default);
    /// <summary>The CUI of the firm saved in Setari -> Date firma (empty while none is saved).</summary>
    Task<string> GetCompanyCifAsync(CancellationToken cancellationToken = default);
    /// <summary>The last list read from ANAF (null while none was read). Shown again when the page opens; "Incarca lista" asks ANAF again.</summary>
    Task<EFacturaSavedList?> GetLastListAsync(CancellationToken cancellationToken = default);
    /// <summary>The counter of today's downloads from ANAF (per message) and the daily limit for one invoice.</summary>
    Task<EFacturaDownloadStats> GetDownloadStatsAsync(CancellationToken cancellationToken = default);
    /// <summary>The invoices of a list whose ZIP is not on the disk yet (and that ANAF did not refuse today): what a pickup has to download.</summary>
    Task<IReadOnlyList<EFacturaMessage>> GetMissingAsync(EFacturaList list, CancellationToken cancellationToken = default);
    /// <summary>Brings one message to the disk (a no-op when it is already there). Used by the pickup; counts against the budget of calls like any download.</summary>
    Task<EFacturaFetchResult> FetchToDiskAsync(EFacturaMessage message, CancellationToken cancellationToken = default);
    /// <summary>The list again, with the names and totals read from the ZIPs on the disk (after a pickup).</summary>
    Task<EFacturaList> RefreshAsync(EFacturaList list, CancellationToken cancellationToken = default);
    /// <summary>The retention of the downloaded invoices in days (90-365); 0 while an administrator has not set it, when nothing is removed.</summary>
    Task<int> GetRetentionDaysAsync(CancellationToken cancellationToken = default);
    /// <summary>How many downloaded invoices (and bytes) a retention of <paramref name="days"/> would remove now. Administrators only.</summary>
    Task<EFacturaRetentionPreview> PreviewRetentionAsync(int days, CancellationToken cancellationToken = default);
    /// <summary>Saves the retention and removes the invoices downloaded earlier than that many days ago (irreversible: ANAF does not list them any more). Administrators only.</summary>
    Task<EFacturaRetentionResult> ApplyRetentionAsync(int days, CancellationToken cancellationToken = default);
}

public sealed class AnafEFacturaService(IAnafAuthService auth, ICompanySettings company, IConfiguration configuration, IHttpClientFactory httpClientFactory, IAccessControl access, ILogger<AnafEFacturaService> logger, IAuditTrail? auditTrail = null) : IAnafEFacturaService
{
    // The list of the received invoices is a page of Produse (Preluare facturi din RO-eFactura): whoever may take invoices uses it; the sign-in to ANAF stays in Setari.
    private const string Key = "efactura.add";

    private static readonly SemaphoreSlim LastGate = new(1, 1);
    private static readonly JsonSerializerOptions LastOptions = new() { WriteIndented = false };
    private string LastPath => Path.GetFullPath(configuration["Anaf:LastListPath"] ?? AppDataRoot.DataFile(configuration, "efactura-last.json"));

    public async Task<EFacturaSavedList?> GetLastListAsync(CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(Key, cancellationToken);
        if (await ReadLastAsync(cancellationToken) is not { } saved) return null;
        // Besides the messages of the last listing, every invoice already downloaded to this server (in the archive, with its ZIP on the disk) is shown, however old.
        var messages = saved.List.Messages.ToList();
        var present = messages.Select(item => item.Id).ToHashSet();
        await ArchiveGate.WaitAsync(cancellationToken);
        try
        {
            var archive = ReadArchive();
            if (archive.Cif == saved.List.Cif)
                messages.AddRange(archive.Messages.Where(item => !present.Contains(item.Id) && EFacturaRules.IsMessageId(item.Id) && File.Exists(ZipPath(item.Id))));
        }
        finally { ArchiveGate.Release(); }
        messages = [.. messages.OrderByDescending(item => item.CreatedAt ?? DateTime.MinValue)];
        return saved with { List = saved.List with { Messages = WithSummaries(messages) } };
    }

    private async Task<EFacturaSavedList?> ReadLastAsync(CancellationToken cancellationToken)
    {
        await LastGate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(LastPath)) return null;
            await using var stream = File.OpenRead(LastPath);
            return await JsonSerializer.DeserializeAsync<EFacturaSavedList>(stream, LastOptions, cancellationToken);
        }
        catch (JsonException) { return null; }
        finally { LastGate.Release(); }
    }

    private async Task SaveLastListAsync(EFacturaList list, CancellationToken cancellationToken)
    {
        await LastGate.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LastPath)!);
            var temp = LastPath + ".tmp";
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(new EFacturaSavedList(list, DateTime.Now), LastOptions), new UTF8Encoding(false), cancellationToken);
            File.Move(temp, LastPath, true);
        }
        catch (IOException exception) { logger.LogWarning(exception, "The last e-Factura list could not be kept"); }
        finally { LastGate.Release(); }
    }

    // ---- the budget of the calls to ANAF (limits of the official document limiteApeluriAPI.txt: 10 downloads a day of the same message, 1500 plain lists a day per CUI, 1000 calls a minute;
    // ignoring the "limit exceeded" answers again and again can get the access to the API blocked, and the accounting programs of the firm read the same messages) ----
    // Kept small on purpose, far under the limits, and written to disk so a restart does not forget what was spent today.
    private const int MaxListCallsPerDay = 200;
    // The limit of downloads of one invoice a day is set in Setari (1-7, default 5); the counter below is what was spent today.
    private static readonly TimeSpan ListCooldown = TimeSpan.FromMinutes(5);
    private static readonly SemaphoreSlim BudgetGate = new(1, 1);

    private sealed class BudgetState
    {
        public string Day { get; set; } = "";
        public int ListCalls { get; set; }
        public bool ListBlocked { get; set; }
        public Dictionary<string, int> Downloads { get; set; } = [];
    }

    private string BudgetPath => Path.Combine(Path.GetDirectoryName(LastPath)!, "efactura-state.json");

    private async Task<T> WithBudgetAsync<T>(Func<BudgetState, T> work, CancellationToken cancellationToken)
    {
        await BudgetGate.WaitAsync(cancellationToken);
        try
        {
            var state = new BudgetState();
            try { if (File.Exists(BudgetPath)) state = JsonSerializer.Deserialize<BudgetState>(await File.ReadAllTextAsync(BudgetPath, cancellationToken)) ?? state; }
            catch (Exception exception) when (exception is IOException or JsonException) { state = new BudgetState(); }
            var today = DateOnly.FromDateTime(DateTime.Now).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (state.Day != today) state = new BudgetState { Day = today };
            T result;
            try { result = work(state); }
            finally
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(BudgetPath)!);
                    await File.WriteAllTextAsync(BudgetPath, JsonSerializer.Serialize(state), new UTF8Encoding(false), cancellationToken);
                }
                catch (IOException exception) { logger.LogWarning(exception, "The e-Factura call budget could not be kept"); }
            }
            return result;
        }
        finally { BudgetGate.Release(); }
    }

    // Counted before the call (a call that fails halfway still reached ANAF). Throws when today's budget is spent or ANAF already said the limit is exceeded.
    private async Task SpendAsync(bool list, string? id, CancellationToken cancellationToken)
    {
        var limit = list ? 0 : await auth.GetDownloadLimitAsync(cancellationToken);
        await WithBudgetAsync<object?>(state =>
    {
        if (list)
        {
            if (state.ListBlocked) throw new AnafException("ANAF a răspuns azi că limita de interogări a fost depășită. Lista nu se mai cere până mâine; între timp rămâne cea salvată.");
            if (state.ListCalls >= MaxListCallsPerDay) throw new AnafException($"Aplicația a cerut azi lista de {MaxListCallsPerDay} de ori și se oprește ca să lase limita de interogări ANAF și altor programe. Rămâne lista salvată; reîncearcă mâine.");
            state.ListCalls++;
        }
        else if (id is not null)
        {
            var spent = state.Downloads.GetValueOrDefault(id);
            if (spent >= limit) throw new AnafException($"Mesajul a fost cerut azi de {spent} ori de la ANAF (limita setată în aplicație este {limit} pe zi; limita ANAF este 10, împreună cu celelalte programe). Încearcă mâine.");
            state.Downloads[id] = spent + 1;
        }
        return null;
    }, cancellationToken);
    }

    public async Task<EFacturaDownloadStats> GetDownloadStatsAsync(CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(Key, cancellationToken);
        var limit = await auth.GetDownloadLimitAsync(cancellationToken);
        var counts = await WithBudgetAsync(state => (IReadOnlyDictionary<string, int>)new Dictionary<string, int>(state.Downloads), cancellationToken);
        return new EFacturaDownloadStats(counts, limit);
    }

    // ANAF answered that a limit is exceeded: nothing more of that kind today.
    private Task NoteLimitAsync(bool list, CancellationToken cancellationToken) => WithBudgetAsync<object?>(state => { if (list) state.ListBlocked = true; return null; }, cancellationToken);

    // An error answered by ANAF (HTTP error, limit exceeded, no answer) goes to the journal with what was asked and what ANAF said; the user sees it in a window.
    private async Task AuditErrorAsync(string operation, string target, string text, CancellationToken cancellationToken)
    {
        try { await AuditRecorder.RecordActionAsync(auditTrail, access, "IntegrareANAF", AuditActions.AnafEFacturaError, "efactura", target, operation + ": " + text, "", cancellationToken); }
        catch (Exception exception) when (exception is not OperationCanceledException) { logger.LogWarning(exception, "The ANAF e-Factura error could not be journaled"); }
    }

    public async Task<string> GetCompanyCifAsync(CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(Key, cancellationToken);
        return await company.GetCuiAsync(cancellationToken);
    }

    // ---- the archive: every message ever listed (the invoices received) stays in efactura-archive.json and its ZIP on the disk, so ANAF is asked only for the days not covered yet and
    // each message is downloaded once, ever. What is read from a ZIP (issuer, total, number, date) is rebuilt from the disk, so nothing else has to be kept. ----
    private sealed class Archive
    {
        public string Cif { get; set; } = "";
        public string Filter { get; set; } = "";
        public DateOnly? CoveredSince { get; set; }
        public DateTime? LastListedAt { get; set; }
        public List<EFacturaMessage> Messages { get; set; } = [];
    }

    private static readonly SemaphoreSlim ArchiveGate = new(1, 1);
    private string ArchivePath => Path.Combine(Path.GetDirectoryName(LastPath)!, "efactura-archive.json");

    private Archive ReadArchive()
    {
        try { if (File.Exists(ArchivePath)) return JsonSerializer.Deserialize<Archive>(File.ReadAllText(ArchivePath), LastOptions) ?? new Archive(); }
        catch (Exception exception) when (exception is IOException or JsonException) { }
        return new Archive();
    }

    private void WriteArchive(Archive archive)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ArchivePath)!);
            var temp = ArchivePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(archive, LastOptions), new UTF8Encoding(false));
            File.Move(temp, ArchivePath, true);
        }
        catch (IOException exception) { logger.LogWarning(exception, "The e-Factura archive could not be kept"); }
    }

    private static DateTime Today => DateTime.Now.Date;

    // The names and totals come from the ZIP of each message (a few milliseconds each); the ones already read are kept in memory.
    private IReadOnlyList<EFacturaMessage> WithSummaries(IEnumerable<EFacturaMessage> messages) => messages.Select(WithSummary).ToList();

    private EFacturaMessage WithSummary(EFacturaMessage message)
    {
        var cleared = message with { IssuerName = "", Total = null, Currency = "", Number = "", IssueDate = null, ReadProblem = "" };
        if (!EFacturaRules.IsMessageId(message.Id) || !File.Exists(ZipPath(message.Id)))
        {
            // No ZIP on the disk (not downloaded yet, or removed by the retention): nothing is shown from it; a failed download is a problem of its own.
            SummaryById.TryRemove(message.Id, out _);
            return FetchProblems.TryGetValue(message.Id, out var failed) ? cleared with { ReadProblem = failed } : cleared;
        }
        if (!SummaryById.TryGetValue(message.Id, out var summary))
        {
            var zip = ReadZipFromDisk(message.Id);
            if (zip is null) return cleared with { ReadProblem = "Fișierul ZIP de pe server este gol sau conține un răspuns de eroare de la ANAF în loc de factură." };
            var (read, problem) = EFacturaRules.Inspect(zip);
            if (problem.Length > 0) return cleared with { ReadProblem = problem };
            summary = read;
            SummaryById[message.Id] = summary;
        }
        return message with { IssuerName = summary.Name, Total = summary.Total, Currency = summary.Currency, Number = summary.Number, IssueDate = summary.Date, ReadProblem = "" };
    }

    public async Task<EFacturaList> ListAsync(string? cif, int days, string? filter, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(Key, cancellationToken);
        cif = string.IsNullOrWhiteSpace(cif) ? await company.GetCuiAsync(cancellationToken) : cif;
        if (string.IsNullOrWhiteSpace(cif)) throw new AnafException("Completează CUI-ul firmei în Setări → Date firmă.");
        if (EFacturaRules.Validate(cif, days, filter) is { } problem) throw new AnafException(problem);
        var normalized = EFacturaRules.NormalizeCif(cif)!;
        await ArchiveGate.WaitAsync(cancellationToken);
        try
        {
            var archive = ReadArchive();
            if (archive.Cif != normalized || archive.Filter != (filter ?? "")) archive = new Archive { Cif = normalized, Filter = filter ?? "" };
            var covered = archive.CoveredSince is { } since && since.ToDateTime(TimeOnly.MinValue) <= Today.AddDays(-days);
            // Asked again within a few minutes, or the days are already covered by the archive and the last listing is recent: ANAF is not asked at all (the call limits are shared with the other programs of the firm).
            var recent = archive.LastListedAt is { } listed && DateTime.Now - listed < ListCooldown && listed <= DateTime.Now.AddSeconds(5);
            string? notice = null;
            // Without a usable sign-in to ANAF the list is made from the archive (the messages listed before, here or brought by the migration); nothing is asked and nothing is counted.
            // With an empty archive there is nothing to show, so the reason is given as before.
            if (!(covered && recent))
            {
                try { await auth.GetAccessTokenAsync(cancellationToken); }
                catch (AnafException exception) when (archive.Messages.Count > 0)
                {
                    notice = "Lista este din arhiva locală" + (archive.LastListedAt is { } lastListed ? " (ultima interogare ANAF: " + lastListed.ToString("dd.MM.yyyy HH:mm") + ")" : "") + ". " + exception.Message + " Facturile noi apar după autentificare.";
                    recent = true; covered = true;
                }
            }
            if (!(covered && recent))
            {
                // Only the days that are missing are asked for: since the last listing (plus one day of margin) when the interval is already covered, else the whole interval.
                var requestDays = covered && archive.LastListedAt is { } last ? Math.Clamp((int)(Today - last.Date).TotalDays + 1, 1, EFacturaRules.MaxDays) : days;
                await SpendAsync(true, null, cancellationToken);
                var listTarget = "Lista facturilor primite, CUI " + normalized;
                var (status, body) = await GetAsync("Interogare listă", listTarget, env => EFacturaRules.ListUrl(env, normalized, requestDays, filter), cancellationToken);
                if (IsLimitAnswer(status, body)) await NoteLimitAsync(true, cancellationToken);
                if (status != 200)
                {
                    var failure = StatusMessage(status, body);
                    await AuditErrorAsync("Interogare listă", listTarget, failure, cancellationToken);
                    throw new AnafException(failure);
                }
                IReadOnlyList<EFacturaMessage> messages;
                try { messages = EFacturaRules.ParseList(Encoding.UTF8.GetString(body)); }
                catch (JsonException) { throw new AnafException("ANAF a returnat un răspuns necitibil."); }
                var known = archive.Messages.ToDictionary(item => item.Id);
                foreach (var message in messages.Where(item => EFacturaRules.IsMessageId(item.Id))) known[message.Id] = message;
                archive.Messages = [.. known.Values.OrderByDescending(item => item.CreatedAt ?? DateTime.MinValue)];
                archive.LastListedAt = DateTime.Now;
                var from = DateOnly.FromDateTime(Today.AddDays(-requestDays));
                archive.CoveredSince = archive.CoveredSince is { } existing && covered ? existing : from;
                WriteArchive(archive);
            }
            // The list shows the interval asked for and, besides, every invoice already downloaded to this server (its ZIP is on the disk), however old: the interval only decides what is asked from ANAF.
            var shown = archive.Messages.Where(item => (item.CreatedAt ?? DateTime.MinValue) >= Today.AddDays(-days) || (EFacturaRules.IsMessageId(item.Id) && File.Exists(ZipPath(item.Id)))).ToList();
            var result = new EFacturaList(WithSummaries(shown), normalized, days, filter ?? "", null, notice);
            if (notice is null) await SaveLastListAsync(result, cancellationToken);
            return result;
        }
        finally { ArchiveGate.Release(); }
    }

    public async Task<int> GetRetentionDaysAsync(CancellationToken cancellationToken = default)
    {
        await access.EnsureAdministratorAsync(cancellationToken);
        return EFacturaRetention.ReadDays(configuration);
    }

    public async Task<EFacturaRetentionPreview> PreviewRetentionAsync(int days, CancellationToken cancellationToken = default)
    {
        await access.EnsureAdministratorAsync(cancellationToken);
        if (EFacturaRetention.Validate(days) is { } problem) throw new AnafException(problem);
        return EFacturaRetention.Preview(configuration, days, DateTime.UtcNow);
    }

    public async Task<EFacturaRetentionResult> ApplyRetentionAsync(int days, CancellationToken cancellationToken = default)
    {
        await access.EnsureAdministratorAsync(cancellationToken);
        if (EFacturaRetention.Validate(days) is { } problem) throw new AnafException(problem);
        var old = EFacturaRetention.ReadDays(configuration);
        EFacturaRetention.WriteDays(configuration, days);
        await AuditRecorder.RecordActionAsync(auditTrail, access, "IntegrareANAF", AuditActions.EFacturaRetentionSet, "efactura-retentie", "Retenție facturi RO-eFactura descărcate",
            AuditDetails.Identification(("Perioadă veche", old == 0 ? "nesetată (nu se șterge nimic)" : $"{old} zile"), ("Perioadă nouă", $"{days} zile")), "", cancellationToken);
        return await EFacturaRetention.RemoveAsync(configuration, days, DateTime.UtcNow, auditTrail, access, $"perioada de retenție a fost setată la {days} zile", logger, cancellationToken);
    }

    public async Task<EFacturaList> RefreshAsync(EFacturaList list, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(Key, cancellationToken);
        var refreshed = list with { Messages = WithSummaries(list.Messages) };
        await SaveLastListAsync(refreshed, cancellationToken);
        return refreshed;
    }

    public async Task<IReadOnlyList<EFacturaMessage>> GetMissingAsync(EFacturaList list, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(Key, cancellationToken);
        return list.Messages.Where(message => message.Id.Length > 0 && EFacturaRules.IsMessageId(message.Id) && IsInvoiceType(message.Type) && !File.Exists(ZipPath(message.Id)) && !RefusedAlready(message.Id)).ToList();
    }

    // Every download counts against the 10 a day ANAF allows per message, and other programs (accounting) read the same messages. So: only invoices are downloaded (not errors or other
    // messages), each message once (disk), and a message ANAF refused today is not asked again today; the first refusal for the limit stops the downloads for the rest of the day.
    private static readonly ConcurrentDictionary<string, (string Name, decimal? Total, string Currency, string Number, DateOnly? Date)> SummaryById = new();
    private static readonly ConcurrentDictionary<string, (DateOnly Day, string Reason)> RefusedToday = new();
    // Invoices whose download failed (kept in memory until one succeeds): they stay in the table with a problem badge.
    private static readonly ConcurrentDictionary<string, string> FetchProblems = new();
    private static DateOnly autoBlockedDay;

    private static bool RefusedAlready(string id) => RefusedToday.TryGetValue(id, out var refused) && refused.Day == DateOnly.FromDateTime(DateTime.Now);
    private static bool IsLimitAnswer(int status, byte[] body) => status == 429 || Encoding.UTF8.GetString(body).Contains("descarcari", StringComparison.OrdinalIgnoreCase);
    private static bool IsInvoiceType(string type) => type.StartsWith("FACTURA", StringComparison.OrdinalIgnoreCase);

    // ANAF allows only 10 downloads of the same message per day, so a message is downloaded as few times as possible: the ZIPs are kept in memory (a few dozen) and on the disk for good.
    private static readonly ConcurrentDictionary<string, byte[]> ZipCache = new();
    private static readonly ConcurrentQueue<string> ZipOrder = new();
    private const int MaxCachedZips = 40;

    private void RememberZip(string id, byte[] body)
    {
        SaveZipToDisk(id, body);
        if (!ZipCache.TryAdd(id, body)) return;
        ZipOrder.Enqueue(id);
        while (ZipOrder.Count > MaxCachedZips && ZipOrder.TryDequeue(out var old)) ZipCache.TryRemove(old, out _);
    }

    // The ZIP of every message is kept on disk after the first successful download, so a restart, an evicted memory entry or another test run never spends one of the 10
    // daily downloads ANAF allows for the same message (and leaves them for other programs reading the same e-Factura list). The id is digits only, so it is a safe file name.
    private string ZipPath(string id) => Path.Combine(Path.GetDirectoryName(LastPath)!, "efactura-zips", id + ".zip");

    private byte[]? ReadZipFromDisk(string id)
    {
        try
        {
            var path = ZipPath(id);
            if (!File.Exists(path)) return null;
            var body = File.ReadAllBytes(path);
            return body.Length > 0 && body[0] != (byte)'{' ? body : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return null; }
    }

    private void SaveZipToDisk(string id, byte[] body)
    {
        try
        {
            var path = ZipPath(id);
            if (File.Exists(path)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllBytes(temp, body);
            File.Move(temp, path, true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { logger.LogWarning(exception, "The e-Factura ZIP {Id} could not be kept on disk", id); }
    }

    private byte[]? TryGetKeptZip(string id)
    {
        if (ZipCache.TryGetValue(id, out var memory)) return memory;
        var disk = ReadZipFromDisk(id);
        if (disk is not null) RememberZip(id, disk);
        return disk;
    }

    public async Task<EFacturaFetchResult> FetchToDiskAsync(EFacturaMessage message, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(Key, cancellationToken);
        if (!EFacturaRules.IsMessageId(message.Id)) return new(EFacturaFetchOutcome.Failed, "Identificatorul mesajului nu este valid.");
        if (File.Exists(ZipPath(message.Id))) return new(EFacturaFetchOutcome.Existing);
        if (RefusedAlready(message.Id)) return Problem(message.Id, new(EFacturaFetchOutcome.Refused, "ANAF a refuzat deja azi descărcarea acestui mesaj" + (RefusedToday[message.Id].Reason.Length > 0 ? ": " + RefusedToday[message.Id].Reason : ".")));
        if (autoBlockedDay == DateOnly.FromDateTime(DateTime.Now)) return Problem(message.Id, new(EFacturaFetchOutcome.LimitReached, "ANAF a răspuns azi că limita de descărcări a fost depășită."));
        var label = $"Factura {(message.UploadId.Length > 0 ? message.UploadId : message.Id)} ({message.IssuerCif})";
        // Without a usable sign-in to ANAF nothing is asked and nothing is counted: the whole pickup stops.
        try { await auth.GetAccessTokenAsync(cancellationToken); }
        catch (AnafException exception) { return new(EFacturaFetchOutcome.NotAvailable, exception.Message); }
        try { await SpendAsync(false, message.Id, cancellationToken); }
        catch (AnafException exception) { return Problem(message.Id, new(EFacturaFetchOutcome.Refused, exception.Message)); }
        try
        {
            var (status, body) = await GetAsync("Descărcare factură", "Mesaj " + message.Id, env => EFacturaRules.DownloadUrl(env, message.Id), cancellationToken);
            if (status != 200 || body.Length == 0 || body[0] == (byte)'{')
            {
                var failure = $"{label}: " + (status != 200 ? StatusMessage(status, body) : "ANAF: " + ErrorText(body));
                await AuditErrorAsync("Descărcare factură", "Mesaj " + message.Id, failure, CancellationToken.None);
                RefusedToday[message.Id] = (DateOnly.FromDateTime(DateTime.Now), ErrorText(body));
                if (IsLimitAnswer(status, body)) { autoBlockedDay = DateOnly.FromDateTime(DateTime.Now); return Problem(message.Id, new(EFacturaFetchOutcome.LimitReached, failure)); }
                return Problem(message.Id, new(EFacturaFetchOutcome.Failed, failure));
            }
            RememberZip(message.Id, body);
            FetchProblems.TryRemove(message.Id, out _);
            var (summary, unreadable) = EFacturaRules.Inspect(body);
            if (unreadable.Length == 0) SummaryById[message.Id] = summary;
            else await AuditErrorAsync("Factură RO-eFactura ilizibilă", "Mesaj " + message.Id, $"{label}: {unreadable}", CancellationToken.None);
            return new(EFacturaFetchOutcome.Fetched);
        }
        catch (AnafException exception) { return Problem(message.Id, new(EFacturaFetchOutcome.Failed, $"{label}: {exception.Message}")); }
    }

    private static EFacturaFetchResult Problem(string id, EFacturaFetchResult result)
    {
        FetchProblems[id] = "Descărcarea de la ANAF a eșuat: " + result.Error;
        return result;
    }

    public async Task<EFacturaDownload> DownloadAsync(string id, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(Key, cancellationToken);
        if (!EFacturaRules.IsMessageId(id)) throw new AnafException("Identificatorul mesajului nu este valid.");
        if (TryGetKeptZip(id) is { } kept) return new EFacturaDownload(kept, $"efactura-{id}.zip");
        if (RefusedAlready(id)) throw new AnafException("ANAF a refuzat deja azi descărcarea acestui mesaj" + (RefusedToday[id].Reason.Length > 0 ? ": " + RefusedToday[id].Reason : ".") + " Încearcă mâine (ANAF permite 10 descărcări pe zi pentru un mesaj, împreună cu celelalte programe).");
        await SpendAsync(false, id, cancellationToken);
        var (status, body) = await GetAsync("Descărcare factură", "Mesaj " + id, env => EFacturaRules.DownloadUrl(env, id), cancellationToken);
        if (status != 200 || (body.Length > 0 && body[0] == (byte)'{'))
        {
            await AuditErrorAsync("Descărcare factură", "Mesaj " + id, status != 200 ? StatusMessage(status, body) : "ANAF: " + ErrorText(body), cancellationToken);
            RefusedToday[id] = (DateOnly.FromDateTime(DateTime.Now), ErrorText(body));
            if (IsLimitAnswer(status, body)) autoBlockedDay = DateOnly.FromDateTime(DateTime.Now);
            throw new AnafException(status != 200 ? StatusMessage(status, body) : "ANAF: " + ErrorText(body));
        }
        RememberZip(id, body);
        return new EFacturaDownload(body, $"efactura-{id}.zip");
    }

    private async Task<(int Status, byte[] Body)> GetAsync(string operation, string target, Func<string, string> url, CancellationToken cancellationToken)
    {
        var (token, environment) = await auth.GetAccessTokenAsync(cancellationToken);
        try
        {
            using var client = httpClientFactory.CreateClient(AnafService.ClientName);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(60));
            using var request = new HttpRequestMessage(HttpMethod.Get, url(environment));
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            using var response = await client.SendAsync(request, timeout.Token);
            var body = await response.Content.ReadAsByteArrayAsync(timeout.Token);
            return ((int)response.StatusCode, body);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { const string text = "ANAF nu a răspuns în 60 de secunde."; await AuditErrorAsync(operation, target, text, CancellationToken.None); throw new AnafException(text); }
        catch (HttpRequestException exception) { logger.LogWarning(exception, "ANAF e-Factura request failed"); const string text = "Serviciul RO-eFactura al ANAF nu este disponibil."; await AuditErrorAsync(operation, target, text, CancellationToken.None); throw new AnafException(text); }
    }

    private static string StatusMessage(int status, byte[] body) => status switch
    {
        401 or 403 => "ANAF a refuzat tokenul (HTTP " + status + "). Autentifică-te din nou în ANAF sau verifică dacă certificatul are drepturi pentru firma aleasă.",
        429 => "ANAF a limitat cererile (prea multe într-un interval scurt). Încearcă peste câteva minute.",
        _ => "ANAF a răspuns cu eroare (HTTP " + status + "). " + ErrorText(body)
    };

    private static string ErrorText(byte[] body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            foreach (var name in new[] { "eroare", "mesaj", "message", "titlu" })
                if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString()))
                    return value.GetString()!;
        }
        catch (JsonException) { }
        return "";
    }
}

internal sealed class GuardedAnafEFacturaService(IAnafEFacturaService inner, BlazorStoc.Modules.ModuleRegistry modules) : IAnafEFacturaService
{
    private const string Id = BlazorStoc.Modules.EFactura.EFacturaModule.ModuleId;
    public Task<EFacturaList> ListAsync(string? cif, int days, string? filter, CancellationToken cancellationToken = default) => modules.RunAsync(Id, () => inner.ListAsync(cif, days, filter, cancellationToken));
    public Task<EFacturaDownload> DownloadAsync(string id, CancellationToken cancellationToken = default) => modules.RunAsync(Id, () => inner.DownloadAsync(id, cancellationToken));
    public Task<string> GetCompanyCifAsync(CancellationToken cancellationToken = default) => modules.RunAsync(Id, () => inner.GetCompanyCifAsync(cancellationToken));
    public Task<EFacturaSavedList?> GetLastListAsync(CancellationToken cancellationToken = default) => modules.RunAsync(Id, () => inner.GetLastListAsync(cancellationToken));
    public Task<EFacturaDownloadStats> GetDownloadStatsAsync(CancellationToken cancellationToken = default) => modules.RunAsync(Id, () => inner.GetDownloadStatsAsync(cancellationToken));
    public Task<IReadOnlyList<EFacturaMessage>> GetMissingAsync(EFacturaList list, CancellationToken cancellationToken = default) => modules.RunAsync(Id, () => inner.GetMissingAsync(list, cancellationToken));
    public Task<EFacturaFetchResult> FetchToDiskAsync(EFacturaMessage message, CancellationToken cancellationToken = default) => modules.RunAsync(Id, () => inner.FetchToDiskAsync(message, cancellationToken));
    public Task<EFacturaList> RefreshAsync(EFacturaList list, CancellationToken cancellationToken = default) => modules.RunAsync(Id, () => inner.RefreshAsync(list, cancellationToken));
    public Task<int> GetRetentionDaysAsync(CancellationToken cancellationToken = default) => modules.RunAsync(Id, () => inner.GetRetentionDaysAsync(cancellationToken));
    public Task<EFacturaRetentionPreview> PreviewRetentionAsync(int days, CancellationToken cancellationToken = default) => modules.RunAsync(Id, () => inner.PreviewRetentionAsync(days, cancellationToken));
    public Task<EFacturaRetentionResult> ApplyRetentionAsync(int days, CancellationToken cancellationToken = default) => modules.RunAsync(Id, () => inner.ApplyRetentionAsync(days, cancellationToken));
}

internal sealed class UnavailableAnafEFacturaService : IAnafEFacturaService
{
    private static Task<T> Out<T>() => Task.FromException<T>(new BlazorStoc.Modules.ModuleUnavailableException(BlazorStoc.Modules.EFactura.EFacturaModule.ModuleId));
    public Task<EFacturaList> ListAsync(string? cif, int days, string? filter, CancellationToken cancellationToken = default) => Out<EFacturaList>();
    public Task<EFacturaDownload> DownloadAsync(string id, CancellationToken cancellationToken = default) => Out<EFacturaDownload>();
    public Task<string> GetCompanyCifAsync(CancellationToken cancellationToken = default) => Out<string>();
    public Task<EFacturaSavedList?> GetLastListAsync(CancellationToken cancellationToken = default) => Out<EFacturaSavedList?>();
    public Task<EFacturaDownloadStats> GetDownloadStatsAsync(CancellationToken cancellationToken = default) => Out<EFacturaDownloadStats>();
    public Task<IReadOnlyList<EFacturaMessage>> GetMissingAsync(EFacturaList list, CancellationToken cancellationToken = default) => Out<IReadOnlyList<EFacturaMessage>>();
    public Task<EFacturaFetchResult> FetchToDiskAsync(EFacturaMessage message, CancellationToken cancellationToken = default) => Out<EFacturaFetchResult>();
    public Task<EFacturaList> RefreshAsync(EFacturaList list, CancellationToken cancellationToken = default) => Out<EFacturaList>();
    public Task<int> GetRetentionDaysAsync(CancellationToken cancellationToken = default) => Out<int>();
    public Task<EFacturaRetentionPreview> PreviewRetentionAsync(int days, CancellationToken cancellationToken = default) => Out<EFacturaRetentionPreview>();
    public Task<EFacturaRetentionResult> ApplyRetentionAsync(int days, CancellationToken cancellationToken = default) => Out<EFacturaRetentionResult>();
}
