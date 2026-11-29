using System.Text.Json;
using BlazorStoc.PackageServer;

// The settings come from server.json next to the executable (or --config <file>); the tokens are never written to the log. Example:
// { "Root": "C:\\ProgramData\\BlazorStocPackages\\BlazorStoc", "Port": 8099, "ReadToken": "...", "WriteToken": "...", "AdminToken": "..." }
var configPath = args.SkipWhile(arg => arg != "--config").Skip(1).FirstOrDefault() ?? Path.Combine(AppContext.BaseDirectory, "server.json");
if (!File.Exists(configPath))
{
    Console.Error.WriteLine($"Lipsește fișierul de configurare: {configPath}. Rulează tools\\install-package-server.ps1.");
    return 2;
}
var document = JsonDocument.Parse(File.ReadAllText(configPath)).RootElement;
string Text(string name, string fallback = "") => document.TryGetProperty(name, out var value) ? value.GetString() ?? fallback : fallback;
var root = Text("Root");
var read = Text("ReadToken");
var write = Text("WriteToken");
var admin = Text("AdminToken");
if (root.Length == 0 || read.Length < 16 || write.Length < 16 || admin.Length < 16)
{
    Console.Error.WriteLine("Configurare nevalidă: Root și cele trei tokenuri (ReadToken, WriteToken, AdminToken, minimum 16 caractere) sunt obligatorii.");
    return 2;
}
var options = new PackageServerOptions(root, read, write, admin, Text("BindAddress", "0.0.0.0"), document.TryGetProperty("Port", out var port) ? port.GetInt32() : 8099,
    LogFile: Path.Combine(Path.GetDirectoryName(root.TrimEnd('\\', '/')) ?? root, "server.log"));
await PackageServerHost.Build(options).RunAsync();
return 0;
