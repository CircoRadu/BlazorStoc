using System.Net;
using System.Text;
using BlazorStoc.Components.Shared;
using BlazorStoc.Services;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace BlazorStoc.Checks;

// The invoices of e-Factura (Setari -> ANAF -> E-Factura, section 3): the rules (CUI, days, filter, addresses), the reading of the list of ANAF, the CSV, and the service with a
// stand-in for ANAF: the token goes in the Authorization header, the right address of the environment is called, errors of ANAF become clear messages, nothing is written at ANAF.
public static class EFacturaChecks
{
    private const string Sample = """
        {"mesaje":[
          {"data_creare":"202312151030","cif":"9178894","id_solicitare":"5001","detalii":"Factura cu id_incarcare=5001234567 emisa de cif_emitent=8000000000 pentru cif_beneficiar=9178894","tip":"FACTURA PRIMITA","id":"3001"},
          {"data_creare":"202312161115","cif":"9178894","id_solicitare":"5002","detalii":"Factura cu id_incarcare=5001234999 emisa de cif_emitent=7000000000 pentru cif_beneficiar=9178894","tip":"FACTURA PRIMITA","id":"3002"}
        ],"serial":"1234AB5678","cui":"9178894","titlu":"Lista Mesaje"}
        """;

    private sealed class Capture : HttpMessageHandler
    {
        public readonly List<HttpRequestMessage> Requests = [];
        public int Status = 200;
        public byte[] Body = Encoding.UTF8.GetBytes(Sample);
        public byte[]? DownloadBody = [(byte)'P', (byte)'K', 3, 4];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)Status) { Content = new ByteArrayContent(request.RequestUri!.AbsoluteUri.Contains("descarcare") && DownloadBody is not null ? DownloadBody : Body) });
        }
    }

    private sealed class Factory(Capture handler) : IHttpClientFactory { public HttpClient CreateClient(string name) => new(handler, false); }

    private sealed class FakeAuth(string token, string environment) : IAnafAuthService
    {
        public Task<AnafAuthView> GetAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task SaveSettingsAsync(AnafAuthSettings settings, string? newSecret, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<string> BeginAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task CompleteAsync(string? code, string? state, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task RefreshAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DisconnectAsync(string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<(string Token, string Environment)> GetAccessTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult((token, environment));
    }

    private sealed class FakeCompany(string cui) : ICompanySettings
    {
        public Task<string> GetNameAsync(CancellationToken cancellationToken = default) => Task.FromResult("Firma");
        public Task<string?> GetSavedNameAsync(CancellationToken cancellationToken = default) => Task.FromResult<string?>("Firma");
        public Task<string> SaveNameAsync(string name, CancellationToken cancellationToken = default) => Task.FromResult(name);
        public Task<string> GetCuiAsync(CancellationToken cancellationToken = default) => Task.FromResult(cui);
        public Task<string> SaveCuiAsync(string? value, CancellationToken cancellationToken = default) => Task.FromResult(value ?? "");
    }

    public static async Task RunAsync(Action<bool, string> check)
    {
        // Rules.
        check(EFacturaRules.NormalizeCif(" RO 9178894 ") == "9178894" && EFacturaRules.NormalizeCif("9178894") == "9178894" && EFacturaRules.NormalizeCif("1") is null
            && EFacturaRules.NormalizeCif("12345678901") is null && EFacturaRules.NormalizeCif("RO12a") is null && EFacturaRules.NormalizeCif(null) is null, "e-Factura: the CUI is 2-10 digits, a leading RO and spaces are dropped, anything else is refused");
        check(EFacturaRules.Validate("9178894", 3, "P") is null && EFacturaRules.Validate("9178894", 60, "") is null && EFacturaRules.Validate("9178894", 0, "P") is not null
            && EFacturaRules.Validate("9178894", 61, "P") is not null && EFacturaRules.Validate("9178894", 3, "X") is not null && EFacturaRules.Validate("x", 3, "P") is not null, "e-Factura: 1-60 days, a known filter (or all) and a valid CUI are required");
        check(EFacturaRules.ListUrl(AnafAuthRules.Production, "9178894", 3, "P") == "https://api.anaf.ro/prod/FCTEL/rest/listaMesajeFactura?zile=3&cif=9178894&filtru=P"
            && EFacturaRules.ListUrl(AnafAuthRules.Test, "9178894", 60, "") == "https://api.anaf.ro/test/FCTEL/rest/listaMesajeFactura?zile=60&cif=9178894"
            && EFacturaRules.DownloadUrl(AnafAuthRules.Production, "3001") == "https://api.anaf.ro/prod/FCTEL/rest/descarcare?id=3001", "e-Factura: the addresses are those of the production or test environment, no filter when all kinds are asked");
        check(EFacturaRules.IsMessageId("3001") && !EFacturaRules.IsMessageId("") && !EFacturaRules.IsMessageId("../1") && !EFacturaRules.IsMessageId("12a") && !EFacturaRules.IsMessageId(new string('1', 25)), "e-Factura: the id of a message is only digits (it goes into an address and a file name)");

        // Already taken? The digits decide, within the supplier.
        check(EFacturaNumberMatch.Matches("123", "ATU123") && EFacturaNumberMatch.Matches("AT123", "ATU123") && EFacturaNumberMatch.Matches("atu 123", "ATU123") && EFacturaNumberMatch.Matches("ATU123", "ATU123")
              && !EFacturaNumberMatch.Matches("123", "ATU1234") && !EFacturaNumberMatch.Matches("123", "ATU0123") && !EFacturaNumberMatch.Matches("123", "ATU2026123") && !EFacturaNumberMatch.Matches("XY123", "ATU123")
              && !EFacturaNumberMatch.Matches("ABC", "ABC") && !EFacturaNumberMatch.Matches("", "ATU123"), "e-Factura taken check: the digits must be the same in the same order, no digit more or less (123 is ATU123, not ATU1234 or ATU0123); a number with no digits matches nothing");
        SupplierInvoice Taken(int id, int supplier, string number, DateOnly date, string link = "") => new(id, supplier, "F", number, date, "u", DateTime.UtcNow, 0, "manual", link);
        var day = new DateOnly(2026, 12, 9);
        var invoices = new List<SupplierInvoice> { Taken(1, 7, "123", day), Taken(2, 8, "123", day), Taken(3, 7, "55", day.AddDays(-3)), Taken(4, 7, "ATU900", day, "3009") };
        EFacturaMessage Listed(string id, string number, DateOnly? date) => new(id, "FACTURA PRIMITA", null, "7", "1", "u", "", "r", "F", null, "RON", number, date);
        check(EFacturaRules.Classify(Listed("3001", "ATU123", day), invoices, 7) is { State: EFacturaTaken.Yes } same && same.Invoices.Single().Id == 1
              && EFacturaRules.Classify(Listed("3002", "ATU123", day.AddDays(2)), invoices, 7) is { State: EFacturaTaken.Maybe }
              && EFacturaRules.Classify(Listed("3003", "ATU1234", day), invoices, 7).State == EFacturaTaken.No
              && EFacturaRules.Classify(Listed("3004", "ATU123", day), invoices, null).State == EFacturaTaken.No
              && EFacturaRules.Classify(Listed("3005", "ATU123", day), invoices, 9).State == EFacturaTaken.No
              && EFacturaRules.Classify(Listed("3009", "ZZ1", day.AddDays(5)), invoices, 7) is { State: EFacturaTaken.Yes } linked && linked.Invoices.Single().Id == 4,
            "e-Factura taken check: same number and date is taken, same number with another date is maybe (to check), another number or another supplier is not taken, a tie to the message wins over everything");
        check(EFacturaRules.SupplierIdByCif([new Supplier(5, "F", "RO 9178894")], "9178894") == 5 && EFacturaRules.SupplierIdByCif([new Supplier(5, "F", "9178894")], "1234") is null, "e-Factura taken check: the issuer is the supplier with the same tax id (RO and spaces ignored)");

        // Reading of the list.
        var list = EFacturaRules.ParseList(Sample);
        check(list.Count == 2 && list[0].Id == "3002" && list[0].CreatedAt == new DateTime(2023, 12, 16, 11, 15, 0) && list[0].IssuerCif == "7000000000" && list[0].BuyerCif == "9178894"
            && list[0].UploadId == "5001234999" && list[1].Type == "FACTURA PRIMITA", "e-Factura: the list is read (date, type, issuer, buyer, upload id, download id), newest first");
        check(EFacturaRules.ParseList("""{"mesaje":[]}""").Count == 0 && EFacturaRules.ParseList("{}").Count == 0, "e-Factura: no message is an empty list, not an error");
        var refused = false;
        try { EFacturaRules.ParseList("""{"eroare":"Nu aveti drept","titlu":"x"}"""); } catch (AnafException exception) { refused = exception.Message.Contains("Nu aveti drept"); }
        check(refused, "e-Factura: an error of ANAF in the answer becomes a clear message");
        var csv = EFacturaRules.ToCsv(new EFacturaList([new EFacturaMessage("1", "FACTURA PRIMITA", new DateTime(2026, 12, 9, 8, 5, 0), "1", "2", "3", "=cmd;\"x\"", "9", "Firma SRL", 12.5m, "RON")], "9178894", 3, "P"));
        check(csv.StartsWith("﻿Data;Tip;") && csv.Contains("09.12.2026 08:05;FACTURA PRIMITA;1;Firma SRL;12.50;RON;3;1;\"'=cmd;\"\"x\"\"\""), "e-Factura: the CSV has a header, the dates as dd.mm.yyyy, quotes doubled and a formula neutralised");

        var xml = "<Invoice xmlns:cac=\"urn:cac\" xmlns:cbc=\"urn:cbc\"><cbc:ID>ATU123</cbc:ID><cbc:IssueDate>2026-12-09</cbc:IssueDate><cac:AccountingSupplierParty><cac:Party><cac:PartyName><cbc:Name>Nume Comercial</cbc:Name></cac:PartyName><cac:PartyLegalEntity><cbc:RegistrationName>FURNIZOR TEST SRL</cbc:RegistrationName></cac:PartyLegalEntity></cac:Party></cac:AccountingSupplierParty><cac:LegalMonetaryTotal><cbc:TaxInclusiveAmount currencyID=\"RON\">1100.00</cbc:TaxInclusiveAmount><cbc:PayableAmount currencyID=\"RON\">1234.56</cbc:PayableAmount></cac:LegalMonetaryTotal></Invoice>";
        using (var zipStream = new MemoryStream())
        {
            using (var archive = new System.IO.Compression.ZipArchive(zipStream, System.IO.Compression.ZipArchiveMode.Create, true))
            {
                using (var writer = new StreamWriter(archive.CreateEntry("3001.xml").Open())) writer.Write(xml);
                using (var writer = new StreamWriter(archive.CreateEntry("semnatura_3001.xml").Open())) writer.Write("<Signature/>");
            }
            check(EFacturaRules.ReadSupplierName(zipStream.ToArray()) == "FURNIZOR TEST SRL" && EFacturaRules.ReadSupplierName([1, 2, 3]) == "" && EFacturaRules.ReadSummary(zipStream.ToArray()) is ("FURNIZOR TEST SRL", 1100.00m, "RON", "ATU123", { Year: 2026, Month: 12, Day: 9 }), "e-Factura: the total (tax inclusive amount) and currency are read too; the issuer name is the RegistrationName of the supplier in the invoice XML (signature ignored), empty for a ZIP that cannot be read");
        }
        check(EFacturaRules.DefaultDays == 2, "e-Factura: the form opens on the last 2 days");

        // The window of the check: both sides, the choices (Total only when the number differs), view only until "Verifica".
        {
            var invoiceXml = Encoding.UTF8.GetBytes(xml.Replace("<Invoice ", "<Invoice xmlns=\"urn:x\" ").Replace("urn:x\" xmlns:cac", "urn:x\" xmlns:cac"));
            var message = new EFacturaMessage("3001", "FACTURA PRIMITA", null, "11160619", "1", "5001", "", "r", "FURNIZOR TEST SRL", 1100m, "RON", "ATU123", new DateOnly(2026, 12, 9));
            var stored = Taken(1, 7, "123", new DateOnly(2026, 12, 7));
            using var context = new BunitContext();
            context.JSInterop.Mode = JSRuntimeMode.Loose;
            context.Services.AddLogging();
            context.Services.AddSingleton<IAccessControl>(new KeyAccessControl("t", "facturi.add"));
            context.Services.AddSupplierFakes();
            var cut = context.Render<EFacturaCheckDialog>(parameters => parameters.Add(p => p.Message, message).Add(p => p.Match, new EFacturaMatch(EFacturaTaken.Maybe, [stored])).Add(p => p.Xml, invoiceXml));
            check(cut.Markup.Contains("În sistem") && cut.Markup.Contains("În e-Factura") && cut.Markup.Contains("ATU123") && cut.Find("#efc-same") is not null && cut.Find("#efc-partial") is not null && cut.Find("#efc-total") is not null
                  && cut.Markup.Contains("efc-diff"), "e-Factura taken check window: both sides are shown, the date that differs is marked, and the three choices are there (same, partial, total)");
            var exact = context.Render<EFacturaCheckDialog>(parameters => parameters.Add(p => p.Message, message).Add(p => p.Match, new EFacturaMatch(EFacturaTaken.Maybe, [Taken(2, 7, "ATU123", new DateOnly(2026, 12, 7))])).Add(p => p.Xml, invoiceXml));
            check(exact.FindAll("#efc-total").Count == 0 && exact.FindAll("#efc-same").Count == 1, "e-Factura taken check window: with the same number the whole invoice cannot be taken as a new one");
            var view = context.Render<EFacturaCheckDialog>(parameters => parameters.Add(p => p.Message, message).Add(p => p.Match, new EFacturaMatch(EFacturaTaken.Yes, [stored])).Add(p => p.Xml, invoiceXml).Add(p => p.ViewOnly, true));
            var onlyView = view.FindAll("#efc-same").Count == 0 && view.FindAll("#efc-verify").Count == 1;
            view.Find("#efc-verify").Click();
            check(onlyView && view.FindAll("#efc-same").Count == 1, "e-Factura taken check window: an invoice found as taken opens for viewing only, and Verifica opens the choices");
        }

        // Service with a stand-in for ANAF.
        check(CompanySettingsRules.NormalizeCui(" RO 9178894 ") == "9178894" && CompanySettingsRules.NormalizeCui("1") is null && CompanySettingsRules.NormalizeCui("12a45") is null && CompanySettingsRules.NormalizeCui("12345678901") is null, "Date firma: the CUI of the firm is 2-10 digits, a leading RO and spaces are dropped");
        var store = new FakeCompany("9178894");
        var lastFolder = Path.Combine(Path.GetTempPath(), "efactura-check-" + Guid.NewGuid().ToString("N"));
        var lastPath = Path.Combine(lastFolder, "efactura-last.json");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Anaf:LastListPath"] = lastPath }).Build();
        var handler = new Capture();
        {
            var service = new AnafEFacturaService(new FakeAuth("TOKEN-VALUE", AnafAuthRules.Production), store, configuration, new Factory(handler), new KeyAccessControl("t", "setari-anaf.edit"), NullLogger<AnafEFacturaService>.Instance);
            var result = await service.ListAsync(null, 3, "P");
            var sent = handler.Requests.First();
            check(result.Messages.Count == 2 && result.Cif == "9178894" && sent.Method == HttpMethod.Get && sent.RequestUri!.AbsoluteUri == "https://api.anaf.ro/prod/FCTEL/rest/listaMesajeFactura?zile=3&cif=9178894&filtru=P"
                && sent.Headers.Authorization is { Scheme: "Bearer", Parameter: "TOKEN-VALUE" }, "e-Factura: the list is asked with GET, the right address and the token as a Bearer header");
            var kept = await service.GetLastListAsync();
            check(kept is not null && kept.List.Messages.Count == 2 && kept.List.Days == 3 && kept.List.Messages[0].Id == "3002" && kept.List.Messages[0].CreatedAt == new DateTime(2023, 12, 16, 11, 15, 0), "e-Factura: the last list read is kept and comes back as it was (messages, days, date) without asking ANAF");
            check(await service.GetCompanyCifAsync() == "9178894", "e-Factura: the CUI comes from Setari -> Date firma, not from the form");

            handler.Status = 401; handler.Body = Encoding.UTF8.GetBytes("{}");
            var unauthorized = "";
            try { await service.ListAsync("9178894", 5, "P"); } catch (AnafException exception) { unauthorized = exception.Message; }
            check(unauthorized.Contains("401") && unauthorized.Contains("Autentifică-te"), "e-Factura: a refused token says to sign in again");

            handler.Status = 200; handler.DownloadBody = null; handler.Body = [(byte)'P', (byte)'K', 3, 4];
            var download = await service.DownloadAsync("3002");
            check(download.FileName == "efactura-3002.zip" && download.Content.Length == 4, "e-Factura: one message is downloaded as the ZIP of ANAF with its own file name");
            handler.Body = Encoding.UTF8.GetBytes("""{"eroare":"Id invalid"}""");
            var failed = "";
            // A list asked again within 5 minutes is the saved one (no call); the list calls of the day are counted on disk.
            var listCalls = handler.Requests.Count(item => item.RequestUri!.AbsoluteUri.Contains("listaMesajeFactura"));
            var again2 = await service.ListAsync(null, 3, "P");
            check(again2.Messages.Count == 2 && handler.Requests.Count(item => item.RequestUri!.AbsoluteUri.Contains("listaMesajeFactura")) == listCalls, "e-Factura: the same list asked again within 5 minutes is the saved one, ANAF is not asked");
            var callsBefore = handler.Requests.Count;
            var again = await service.DownloadAsync("3002");
            check(again.Content.Length == 4 && handler.Requests.Count == callsBefore, "e-Factura: a message already downloaded is not asked from ANAF again (ANAF allows 10 downloads of the same message per day)");
            try { await service.DownloadAsync("3003"); } catch (AnafException exception) { failed = exception.Message; }
            check(failed.Contains("Id invalid"), "e-Factura: a JSON error in place of the ZIP becomes a message");
            // The internal threshold: a message is asked from ANAF at most 5 times a day, then no call is made.
            handler.Status = 200; handler.DownloadBody = Encoding.UTF8.GetBytes("{\"eroare\":\"x\"}");
            var guarded = 0;
            for (var attempt = 0; attempt < 8; attempt++)
            {
                try { await service.DownloadAsync("3555"); } catch (AnafException) { guarded++; }
            }
            check(handler.Requests.Count(item => item.RequestUri!.AbsoluteUri.EndsWith("id=3555")) <= 1 && guarded == 8, "e-Factura: a message ANAF refuses is asked once and then not again the same day");
            handler.DownloadBody = null;
            var callsToRefused = handler.Requests.Count;
            var refusedAgain = "";
            try { await service.DownloadAsync("3003"); } catch (AnafException exception) { refusedAgain = exception.Message; }
            check(handler.Requests.Count == callsToRefused && refusedAgain.Contains("refuzat deja azi"), "e-Factura: a message ANAF refused today is not asked again today");
            handler.Status = 200; handler.Body = Encoding.UTF8.GetBytes("{\"mesaje\":[{\"data_creare\":\"202612090900\",\"cif\":\"9178894\",\"detalii\":\"Eroare cif_emitent=7000000001\",\"tip\":\"ERORI FACTURA\",\"id\":\"3998\"},{\"data_creare\":\"202612090901\",\"cif\":\"9178894\",\"detalii\":\"Factura cif_emitent=7000000002\",\"tip\":\"FACTURA PRIMITA\",\"id\":\"3997\"}]}");
            handler.Requests.Clear();
            await service.ListAsync(null, 2, "");
            check(!handler.Requests.Any(item => item.RequestUri!.AbsoluteUri.EndsWith("id=3998")) && handler.Requests.Any(item => item.RequestUri!.AbsoluteUri.EndsWith("id=3997")), "e-Factura: only invoices are downloaded to read the name (an error message is not), so downloads stay few");
            handler.Body = [(byte)'P', (byte)'K', 3, 4];
            var before = handler.Requests.Count;
            var badId = false;
            try { await service.DownloadAsync("../x"); } catch (AnafException) { badId = true; }
            check(badId && handler.Requests.Count == before, "e-Factura: an id that is not digits is refused without calling ANAF");

            var test = new AnafEFacturaService(new FakeAuth("T", AnafAuthRules.Test), store, configuration, new Factory(handler), new KeyAccessControl("t", "setari-anaf.edit"), NullLogger<AnafEFacturaService>.Instance);
            handler.Body = Encoding.UTF8.GetBytes(Sample);
            await test.ListAsync("9178894", 1, "");
            check(handler.Requests.Any(item => item.RequestUri!.AbsoluteUri.StartsWith("https://api.anaf.ro/test/FCTEL/rest/listaMesajeFactura?zile=1&cif=9178894")), "e-Factura: the test environment calls the test address");

            var denied = new AnafEFacturaService(new FakeAuth("T", AnafAuthRules.Production), store, configuration, new Factory(handler), new KeyAccessControl("t"), NullLogger<AnafEFacturaService>.Instance);
            var refusedAccess = false;
            try { await denied.ListAsync("9178894", 3, "P"); } catch (AccessDeniedException) { refusedAccess = true; }
            check(refusedAccess, "e-Factura: a user without the ANAF settings permission cannot list or download");
        }
        {
            var noCui = new AnafEFacturaService(new FakeAuth("T", AnafAuthRules.Production), new FakeCompany(""), configuration, new Factory(handler), new KeyAccessControl("t", "setari-anaf.edit"), NullLogger<AnafEFacturaService>.Instance);
            var said = "";
            try { await noCui.ListAsync(null, 3, "P"); } catch (AnafException exception) { said = exception.Message; }
            check(said.Contains("Date firmă"), "e-Factura: without a CUI saved in Date firma the list asks to fill it in");
        }
        if (Directory.Exists(lastFolder)) Directory.Delete(lastFolder, true);
    }
}
