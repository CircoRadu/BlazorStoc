using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.Features;

namespace BlazorStoc.PackageServer;

/// <summary>
/// Settings of the server. Root holds the folders update, proposals and bugs. Three tokens, each a level of access: Read (the applications list and download), Write (the applications
/// send and delete the packages of proposals and bug reports), Admin (everything, also the update packages: the development machine).
/// </summary>
public sealed record PackageServerOptions(string Root, string ReadToken, string WriteToken, string AdminToken, string BindAddress = "0.0.0.0", int Port = 8099,
    long MaxUpdateBytes = 1L << 30, long MaxReportBytes = 100L << 20, string? LogFile = null);

public enum PackageAccess { None = 0, Read = 1, Write = 2, Admin = 3 }

public sealed record PackageListItem(string Name, long Size, DateTime ModifiedUtc, string Sha256);

// The StampIT area (the application ESPStamp): GET /StampIT/versions/ and /StampIT/stamps/ list the files as HTML links (the client reads the hrefs) and GET /StampIT/<area>/<name> downloads,
// with no token (the client sends none; the network is the local one). PUT is open too (decision of the user, 03.12.2026): a stamp (<32 hex>.png or .json, at most 5 MB) because the application uploads from its library, and in versions version.txt and an
// installer (.exe, as large as an update package) so a new version can be published; a delete needs the Admin token. The folders are <Root>\update\StampIT\versions and \stamps and keep their files.
// The package server: GET /<folder>/ (list as JSON), GET /<folder>/<name>, PUT /<folder>/<name>, DELETE /<folder>/<name>, GET /health. The token goes in the header X-Package-Token.
// update takes .bsu and .json (the description next to a package), proposals and bugs take .zip. Anyone with a token may read; the packages of proposals and bugs are written and deleted
// with the Write token; the update folder only with the Admin token. HTTP in the local network / VPN: the integrity of an update package is the signature it carries, the other packages
// are protected by the token and the network.
public static class PackageServerHost
{
    public const string TokenHeader = "X-Package-Token";
    public static readonly IReadOnlyList<string> Folders = ["update", "proposals", "bugs"];
    public static readonly IReadOnlyList<string> StampAreas = ["versions", "stamps"];
    public const long MaxStampBytes = 5L << 20;

    private static readonly Regex NamePattern = new(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,150}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex StampNamePattern = new(@"^[0-9a-fA-F]{32}\.(png|json)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly object LogGate = new();

    private static string ContentTypeOf(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".png" => "image/png", ".json" => "application/json", ".txt" => "text/plain; charset=utf-8", _ => "application/octet-stream"
    };

    private static IReadOnlyList<string> AllowedExtensions(string folder) => folder == "update" ? [".bsu", ".json"] : [".zip"];

    public static WebApplication Build(PackageServerOptions options, string[]? args = null)
    {
        foreach (var folder in Folders) Directory.CreateDirectory(Path.Combine(options.Root, folder));
        foreach (var area in StampAreas) Directory.CreateDirectory(Path.Combine(options.Root, "update", "StampIT", area));
        var builder = WebApplication.CreateBuilder(args ?? []);
        builder.WebHost.UseUrls($"http://{options.BindAddress}:{options.Port}");
        builder.Logging.ClearProviders();
        builder.Logging.AddSimpleConsole();
        var app = builder.Build();
        var hashes = new ConcurrentDictionary<string, (long Size, DateTime Modified, string Sha)>(StringComparer.OrdinalIgnoreCase);

        void Log(string text)
        {
            if (options.LogFile is null) return;
            try { lock (LogGate) File.AppendAllText(options.LogFile, $"{DateTime.Now:dd.MM.yyyy HH:mm:ss} {text}{Environment.NewLine}"); }
            catch (IOException) { }
        }

        PackageAccess AccessOf(HttpContext context)
        {
            var given = context.Request.Headers[TokenHeader].ToString();
            if (given.Length == 0) return PackageAccess.None;
            if (Same(given, options.AdminToken)) return PackageAccess.Admin;
            if (Same(given, options.WriteToken)) return PackageAccess.Write;
            if (Same(given, options.ReadToken)) return PackageAccess.Read;
            return PackageAccess.None;
        }

        // The answer to a refused call: 401 without a valid token, 403 with a token that is not enough.
        IResult? Refuse(HttpContext context, PackageAccess needed, string folder, string? name = null)
        {
            if (!Folders.Contains(folder)) return Results.NotFound();
            var access = AccessOf(context);
            if (access == PackageAccess.None) return Results.Unauthorized();
            if (access < needed) return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (name is not null)
            {
                if (!NamePattern.IsMatch(name) || !AllowedExtensions(folder).Contains(Path.GetExtension(name).ToLowerInvariant())) return Results.BadRequest(new { error = "Nume de fișier nevalid pentru acest director." });
            }
            return null;
        }

        PackageAccess Needed(string folder, bool write) => !write ? PackageAccess.Read : folder == "update" ? PackageAccess.Admin : PackageAccess.Write;

        string PathOf(string folder, string name) => Path.Combine(options.Root, folder, name);

        string Sha(string path)
        {
            var info = new FileInfo(path);
            if (hashes.TryGetValue(path, out var known) && known.Size == info.Length && known.Modified == info.LastWriteTimeUtc) return known.Sha;
            using var stream = File.OpenRead(path);
            var sha = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            hashes[path] = (info.Length, info.LastWriteTimeUtc, sha);
            return sha;
        }

        // ---- StampIT ----
        string StampDirectory(string area) => Path.Combine(options.Root, "update", "StampIT", area);

        app.MapGet("/StampIT/{area}/", (string area) =>
        {
            if (!StampAreas.Contains(area)) return Results.NotFound();
            var links = new DirectoryInfo(StampDirectory(area)).EnumerateFiles().Where(file => NamePattern.IsMatch(file.Name))
                .OrderBy(file => file.Name, StringComparer.OrdinalIgnoreCase)
                .Select(file => $"<li><a href=\"{Uri.EscapeDataString(file.Name)}\">{System.Net.WebUtility.HtmlEncode(file.Name)}</a></li>");
            return Results.Content($"<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>StampIT/{area}</title></head><body><h1>StampIT/{area}</h1><ul>{string.Concat(links)}</ul></body></html>", "text/html; charset=utf-8");
        });

        app.MapGet("/StampIT/{area}/{name}", (string area, string name) =>
        {
            if (!StampAreas.Contains(area) || !NamePattern.IsMatch(name)) return Results.NotFound();
            var path = Path.Combine(StampDirectory(area), name);
            return File.Exists(path) ? Results.File(path, ContentTypeOf(name), enableRangeProcessing: true) : Results.NotFound();
        });

        app.MapPut("/StampIT/{area}/{name}", async (string area, string name, HttpContext context, CancellationToken cancellationToken) =>
        {
            if (!StampAreas.Contains(area)) return Results.NotFound();
            var openStamp = area == "stamps" && StampNamePattern.IsMatch(name);
            var openVersion = area == "versions" && NamePattern.IsMatch(name) && (name.Equals("version.txt", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
            if (!openStamp && !openVersion)
            {
                // Any other file needs the Admin token.
                var access = AccessOf(context);
                if (access == PackageAccess.None) return Results.Unauthorized();
                if (access < PackageAccess.Admin) return Results.StatusCode(StatusCodes.Status403Forbidden);
                if (!NamePattern.IsMatch(name)) return Results.BadRequest(new { error = "Nume de fișier nevalid." });
            }
            var limit = openStamp ? MaxStampBytes : options.MaxUpdateBytes;
            if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature) feature.MaxRequestBodySize = limit;
            var path = Path.Combine(StampDirectory(area), name);
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            long total = 0;
            try
            {
                await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                {
                    var buffer = new byte[81920];
                    int read;
                    while ((read = await context.Request.Body.ReadAsync(buffer, cancellationToken)) > 0)
                    {
                        total += read;
                        if (total > limit) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                        await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    }
                }
                if (total == 0) return Results.BadRequest(new { error = "Fișierul este gol." });
                File.Move(temporary, path, overwrite: true);
            }
            catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge) { return Results.StatusCode(StatusCodes.Status413PayloadTooLarge); }
            finally { try { if (File.Exists(temporary)) File.Delete(temporary); } catch (IOException) { } }
            Log($"PUT StampIT/{area}/{name} ({total} B)");
            return Results.Ok(new { name, size = total });
        });

        app.MapDelete("/StampIT/{area}/{name}", (string area, string name, HttpContext context) =>
        {
            if (!StampAreas.Contains(area) || !NamePattern.IsMatch(name)) return Results.NotFound();
            var access = AccessOf(context);
            if (access == PackageAccess.None) return Results.Unauthorized();
            if (access < PackageAccess.Admin) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var path = Path.Combine(StampDirectory(area), name);
            if (!File.Exists(path)) return Results.NotFound();
            File.Delete(path);
            Log($"DELETE StampIT/{area}/{name}");
            return Results.NoContent();
        });

        app.MapGet("/health", () => Results.Ok(new { status = "ok", folders = Folders }));

        app.MapGet("/{folder}/", (string folder, HttpContext context) =>
        {
            if (Refuse(context, PackageAccess.Read, folder) is { } refused) return refused;
            var directory = Path.Combine(options.Root, folder);
            var items = new DirectoryInfo(directory).EnumerateFiles()
                .Where(file => NamePattern.IsMatch(file.Name) && AllowedExtensions(folder).Contains(file.Extension.ToLowerInvariant()))
                .OrderBy(file => file.Name, StringComparer.OrdinalIgnoreCase)
                .Select(file => new PackageListItem(file.Name, file.Length, file.LastWriteTimeUtc, Sha(file.FullName)))
                .ToList();
            return Results.Ok(items);
        });

        app.MapGet("/{folder}/{name}", (string folder, string name, HttpContext context) =>
        {
            if (Refuse(context, PackageAccess.Read, folder, name) is { } refused) return refused;
            var path = PathOf(folder, name);
            return File.Exists(path) ? Results.File(path, "application/octet-stream", name, enableRangeProcessing: true) : Results.NotFound();
        });

        app.MapPut("/{folder}/{name}", async (string folder, string name, HttpContext context, CancellationToken cancellationToken) =>
        {
            if (Refuse(context, Needed(folder, write: true), folder, name) is { } refused) return refused;
            var limit = folder == "update" ? options.MaxUpdateBytes : options.MaxReportBytes;
            if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature) feature.MaxRequestBodySize = limit;
            var path = PathOf(folder, name);
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            long total = 0;
            try
            {
                await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                {
                    var buffer = new byte[81920];
                    int read;
                    while ((read = await context.Request.Body.ReadAsync(buffer, cancellationToken)) > 0)
                    {
                        total += read;
                        if (total > limit) { return Results.StatusCode(StatusCodes.Status413PayloadTooLarge); }
                        await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    }
                }
                if (total == 0) return Results.BadRequest(new { error = "Fișierul este gol." });
                File.Move(temporary, path, overwrite: true);
            }
            catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge) { return Results.StatusCode(StatusCodes.Status413PayloadTooLarge); }
            finally { try { if (File.Exists(temporary)) File.Delete(temporary); } catch (IOException) { } }
            hashes.TryRemove(path, out _);
            Log($"PUT {folder}/{name} ({total} B)");
            return Results.Ok(new PackageListItem(name, total, File.GetLastWriteTimeUtc(path), Sha(path)));
        });

        app.MapDelete("/{folder}/{name}", (string folder, string name, HttpContext context) =>
        {
            if (Refuse(context, Needed(folder, write: true), folder, name) is { } refused) return refused;
            var path = PathOf(folder, name);
            if (!File.Exists(path)) return Results.NotFound();
            File.Delete(path);
            hashes.TryRemove(path, out _);
            Log($"DELETE {folder}/{name}");
            return Results.NoContent();
        });

        return app;
    }

    // Constant-time comparison of two tokens (an empty configured token never matches).
    private static bool Same(string given, string expected) =>
        expected.Length > 0 && CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(given)), SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
}
