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
public sealed record EFacturaMessage(string Id, string Type, DateTime? CreatedAt, string IssuerCif, string BuyerCif, string UploadId, string Details, string RequestId, string IssuerName = "", decimal? Total = null, string Currency = "", string Number = "", DateOnly? IssueDate = null);

public sealed record EFacturaList(IReadOnlyList<EFacturaMessage> Messages, string Cif, int Days, string Filter);

/// <summary>The last list read from e-Factura, kept on the server so the page shows it again without asking ANAF.</summary>
public sealed record EFacturaSavedList(EFacturaList List, DateTime FetchedAt);

/// <summary>Was a listed e-Factura invoice already taken? Yes: tied to the message, or the same number (EFacturaNumberMatch) and the same date; Maybe: the number matches, the date does not (to be checked).</summary>
public enum EFacturaTaken { No, Yes, Maybe }

public sealed record EFacturaMatch(EFacturaTaken State, IReadOnlyList<SupplierInvoice> Invoices);

public sealed record EFacturaDownload(byte[] Content, string FileName);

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
    public static (string Name, decimal? Total, string Currency, string Number, DateOnly? Date) ReadSummary(byte[] zip)
    {
        try
        {
            using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
            foreach (var entry in archive.Entries.Where(item => item.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !item.Name.StartsWith("semnatura", StringComparison.OrdinalIgnoreCase)))
            {
                if (entry.Length > 5_000_000) continue;
                using var stream = entry.Open();
                var document = XDocument.Load(stream, LoadOptions.None);
                var supplier = document.Descendants().FirstOrDefault(element => element.Name.LocalName == "AccountingSupplierParty");
                if (supplier is null) continue;
                string? Find(string name) => supplier.Descendants().FirstOrDefault(element => element.Name.LocalName == name && !string.IsNullOrWhiteSpace(element.Value))?.Value.Trim();
                var found = Find("RegistrationName") ?? Find("Name") ?? "";
                if (found.Length > 200) found = found[..200];
                var monetary = document.Descendants().FirstOrDefault(element => element.Name.LocalName == "LegalMonetaryTotal");
                var amount = monetary?.Elements().FirstOrDefault(element => element.Name.LocalName == "TaxInclusiveAmount") ?? monetary?.Elements().FirstOrDefault(element => element.Name.LocalName == "PayableAmount");
                decimal? total = amount is not null && decimal.TryParse(amount.Value.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
                string RootChild(string name) => document.Root?.Elements().FirstOrDefault(element => element.Name.LocalName == name)?.Value.Trim() ?? "";
                DateOnly? issued = DateOnly.TryParseExact(RootChild("IssueDate"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
                return (found, total, (string?)amount?.Attribute("currencyID") ?? "", RootChild("ID"), issued);
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or System.Xml.XmlException or IOException) { }
        return NoSummary;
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
}

public sealed class AnafEFacturaService(IAnafAuthService auth, ICompanySettings company, IConfiguration configuration, IHttpClientFactory httpClientFactory, IAccessControl access, ILogger<AnafEFacturaService> logger) : IAnafEFacturaService
{
    private const string Key = "setari-anaf.edit";

    private static readonly SemaphoreSlim LastGate = new(1, 1);
    private static readonly JsonSerializerOptions LastOptions = new() { WriteIndented = false };
    private string LastPath => Path.GetFullPath(configuration["Anaf:LastListPath"] ?? AppDataRoot.DataFile(configuration, "efactura-last.json"));

    public async Task<EFacturaSavedList?> GetLastListAsync(CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(Key, cancellationToken);
        return await ReadLastAsync(cancellationToken);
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
    // The internal threshold: this application asks ANAF for the same message at most 5 times a day (ANAF itself allows 10, shared with the other programs of the firm).
    private const int MaxDownloadAttemptsPerMessagePerDay = 5;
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
    private Task SpendAsync(bool list, string? id, CancellationToken cancellationToken) => WithBudgetAsync<object?>(state =>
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
            if (spent >= MaxDownloadAttemptsPerMessagePerDay) throw new AnafException($"Mesajul a fost cerut azi de {spent} ori de la ANAF (pragul intern al aplicației este 5 pe zi; limita ANAF este 10, împreună cu celelalte programe). Încearcă mâine.");
            state.Downloads[id] = spent + 1;
        }
        return null;
    }, cancellationToken);

    // ANAF answered that a limit is exceeded: nothing more of that kind today.
    private Task NoteLimitAsync(bool list, CancellationToken cancellationToken) => WithBudgetAsync<object?>(state => { if (list) state.ListBlocked = true; return null; }, cancellationToken);

    public async Task<string> GetCompanyCifAsync(CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(Key, cancellationToken);
        return await company.GetCuiAsync(cancellationToken);
    }

    public async Task<EFacturaList> ListAsync(string? cif, int days, string? filter, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(Key, cancellationToken);
        cif = string.IsNullOrWhiteSpace(cif) ? await company.GetCuiAsync(cancellationToken) : cif;
        if (string.IsNullOrWhiteSpace(cif)) throw new AnafException("Completează CUI-ul firmei în Setări → Date firmă.");
        if (EFacturaRules.Validate(cif, days, filter) is { } problem) throw new AnafException(problem);
        var normalized = EFacturaRules.NormalizeCif(cif)!;
        // The same list asked again within a few minutes is the saved one: ANAF is not asked (the call limits are shared with the other programs of the firm).
        if (await ReadLastAsync(cancellationToken) is { } recent && recent.List.Cif == normalized && recent.List.Days == days && recent.List.Filter == (filter ?? "") && DateTime.Now - recent.FetchedAt < ListCooldown && recent.FetchedAt <= DateTime.Now.AddSeconds(5))
            return recent.List;
        await SpendAsync(true, null, cancellationToken);
        var (status, body) = await GetAsync(env => EFacturaRules.ListUrl(env, normalized, days, filter), cancellationToken);
        if (IsLimitAnswer(status, body)) await NoteLimitAsync(true, cancellationToken);
        if (status != 200) throw new AnafException(StatusMessage(status, body));
        IReadOnlyList<EFacturaMessage> messages;
        try { messages = EFacturaRules.ParseList(Encoding.UTF8.GetString(body)); }
        catch (JsonException) { throw new AnafException("ANAF a returnat un răspuns necitibil."); }
        messages = await WithIssuerNamesAsync(messages, cancellationToken);
        var result = new EFacturaList(messages, normalized, days, filter ?? "");
        await SaveLastListAsync(result, cancellationToken);
        return result;
    }

    // The list of ANAF gives only the CUI of the issuer. The name is read from the invoice itself: one message per issuer is downloaded (a few at a time) and the answer is kept for
    // the CUI, so the next list of the same issuers costs nothing. A failure leaves the name empty; it never fails the list.
    private static readonly ConcurrentDictionary<string, (string Name, decimal? Total, string Currency, string Number, DateOnly? Date)> SummaryById = new();
    // Every download counts against the 10 a day ANAF allows per message, and other programs (accounting) read the same messages. So: only invoices are downloaded (not errors or other
    // messages), each message once (disk), at most MaxNameDownloads new ones per list, two at a time, and a message ANAF refused today is not asked again today; the first refusal
    // for the limit stops the automatic downloads for the rest of the day (a click on a row still tries).
    private const int MaxNameDownloads = 30;
    private static readonly ConcurrentDictionary<string, (DateOnly Day, string Reason)> RefusedToday = new();
    private static DateOnly autoBlockedDay;

    private static bool RefusedAlready(string id) => RefusedToday.TryGetValue(id, out var refused) && refused.Day == DateOnly.FromDateTime(DateTime.Now);
    private static bool IsLimitAnswer(int status, byte[] body) => status == 429 || Encoding.UTF8.GetString(body).Contains("descarcari", StringComparison.OrdinalIgnoreCase);
    private static bool IsInvoiceType(string type) => type.StartsWith("FACTURA", StringComparison.OrdinalIgnoreCase);

    // ANAF allows only 10 downloads of the same message per day, so a message is downloaded as few times as possible: the ZIPs are kept in memory (a few dozen) and what was read from
    // them (name, total, number, date) comes back from the last saved list, also after a restart.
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

    // The ZIP of every message is also kept on disk after the first successful download, so a restart, an evicted memory entry or another test run never spends one of the 10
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

    private async Task SeedFromSavedListAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (File.Exists(LastPath) && await ReadLastAsync(cancellationToken) is { } saved)
                foreach (var message in saved.List.Messages.Where(item => item.Number.Length > 0 && item.Id.Length > 0))
                    SummaryById.TryAdd(message.Id, (message.IssuerName, message.Total, message.Currency, message.Number, message.IssueDate));
        }
        catch (Exception exception) when (exception is IOException or JsonException) { }
    }

    private async Task<IReadOnlyList<EFacturaMessage>> WithIssuerNamesAsync(IReadOnlyList<EFacturaMessage> messages, CancellationToken cancellationToken)
    {
        await SeedFromSavedListAsync(cancellationToken);
        var wanted = messages.Where(message => message.IssuerCif.Length > 0 && EFacturaRules.IsMessageId(message.Id) && IsInvoiceType(message.Type) && !SummaryById.ContainsKey(message.Id) && !RefusedAlready(message.Id))
            .Take(MaxNameDownloads).ToList();
        using var gate = new SemaphoreSlim(2);
        await Task.WhenAll(wanted.Select(async message =>
        {
            await gate.WaitAsync(cancellationToken);
            try
            {
                var kept = TryGetKeptZip(message.Id);
                if (kept is null && autoBlockedDay == DateOnly.FromDateTime(DateTime.Now)) return;
                if (kept is null) await SpendAsync(false, message.Id, cancellationToken);
                var (status, body) = kept is not null ? (200, kept) : await GetAsync(env => EFacturaRules.DownloadUrl(env, message.Id), cancellationToken);
                if (status != 200 || body.Length == 0 || body[0] == (byte)'{')
                {
                    RefusedToday[message.Id] = (DateOnly.FromDateTime(DateTime.Now), ErrorText(body));
                    if (IsLimitAnswer(status, body)) autoBlockedDay = DateOnly.FromDateTime(DateTime.Now);
                }
                else
                {
                    RememberZip(message.Id, body);
                    var summary = EFacturaRules.ReadSummary(body);
                    if (summary.Name.Length > 0 || summary.Total is not null || summary.Number.Length > 0) SummaryById[message.Id] = summary;
                }
            }
            catch (AnafException) { }
            finally { gate.Release(); }
        }));
        return messages.Select(message => SummaryById.TryGetValue(message.Id, out var summary) ? message with { IssuerName = summary.Name, Total = summary.Total, Currency = summary.Currency, Number = summary.Number, IssueDate = summary.Date } : message).ToList();
    }

    public async Task<EFacturaDownload> DownloadAsync(string id, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(Key, cancellationToken);
        if (!EFacturaRules.IsMessageId(id)) throw new AnafException("Identificatorul mesajului nu este valid.");
        if (TryGetKeptZip(id) is { } kept) return new EFacturaDownload(kept, $"efactura-{id}.zip");
        if (RefusedAlready(id)) throw new AnafException("ANAF a refuzat deja azi descărcarea acestui mesaj" + (RefusedToday[id].Reason.Length > 0 ? ": " + RefusedToday[id].Reason : ".") + " Încearcă mâine (ANAF permite 10 descărcări pe zi pentru un mesaj, împreună cu celelalte programe).");
        await SpendAsync(false, id, cancellationToken);
        var (status, body) = await GetAsync(env => EFacturaRules.DownloadUrl(env, id), cancellationToken);
        if (status != 200 || (body.Length > 0 && body[0] == (byte)'{'))
        {
            RefusedToday[id] = (DateOnly.FromDateTime(DateTime.Now), ErrorText(body));
            if (IsLimitAnswer(status, body)) autoBlockedDay = DateOnly.FromDateTime(DateTime.Now);
            throw new AnafException(status != 200 ? StatusMessage(status, body) : "ANAF: " + ErrorText(body));
        }
        RememberZip(id, body);
        return new EFacturaDownload(body, $"efactura-{id}.zip");
    }

    private async Task<(int Status, byte[] Body)> GetAsync(Func<string, string> url, CancellationToken cancellationToken)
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
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { throw new AnafException("ANAF nu a răspuns în 60 de secunde."); }
        catch (HttpRequestException exception) { logger.LogWarning(exception, "ANAF e-Factura request failed"); throw new AnafException("Serviciul e-Factura al ANAF nu este disponibil."); }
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
    private const string Id = BlazorStoc.Modules.Anaf.AnafModule.ModuleId;
    public Task<EFacturaList> ListAsync(string? cif, int days, string? filter, CancellationToken cancellationToken = default) => modules.RunAsync(Id, () => inner.ListAsync(cif, days, filter, cancellationToken));
    public Task<EFacturaDownload> DownloadAsync(string id, CancellationToken cancellationToken = default) => modules.RunAsync(Id, () => inner.DownloadAsync(id, cancellationToken));
    public Task<string> GetCompanyCifAsync(CancellationToken cancellationToken = default) => modules.RunAsync(Id, () => inner.GetCompanyCifAsync(cancellationToken));
    public Task<EFacturaSavedList?> GetLastListAsync(CancellationToken cancellationToken = default) => modules.RunAsync(Id, () => inner.GetLastListAsync(cancellationToken));
}

internal sealed class UnavailableAnafEFacturaService : IAnafEFacturaService
{
    private static Task<T> Out<T>() => Task.FromException<T>(new BlazorStoc.Modules.ModuleUnavailableException(BlazorStoc.Modules.Anaf.AnafModule.ModuleId));
    public Task<EFacturaList> ListAsync(string? cif, int days, string? filter, CancellationToken cancellationToken = default) => Out<EFacturaList>();
    public Task<EFacturaDownload> DownloadAsync(string id, CancellationToken cancellationToken = default) => Out<EFacturaDownload>();
    public Task<string> GetCompanyCifAsync(CancellationToken cancellationToken = default) => Out<string>();
    public Task<EFacturaSavedList?> GetLastListAsync(CancellationToken cancellationToken = default) => Out<EFacturaSavedList?>();
}
