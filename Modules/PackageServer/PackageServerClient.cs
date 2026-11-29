using System.Net;
using System.Net.Http.Json;
using BlazorStoc.Services;

namespace BlazorStoc.Modules.PackageServer;

/// <summary>A package on the server, as the list of the server describes it.</summary>
public sealed record ServerPackage(string Name, long Size, DateTime ModifiedUtc, string Sha256);

// The calls of the application to the package server: list, download, send, delete. The address, the port and the token come from the saved settings; every failure is said in words
// the administrator can act on (the server does not answer, the token is refused, the token is not enough).
public sealed class PackageServerClient(IPackageServerSettingsStore store)
{
    public const string TokenHeader = "X-Package-Token";
    public const string UpdateFolder = "update", ProposalsFolder = "proposals", BugsFolder = "bugs";
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(20);

    public async Task<PackageServerSettings> RequireAsync(CancellationToken cancellationToken = default)
    {
        var settings = await store.GetAsync(cancellationToken).ConfigureAwait(false);
        if (!settings.IsConfigured) throw new PackageServerOperationException("Serverul de pachete nu este configurat: completează adresa, portul și tokenul în Setări → Dezvoltare → Server de pachete.");
        return settings;
    }

    private static HttpRequestMessage Request(PackageServerSettings settings, HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, new Uri(settings.BaseUri, path));
        request.Headers.Add(TokenHeader, settings.Token);
        return request;
    }

    private static PackageServerOperationException Failure(PackageServerSettings settings, HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized => new("Serverul de pachete nu acceptă tokenul. Verifică tokenul din setări."),
        HttpStatusCode.Forbidden => new("Tokenul nu are dreptul la această operație pe server (pentru pachetele de actualizare trebuie tokenul de dezvoltator)."),
        HttpStatusCode.NotFound => new("Serverul nu are acest director sau fișier."),
        HttpStatusCode.RequestEntityTooLarge => new("Serverul refuză pachetul: este prea mare."),
        HttpStatusCode.BadRequest => new("Serverul refuză numele sau conținutul pachetului."),
        _ => new($"Serverul de pachete a răspuns cu eroarea {(int)status}.")
    };

    private static PackageServerOperationException Unreachable(PackageServerSettings settings) =>
        new($"Serverul de pachete nu răspunde la {settings.Address}:{settings.Port}. Verifică adresa, portul, rețeaua sau VPN-ul și că serverul pornește.");

    private async Task<HttpResponseMessage> SendAsync(PackageServerSettings settings, HttpRequestMessage request, HttpCompletionOption completion, TimeSpan? timeout, CancellationToken cancellationToken)
    {
        using var limit = timeout is null ? null : CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit?.CancelAfter(timeout!.Value);
        try { return await Http.SendAsync(request, completion, limit?.Token ?? cancellationToken).ConfigureAwait(false); }
        catch (Exception exception) when (exception is HttpRequestException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)) { throw Unreachable(settings); }
    }

    /// <summary>The answer of the server to a test: it answers, the token is accepted, and how many update packages it holds.</summary>
    public async Task<string> TestAsync(CancellationToken cancellationToken = default)
    {
        var settings = await RequireAsync(cancellationToken).ConfigureAwait(false);
        using (var health = await SendAsync(settings, new HttpRequestMessage(HttpMethod.Get, new Uri(settings.BaseUri, "health")), HttpCompletionOption.ResponseHeadersRead, CallTimeout, cancellationToken).ConfigureAwait(false))
            if (!health.IsSuccessStatusCode) throw Failure(settings, health.StatusCode);
        var updates = await ListAsync(UpdateFolder, cancellationToken).ConfigureAwait(false);
        return $"Serverul răspunde la {settings.Address}:{settings.Port}, tokenul este acceptat; în „update” sunt {updates.Count(item => item.Name.EndsWith(".bsu", StringComparison.OrdinalIgnoreCase))} pachete.";
    }

    public async Task<IReadOnlyList<ServerPackage>> ListAsync(string folder, CancellationToken cancellationToken = default)
    {
        var settings = await RequireAsync(cancellationToken).ConfigureAwait(false);
        using var response = await SendAsync(settings, Request(settings, HttpMethod.Get, folder + "/"), HttpCompletionOption.ResponseHeadersRead, CallTimeout, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) throw Failure(settings, response.StatusCode);
        var items = await response.Content.ReadFromJsonAsync<List<ListItem>>(cancellationToken).ConfigureAwait(false) ?? [];
        return [.. items.Select(item => new ServerPackage(item.Name, item.Size, item.ModifiedUtc, item.Sha256))];
    }

    public async Task PutAsync(string folder, string name, byte[] content, CancellationToken cancellationToken = default)
    {
        var settings = await RequireAsync(cancellationToken).ConfigureAwait(false);
        using var request = Request(settings, HttpMethod.Put, $"{folder}/{Uri.EscapeDataString(name)}");
        request.Content = new ByteArrayContent(content);
        using var response = await SendAsync(settings, request, HttpCompletionOption.ResponseHeadersRead, TimeSpan.FromMinutes(5), cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) throw Failure(settings, response.StatusCode);
    }

    /// <summary>Deletes a package; a package the server does not have is not an error (the aim, that it is not there, is reached).</summary>
    public async Task DeleteAsync(string folder, string name, CancellationToken cancellationToken = default)
    {
        var settings = await RequireAsync(cancellationToken).ConfigureAwait(false);
        using var response = await SendAsync(settings, Request(settings, HttpMethod.Delete, $"{folder}/{Uri.EscapeDataString(name)}"), HttpCompletionOption.ResponseHeadersRead, CallTimeout, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.NotFound) throw Failure(settings, response.StatusCode);
    }

    /// <summary>The content of a package as a stream (the caller disposes it); long downloads are not cut by a time limit.</summary>
    public async Task<Stream> OpenReadAsync(string folder, string name, CancellationToken cancellationToken = default)
    {
        var settings = await RequireAsync(cancellationToken).ConfigureAwait(false);
        var response = await SendAsync(settings, Request(settings, HttpMethod.Get, $"{folder}/{Uri.EscapeDataString(name)}"), HttpCompletionOption.ResponseHeadersRead, null, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var status = response.StatusCode;
            response.Dispose();
            throw Failure(settings, status);
        }
        return new ResponseStream(response, await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false));
    }

    public async Task<byte[]> ReadAllAsync(string folder, string name, CancellationToken cancellationToken = default)
    {
        await using var stream = await OpenReadAsync(folder, name, cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        return buffer.ToArray();
    }

    private sealed record ListItem(string Name, long Size, DateTime ModifiedUtc, string Sha256);

    // The stream of the answer, with the answer disposed together with it.
    private sealed class ResponseStream(HttpResponseMessage response, Stream inner) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => inner.ReadAsync(buffer, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) { inner.Dispose(); response.Dispose(); } base.Dispose(disposing); }
    }
}
