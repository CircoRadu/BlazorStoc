using System.Net;

namespace BlazorStoc.Startup;

/// <summary>
/// Safe mode (the third response of the supervisor when the installed version does not match its signed manifest and neither a repair from the package nor an earlier version helps): the
/// application started with App__SafeMode=integrity serves ONLY a page that says so, with no modules, no database, no import, no files written. /health/live answers (so the supervisor does
/// not kill it), /health says 503. A start that cannot even bind the port ends with the dedicated exit code <see cref="ExitCode"/> (never 75, which means "restart me").
/// </summary>
public static class SafeMode
{
    public const string Variable = "App__SafeMode";
    public const int ExitCode = 78;

    public static bool Requested => string.Equals(Environment.GetEnvironmentVariable(Variable), "integrity", StringComparison.OrdinalIgnoreCase);

    public static string Page(string version) =>
        "<!DOCTYPE html><html lang=\"ro\"><meta charset=\"utf-8\"><meta name=\"robots\" content=\"noindex\"><title>BlazorStoc - mod sigur</title>" +
        "<body style=\"font-family:sans-serif;margin:3rem;max-width:42rem\"><h1>BlazorStoc este în mod sigur</h1>" +
        $"<p>Fișierele versiunii {WebUtility.HtmlEncode(version)} nu corespund manifestului semnat și nicio versiune verificată nu a putut fi pornită. Aplicația nu rulează module și nu scrie date până la remediere.</p>" +
        "<p>Un administrator trebuie să ruleze <code>BlazorStoc.Updater repair</code> sau să reinstaleze un pachet semnat; detaliile sunt în jurnalul de audit și în logurile supervizorului.</p></body></html>";

    public static async Task<int> RunAsync(string[] args)
    {
        var version = Environment.GetEnvironmentVariable("App__SafeModeVersion") ?? "?";
        if (!int.TryParse(Environment.GetEnvironmentVariable("App__SafeModePort"), out var port) || port is < 1 or > 65535) return ExitCode;
        var bindAll = string.Equals(Environment.GetEnvironmentVariable("Hosting__DefaultBindAll"), "true", StringComparison.OrdinalIgnoreCase);
        try
        {
            // An EMPTY builder: it reads no appsettings.json and no other file of the application folder (those are exactly what may have been changed).
            var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { Args = args });
            builder.WebHost.UseKestrelCore().ConfigureKestrel(kestrel => kestrel.Listen(bindAll ? IPAddress.Any : IPAddress.Loopback, port));
            builder.Logging.AddSimpleConsole();
            var app = builder.Build();
            var page = Page(version);
            app.Run(async context =>
            {
                if (context.Request.Path.StartsWithSegments("/health/live")) { context.Response.StatusCode = 200; return; }
                context.Response.StatusCode = 503;
                context.Response.Headers["Retry-After"] = "3600";
                if (context.Request.Path.StartsWithSegments("/health")) { context.Response.ContentType = "application/json"; await context.Response.WriteAsync("{\"status\":\"safe-mode\",\"reason\":\"integrity\"}"); return; }
                context.Response.ContentType = "text/html; charset=utf-8";
                await context.Response.WriteAsync(page);
            });
            await app.RunAsync();
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Safe mode could not start: {exception.GetType().Name}");
            return ExitCode;
        }
    }
}
