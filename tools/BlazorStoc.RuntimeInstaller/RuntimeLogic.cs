using System.Diagnostics;
using System.Text.Json;

namespace BlazorStoc.RuntimeInstaller;

/// <summary>A runtime found on disk: "Microsoft.NETCore.App 10.0.16".</summary>
public sealed record InstalledRuntime(string Name, Version Version);

/// <summary>What the installer needs from Microsoft: the file name, where it is and its SHA-512.</summary>
public sealed record RuntimeFile(string Name, string Url, string Sha512, string Version);

public static class RuntimeLogic
{
    public const int Major = 10;
    public static readonly Version Minimum = new(10, 0, 16);
    const string ReleasesUrl = "https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json";

    public static string DotnetRoot
    {
        get
        {
            var fromEnvironment = Environment.GetEnvironmentVariable("DOTNET_ROOT");
            if (!string.IsNullOrWhiteSpace(fromEnvironment) && Directory.Exists(Path.Combine(fromEnvironment, "shared"))) return fromEnvironment;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet");
        }
    }

    /// <summary>The runtimes of the machine, read from the folders dotnet.exe itself lists (no dotnet.exe needed).</summary>
    public static IReadOnlyList<InstalledRuntime> Installed()
    {
        var list = new List<InstalledRuntime>();
        foreach (var name in new[] { "Microsoft.NETCore.App", "Microsoft.AspNetCore.App" })
        {
            var folder = Path.Combine(DotnetRoot, "shared", name);
            if (!Directory.Exists(folder)) continue;
            foreach (var directory in Directory.GetDirectories(folder))
                if (Version.TryParse(Path.GetFileName(directory).Split('-')[0], out var version)) list.Add(new InstalledRuntime(name, version));
        }
        return list.OrderBy(r => r.Name).ThenBy(r => r.Version).ToList();
    }

    public static bool Satisfied(IReadOnlyList<InstalledRuntime> installed) =>
        new[] { "Microsoft.NETCore.App", "Microsoft.AspNetCore.App" }.All(name => installed.Any(r => r.Name == name && r.Version.Major == Major && r.Version >= Minimum));

    public static string Describe(IReadOnlyList<InstalledRuntime> installed)
    {
        if (installed.Count == 0) return "Niciun runtime .NET gasit.";
        return string.Join(Environment.NewLine, installed.Select(r => $"{r.Name} {r.Version}"));
    }

    /// <summary>The newest 10.x release: the ASP.NET Core Runtime and the .NET Runtime installers for win-x64 (name, url, hash from Microsoft's release metadata).</summary>
    public static async Task<IReadOnlyList<RuntimeFile>> FindLatestAsync(HttpClient http, CancellationToken cancellationToken)
    {
        using var stream = await http.GetStreamAsync(ReleasesUrl, cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        foreach (var release in document.RootElement.GetProperty("releases").EnumerateArray())
        {
            var files = new List<RuntimeFile>();
            foreach (var (section, prefix) in new[] { ("aspnetcore-runtime", "aspnetcore-runtime-"), ("runtime", "dotnet-runtime-") })
            {
                if (!release.TryGetProperty(section, out var node) || node.ValueKind != JsonValueKind.Object || !node.TryGetProperty("files", out var fileList)) continue;
                var version = node.TryGetProperty("version", out var v) ? v.GetString() ?? "" : "";
                foreach (var file in fileList.EnumerateArray())
                {
                    var url = file.TryGetProperty("url", out var u) ? u.GetString() : null;
                    var hash = file.TryGetProperty("hash", out var h) ? h.GetString() : null;
                    if (url is null || hash is null) continue;
                    var name = Path.GetFileName(new Uri(url).AbsolutePath);
                    if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && name.EndsWith("-win-x64.exe", StringComparison.OrdinalIgnoreCase) && Version.TryParse(version.Split('-')[0], out _))
                        files.Add(new RuntimeFile(name, url, hash, version));
                }
            }
            if (files.Count == 2 && files.All(f => new Uri(f.Url).Host.EndsWith("microsoft.com", StringComparison.OrdinalIgnoreCase) || new Uri(f.Url).Host.EndsWith("dotnet.microsoft.com", StringComparison.OrdinalIgnoreCase)))
                return files;
        }
        throw new InvalidOperationException("Nu am gasit in lista Microsoft un release .NET 10 cu installere win-x64.");
    }

    public static async Task DownloadAsync(HttpClient http, RuntimeFile file, string folder, IProgress<string> log, CancellationToken cancellationToken)
    {
        var target = Path.Combine(folder, file.Name);
        log.Report($"Descarc {file.Name} ({file.Version}) ...");
        using (var response = await http.GetAsync(file.Url, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
        {
            response.EnsureSuccessStatusCode();
            await using var network = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using var disk = File.Create(target);
            await network.CopyToAsync(disk, cancellationToken);
        }
        using (var stream = File.OpenRead(target))
        {
            var actual = Convert.ToHexString(await System.Security.Cryptography.SHA512.HashDataAsync(stream, cancellationToken));
            if (!actual.Equals(file.Sha512, StringComparison.OrdinalIgnoreCase)) { File.Delete(target); throw new InvalidOperationException($"{file.Name}: SHA-512 diferit de cel publicat de Microsoft. Fisierul a fost sters si NU se ruleaza."); }
        }
        log.Report($"{file.Name}: SHA-512 corect.");
        var signature = await PowerShellAsync($"$s = Get-AuthenticodeSignature -LiteralPath '{target}'; \"$($s.Status)|$($s.SignerCertificate.Subject)\"", cancellationToken);
        if (!signature.StartsWith("Valid|", StringComparison.Ordinal) || !signature.Contains("O=Microsoft Corporation", StringComparison.Ordinal))
        { File.Delete(target); throw new InvalidOperationException($"{file.Name}: semnatura nu este una valida Microsoft ({signature.Trim()}). Fisierul a fost sters si NU se ruleaza."); }
        log.Report($"{file.Name}: semnatura Microsoft valida.");
    }

    /// <summary>Runs an installer silently; 0 = done, 3010 = done but a restart is needed, 1638 = a newer one is already there.</summary>
    public static async Task<int> InstallAsync(string installer, IProgress<string> log, CancellationToken cancellationToken)
    {
        log.Report($"Instalez {Path.GetFileName(installer)} (dureaza cateva zeci de secunde) ...");
        using var process = Process.Start(new ProcessStartInfo(installer, "/install /quiet /norestart") { UseShellExecute = false, CreateNoWindow = true })
            ?? throw new InvalidOperationException("Installerul nu a putut fi pornit.");
        await process.WaitForExitAsync(cancellationToken);
        log.Report($"{Path.GetFileName(installer)}: cod de iesire {process.ExitCode}.");
        return process.ExitCode;
    }

    static async Task<string> PowerShellAsync(string command, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -Command \"{command.Replace("\"", "\\\"")}\"") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("powershell.exe nu a putut fi pornit.");
        var output = await process.StandardOutput.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return output.Trim();
    }

    /// <summary>Everything in order: look, download, check, install, look again. Returns true when .NET 10 is there at the end.</summary>
    public static async Task<bool> RunAsync(IProgress<string> log, bool downloadOnly, CancellationToken cancellationToken)
    {
        var before = Installed();
        log.Report("Inainte:" + Environment.NewLine + Describe(before));
        if (Satisfied(before) && !downloadOnly) { log.Report($".NET {Minimum}+ este deja instalat (ASP.NET Core si .NET). Nimic de facut."); return true; }
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("BlazorStoc-RuntimeInstaller");
        log.Report("Caut ultimul release .NET 10 la Microsoft ...");
        var files = await FindLatestAsync(http, cancellationToken);
        var folder = Path.Combine(Path.GetTempPath(), "blazorstoc-dotnet10-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        try
        {
            foreach (var file in files) await DownloadAsync(http, file, folder, log, cancellationToken);
            if (downloadOnly) { log.Report("Doar descarcare si verificare (fara instalare): in regula."); return true; }
            var restart = false;
            foreach (var file in files.OrderBy(f => f.Name.StartsWith("dotnet-runtime", StringComparison.OrdinalIgnoreCase) ? 0 : 1))
            {
                var code = await InstallAsync(Path.Combine(folder, file.Name), log, cancellationToken);
                if (code == 3010) restart = true;
                else if (code is not 0 and not 1638) throw new InvalidOperationException($"{file.Name} a iesit cu codul {code}.");
            }
            var after = Installed();
            log.Report("Dupa:" + Environment.NewLine + Describe(after));
            var ok = Satisfied(after);
            log.Report(ok ? $"GATA: Microsoft.NETCore.App si Microsoft.AspNetCore.App {Minimum}+ sunt instalate." : "ATENTIE: dupa instalare nu apar ambele runtime-uri 10.0.16+. Vezi lista de mai sus.");
            if (restart) log.Report("Windows cere repornire (cod 3010) inainte de prima pornire a aplicatiei.");
            return ok;
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
}
