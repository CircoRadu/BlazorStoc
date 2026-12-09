using System.Text.Json;

namespace BlazorStoc.Updater;

/// <summary>
/// What the supervisor and the updater did about the integrity of the installed version, left as lines of JSON in state\supervisor\integrity-events.jsonl. The application reads the file at
/// its next start and writes every line to the journal of audit under the exact operation named here, then removes it (the updater cannot write to the database).
/// </summary>
public static class IntegrityEvents
{
    public const string Mismatch = "Integritate aplicație: nepotrivire detectată";
    public const string Repaired = "Integritate aplicație: reparare din pachet";
    public const string RolledBack = "Integritate aplicație: revenire la versiunea anterioară";
    public const string SafeMode = "Integritate aplicație: mod sigur";
    public const string WarningOnly = "Integritate aplicație: avertizare (perioadă de probă)";

    public static string FileFor(InstallLayout layout) => Path.Combine(layout.StateFolder, "supervisor", "integrity-events.jsonl");

    public static void Append(InstallLayout layout, string operation, string version, string details)
    {
        var file = FileFor(layout);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        // The supervisor checks before every start: the same event as the last one (the same operation, version and details) is not written again, or a safe mode that is checked every few minutes would fill the journal.
        try
        {
            if (File.Exists(file) && File.ReadLines(file).LastOrDefault() is { Length: > 0 } last)
            {
                using var document = JsonDocument.Parse(last);
                if (document.RootElement.GetProperty("operation").GetString() == operation && document.RootElement.GetProperty("version").GetString() == version
                    && document.RootElement.GetProperty("details").GetString() == details) return;
            }
        }
        catch (Exception exception) when (exception is IOException or JsonException or KeyNotFoundException or InvalidOperationException) { }
        var line = JsonSerializer.Serialize(new { atUtc = DateTime.UtcNow.ToString("o"), operation, version, details }, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + Environment.NewLine;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try { File.AppendAllText(file, line, new System.Text.UTF8Encoding(false)); return; }
            catch (IOException) { Thread.Sleep(50); }
        }
    }
}
