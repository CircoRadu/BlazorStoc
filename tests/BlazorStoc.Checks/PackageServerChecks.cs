using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using BlazorStoc.PackageServer;

namespace BlazorStoc.Checks;

// The package server (tools/BlazorStoc.PackageServer): the three levels of access, writing and renewing a package, deleting it, the name and size limits and the listing with SHA-256.
// The server runs inside the check, on a free port and a temporary folder.
public static class PackageServerChecks
{
    private const string Read = "read-token-0123456789", Write = "write-token-0123456789", Admin = "admin-token-0123456789";

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static HttpRequestMessage Request(HttpMethod method, string url, string? token, byte[]? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (token is not null) request.Headers.Add(PackageServerHost.TokenHeader, token);
        if (body is not null) request.Content = new ByteArrayContent(body);
        return request;
    }

    public static async Task RunAsync(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "bsu-server-" + Guid.NewGuid().ToString("N"), "BlazorStoc");
        var port = FreePort();
        var options = new PackageServerOptions(root, Read, Write, Admin, "127.0.0.1", port, MaxUpdateBytes: 5000, MaxReportBytes: 1000);
        var app = PackageServerHost.Build(options);
        await app.StartAsync();
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
            async Task<HttpStatusCode> Status(HttpMethod method, string url, string? token, byte[]? body = null)
            {
                using var response = await http.SendAsync(Request(method, url, token, body));
                return response.StatusCode;
            }

            check(Directory.Exists(Path.Combine(root, "update")) && Directory.Exists(Path.Combine(root, "proposals")) && Directory.Exists(Path.Combine(root, "bugs")), "Package server: the folders update, proposals and bugs are created");
            check(await Status(HttpMethod.Get, "/health", null) == HttpStatusCode.OK
                && await Status(HttpMethod.Get, "/proposals/", null) == HttpStatusCode.Unauthorized && await Status(HttpMethod.Get, "/proposals/", "wrong-token-0123456789") == HttpStatusCode.Unauthorized
                && await Status(HttpMethod.Get, "/proposals/", Read) == HttpStatusCode.OK && await Status(HttpMethod.Get, "/other/", Admin) == HttpStatusCode.NotFound,
                "Package server: health answers without a token; the lists need a valid token; an unknown folder is not found");

            // StampIT: the client of the application sends no token; the listing is HTML with links, a stamp is uploaded without a token, the installer and a delete need the Admin token.
            var stampId = new string('a', 32);
            var png = new byte[] { 137, 80, 78, 71, 1, 2, 3 };
            check(await Status(HttpMethod.Get, "/StampIT/stamps/", null) == HttpStatusCode.OK && await Status(HttpMethod.Get, "/StampIT/versions/", null) == HttpStatusCode.OK && await Status(HttpMethod.Get, "/StampIT/other/", null) == HttpStatusCode.NotFound
                && await Status(HttpMethod.Put, $"/StampIT/stamps/{stampId}.png", null, png) == HttpStatusCode.OK && await Status(HttpMethod.Put, $"/StampIT/stamps/{stampId}.json", null, "{}"u8.ToArray()) == HttpStatusCode.OK
                && await Status(HttpMethod.Put, "/StampIT/stamps/notastamp.png", null, png) == HttpStatusCode.Unauthorized && await Status(HttpMethod.Put, "/StampIT/versions/version.txt", null, "1.2.0"u8.ToArray()) == HttpStatusCode.OK
                && await Status(HttpMethod.Put, "/StampIT/versions/StampIt-Setup-1.2.0.exe", null, png) == HttpStatusCode.OK && await Status(HttpMethod.Put, "/StampIT/versions/other.bin", null, png) == HttpStatusCode.Unauthorized
                && await Status(HttpMethod.Put, "/StampIT/versions/other.bin", Read, png) == HttpStatusCode.Forbidden && await Status(HttpMethod.Put, "/StampIT/versions/other.bin", Admin, png) == HttpStatusCode.OK
                && Directory.Exists(Path.Combine(root, "update", "StampIT", "versions")) && Directory.Exists(Path.Combine(root, "update", "StampIT", "stamps")),
                "StampIT: the folders versions and stamps are served without a token; a stamp is uploaded without a token, version.txt and the installer are uploaded without a token too, any other file only with the Admin token");
            var listing = await http.GetStringAsync("/StampIT/stamps/");
            check(listing.Contains($"href=\"{stampId}.json\"") && listing.Contains($"href=\"{stampId}.png\"") && await http.GetStringAsync("/StampIT/versions/version.txt") == "1.2.0" && (await http.GetByteArrayAsync($"/StampIT/stamps/{stampId}.png")).SequenceEqual(png),
                "StampIT: the listing of the stamps has the links the client reads and the files download back unchanged");
            check(await Status(HttpMethod.Delete, $"/StampIT/stamps/{stampId}.png", null) == HttpStatusCode.Unauthorized && await Status(HttpMethod.Delete, $"/StampIT/stamps/{stampId}.png", Write) == HttpStatusCode.Forbidden
                && await Status(HttpMethod.Delete, $"/StampIT/stamps/{stampId}.png", Admin) == HttpStatusCode.NoContent && await Status(HttpMethod.Get, $"/StampIT/stamps/{stampId}.png", null) == HttpStatusCode.NotFound
                && await Status(HttpMethod.Put, $"/StampIT/stamps/{new string('b', 32)}.png", null, new byte[(5 << 20) + 1]) == HttpStatusCode.RequestEntityTooLarge,
                "StampIT: deleting needs the Admin token and a stamp above 5 MB is refused");

            var zip = new byte[] { 80, 75, 3, 4, 1, 2, 3, 4 };
            check(await Status(HttpMethod.Put, "/proposals/ESP_PROP-0001.zip", Read, zip) == HttpStatusCode.Forbidden
                && await Status(HttpMethod.Put, "/proposals/ESP_PROP-0001.zip", Write, zip) == HttpStatusCode.OK
                && await Status(HttpMethod.Put, "/update/BlazorStoc-0.6.30.bsu", Write, zip) == HttpStatusCode.Forbidden
                && await Status(HttpMethod.Put, "/update/BlazorStoc-0.6.30.bsu", Admin, zip) == HttpStatusCode.OK,
                "Package server: the Read token cannot write; the Write token writes proposals and bugs but not updates; the Admin token writes updates");

            var listed = await (await http.SendAsync(Request(HttpMethod.Get, "/proposals/", Read))).Content.ReadFromJsonAsync<List<PackageListItem>>();
            check(listed is { Count: 1 } && listed[0].Name == "ESP_PROP-0001.zip" && listed[0].Size == zip.Length && listed[0].Sha256 == Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant(),
                "Package server: the list gives name, size and SHA-256 of each package");
            var downloaded = await (await http.SendAsync(Request(HttpMethod.Get, "/proposals/ESP_PROP-0001.zip", Read))).Content.ReadAsByteArrayAsync();
            check(downloaded.SequenceEqual(zip), "Package server: a package is downloaded as it was sent");

            var renewed = new byte[] { 80, 75, 3, 4, 9, 9, 9 };
            await Status(HttpMethod.Put, "/proposals/ESP_PROP-0001.zip", Write, renewed);
            var afterRenew = await (await http.SendAsync(Request(HttpMethod.Get, "/proposals/", Read))).Content.ReadFromJsonAsync<List<PackageListItem>>();
            check(afterRenew is { Count: 1 } && afterRenew[0].Size == renewed.Length && afterRenew[0].Sha256 == Convert.ToHexString(SHA256.HashData(renewed)).ToLowerInvariant()
                && Directory.GetFiles(Path.Combine(root, "proposals")).Length == 1, "Package server: sending a package again renews it (new content and SHA-256, no leftover file)");

            check(await Status(HttpMethod.Delete, "/proposals/ESP_PROP-0001.zip", Read) == HttpStatusCode.Forbidden
                && await Status(HttpMethod.Delete, "/proposals/ESP_PROP-0001.zip", Write) == HttpStatusCode.NoContent
                && await Status(HttpMethod.Delete, "/proposals/ESP_PROP-0001.zip", Write) == HttpStatusCode.NotFound
                && await Status(HttpMethod.Delete, "/update/BlazorStoc-0.6.30.bsu", Write) == HttpStatusCode.Forbidden
                && await Status(HttpMethod.Delete, "/update/BlazorStoc-0.6.30.bsu", Admin) == HttpStatusCode.NoContent,
                "Package server: deleting needs the right token for the folder; a missing package is not found");

            check(await Status(HttpMethod.Put, "/bugs/program.exe", Write, zip) == HttpStatusCode.BadRequest
                && await Status(HttpMethod.Put, "/bugs/.hidden.zip", Write, zip) == HttpStatusCode.BadRequest
                && await Status(HttpMethod.Put, "/bugs/ESP_BUG-0001.zip", Write, []) == HttpStatusCode.BadRequest
                && await Status(HttpMethod.Put, "/bugs/ESP_BUG-0002.zip", Write, new byte[2000]) == HttpStatusCode.RequestEntityTooLarge
                && Directory.GetFiles(Path.Combine(root, "bugs")).Length == 0,
                "Package server: a wrong extension, a hidden name, an empty file and a file over the limit are refused and leave nothing behind");
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
            try { Directory.Delete(Path.GetDirectoryName(root)!, recursive: true); } catch (IOException) { }
        }
    }
}
