using BlazorStoc.Components;
using BlazorStoc.Services;
using BlazorStoc.Startup;
using Microsoft.AspNetCore.Hosting.StaticWebAssets;
using System.Globalization;
using Microsoft.AspNetCore.Localization;

// Description of the release (version, schema version, migrations with their checksums) for tools\release.ps1 and the updater: printed, then the process ends; no web host, no database.
if (args.Length == 1 && args[0] == ReleaseDescription.Argument) return ReleaseDescription.Print();

// Worker mode of the OCR (Modules/Ocr): the application started with --ocr-worker <job folder> reads one file and exits; no web host, no database.
if (args is ["--ocr-worker", var ocrJobFolder]) return await BlazorStoc.Modules.Ocr.OcrWorker.RunAsync(ocrJobFolder);

// Worker mode of the backup (Modules/Backup): the application started with --backup-worker [its own arguments] does one backup, restoration or NAS operation and exits;
// it talks over the standard streams and reads the same configuration (and so the same database and folders) as the application.
if (args is [BlazorStoc.Modules.Backup.BackupWorkerRules.Argument, ..var backupWorkerArguments]) return await BlazorStoc.Modules.Backup.BackupWorker.RunAsync(backupWorkerArguments);

// Safe mode of the integrity check (Startup/SafeMode.cs): started by the supervisor when the installed version does not match its signed manifest; serves one status page and nothing else.
if (BlazorStoc.Startup.SafeMode.Requested) return await BlazorStoc.Startup.SafeMode.RunAsync(args);

var builder = WebApplication.CreateBuilder(args);
StaticWebAssetsLoader.UseStaticWebAssets(builder.Environment, builder.Configuration);
// The passwords of the MariaDB accounts come from private files outside the repository (see Startup/PrivateConfiguration).
// What the administrator saved in Setari -> Baza de date (an override file outside the repository) is read last and wins; the worker processes use the same order.
builder.AddEffectiveConfiguration();
var appHosting = AppHosting.Resolve(builder.Configuration, AppHosting.CanBind);
if (appHosting.AppliedUrls is not null) builder.WebHost.UseUrls(appHosting.AppliedUrls);
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(options => options.TimestampFormat = "yyyy-MM-dd HH:mm:ss ");
builder.AddFileLogging();
if (string.IsNullOrWhiteSpace(builder.Configuration["Database:Password"]) ||
    (builder.Configuration["Authentication:Password"]?.Length ?? 0) < 12)
    throw new InvalidOperationException("Configurați Database__Password și Authentication__Password (minimum 12 caractere) pentru conexiunea MariaDB.");
var modules = new BlazorStoc.Modules.ModuleRegistry();
builder.Services
    .AddWebAndSecurity(builder.Configuration)
    .AddReverseProxy(builder.Configuration)
    .AddCoreServices()
    .AddModules(builder.Configuration, modules)
    .AddUserServices()
    .AddStockServices()
    .AddProjectServices()
    .AddMaintenanceServices(builder.Configuration)
    .AddNotificationServices(modules)
    .AddBackupServices(builder.Configuration)
    .AddDatabaseSettings(appHosting)
    .AddChangeTracking()
    .AddHostResilience()
    .AddRunTracking(builder.Configuration)
    .AddAppIntegrity()
    .AddApplicationUpdate(builder.Configuration);
var app = builder.Build();
modules.AttachLogger(app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("BlazorStoc.Modules"));
// The changes of state of the modules go to the journal of activity (the modules out since startup are announced now, nobody listened before).
app.Services.GetRequiredService<BlazorStoc.Startup.ModuleJournal>().Start();
if (BlazorStoc.Startup.AppDataRoot.UsesLegacyFolder(app.Configuration))
    app.Logger.LogWarning("The data are still in the per-user folder {Legacy}; run tools\\migrate-data-root.ps1 to move them to {Machine} (the same folder for every user and for the Windows service).",
        BlazorStoc.Startup.AppDataRoot.LegacyUserFolder, BlazorStoc.Startup.AppDataRoot.MachineFolder);
// A database that does not answer at startup does not stop the application: /health reports 503 and the pages show their own error until it is back.
// A database that answers but lacks the expected tables is still fatal (InvalidOperationException).
try { await MariaArchiveSchema.InitializeAsync(app.Configuration); }
// A backup/restore in progress (also the lock a killed process left behind, until its lease of two minutes runs out) is the same: the application starts and the
// pages show the waiting page; stopping here would put a supervisor in a restart loop.
catch (Exception exception) when (exception is MySqlConnector.MySqlException or MaintenanceInProgressException)
{ app.Logger.LogError("MariaDB did not answer at startup or a backup/restore holds it ({ErrorType}); the application starts without it.", exception.GetType().Name); }
// Each notification event without a template gets its starting template once (see DefaultNotificationTemplates), while the notifications module works.
if (app.Services.GetRequiredService<BlazorStoc.Modules.ModuleRegistry>().IsAvailable(BlazorStoc.Modules.Notifications.NotificationsModule.ModuleId))
try
{
    using var seedScope = app.Services.CreateScope();
    var made = await DefaultNotificationTemplates.SeedAsync(app.Configuration, seedScope.ServiceProvider.GetRequiredService<IExpiryNotificationRepository>(),
        seedScope.ServiceProvider.GetServices<IExpirySource>(), seedScope.ServiceProvider.GetService<IAuditTrail>(), app.Logger);
    if (made > 0) app.Logger.LogInformation("{Count} default notification templates were created.", made);
}
catch (Exception exception) when (exception is MySqlConnector.MySqlException or InvalidOperationException or MaintenanceInProgressException)
{ app.Logger.LogWarning("The default notification templates were not created ({ErrorType}).", exception.GetType().Name); }
// First in the pipeline: the forwarded headers of the trusted proxy (when HTTPS through a proxy is on) and the security headers.
app.UseReverseProxy();
if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/Error", createScopeForErrors: true);
// Romanian culture for every request and circuit: framework texts and number formats follow it (Task 1).
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(new CultureInfo("ro-RO")),
    SupportedCultures = [new CultureInfo("ro-RO")],
    SupportedUICultures = [new CultureInfo("ro-RO")],
    RequestCultureProviders = []
});
// Error status codes without a page of their own get a Romanian page instead of an empty response (Task 1).
app.UseStatusCodePages(async context =>
{
    var response = context.HttpContext.Response;
    var (title, text) = response.StatusCode switch
    {
        404 => ("Pagina nu a fost găsită.", "Adresa deschisă nu există sau a fost mutată."),
        403 => ("Acces interzis.", "Nu ai dreptul să deschizi această pagină."),
        401 => ("Autentificare necesară.", "Autentifică-te pentru a continua."),
        _ => ("Cererea nu a putut fi procesată.", "Încearcă din nou. Dacă problema persistă, contactează administratorul.")
    };
    response.ContentType = "text/html; charset=utf-8";
    await response.WriteAsync($"<!DOCTYPE html><html lang=\"ro\"><head><meta charset=\"utf-8\" /><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" /><title>{title} · BlazorStoc</title><link rel=\"stylesheet\" href=\"/app.css\" /></head><body class=\"login-body\"><main class=\"login-card\"><h1>{title}</h1><p class=\"muted\">{text}</p><a class=\"refresh\" href=\"/\">Înapoi la dashboard</a></main></body></html>");
});
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
// A page navigation made while a backup/restore is running goes to the waiting page instead of a half-loaded page. It must come BEFORE the
// authorization: the permission policies read the user's permissions from the database, which throws while the operation lock is held (500 instead of the page).
app.Use(async (context, next) =>
{
    if (MaintenanceSupport.ShouldRedirect(context.Request, MaintenanceGate.Active))
    {
        context.Response.Redirect(MaintenanceSupport.WaitingUrl(context.Request));
        return;
    }
    await next();
});
app.UseAuthentication();
app.UseAuthorization();
app.UseDefaultPasswordGate();
app.UseAntiforgery();
app.MapStaticAssets().AllowAnonymous();
app.MapHelp();
app.MapSessionPing();
// The mode (light / dark) of the signed-in user, saved from the button of the top bar; null puts the user back on the global theme. The custom header keeps a page of another site from changing it.
app.MapPost("/api/tema/mod", async (HttpContext context, ThemeModeRequest body, IUserDisplayService display, CancellationToken token) =>
{
    if (context.Request.Headers["X-BlazorStoc-Tema"] != "1") return Results.BadRequest();
    if (body.Mode is not null && ThemeRules.KnownMode(body.Mode) is null) return Results.BadRequest();
    var current = (await display.ReloadAsync(token)).Global;
    await display.SaveAsync(DisplayRules.GlobalScope, current with { Mode = body.Mode }, token);
    return Results.NoContent();
}).RequireAuthorization();
app.MapGet("/api/furnizori/recunoastere.csv", async (ISupplierRecognitionLog log, CancellationToken token) =>
{
    // While the suppliers module is out the log cannot be read: a clear 503, not an error page.
    try { return Results.File(System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(await log.ExportCsvAsync(token))).ToArray(), "text/csv; charset=utf-8", "recunoastere-furnizori.csv"); }
    catch (BlazorStoc.Modules.ModuleUnavailableException) { return Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
}).RequireAuthorization(PermissionPolicy.For("furnizori.view"));
// The state of every module (no details: the reasons are in the log). For logged-in users and the supervisor of the modules.
app.MapGet("/health/modules", (BlazorStoc.Modules.ModuleRegistry registry) =>
{
    var all = registry.Snapshot();
    return Results.Json(new
    {
        status = all.All(item => item.Status == BlazorStoc.Modules.ModuleStatus.Healthy) ? "healthy" : "degraded",
        app = new { version = AppVersion.Current },
        modules = all.Select(item => new { id = item.Id, name = item.Name, version = item.Version, status = item.Status.ToString().ToLowerInvariant() })
    });
}).RequireAuthorization();
app.MapGet("/health/live", () => Results.Text("healthy")).AllowAnonymous();
// For monitoring and the supervisor: 200 when the process and the database answer, 503 when the database does not (no details are given).
app.MapGet("/health", async (IConfiguration configuration, CancellationToken token) =>
{
    try
    {
        await using var connection = await MariaDb.OpenAsync(configuration, token);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1";
        await command.ExecuteScalarAsync(token);
        return Results.Json(new { status = "healthy", database = "ok", version = AppVersion.Current });
    }
    catch (OperationCanceledException) when (token.IsCancellationRequested) { return Results.StatusCode(499); }
    catch (Exception) { return Results.Json(new { status = "unhealthy", database = "unavailable" }, statusCode: 503); }
}).AllowAnonymous();
// Polled by every open page (wwwroot/maintenance-watch.js): tells an already-open tab that a backup/restore has
// started or ended, so it can be moved to the waiting page and brought back. Carries no names or details.
// Bon de consum / aviz de predare of a project: a stored consumption note (opens in the browser's PDF viewer; ?descarca=1 offers it as a file).
// The names of the files come from ConsumptionNoteFiles, the one helper that names every downloaded note.
app.MapGet("/api/bonuri/{noteId:int}/bon.pdf", async (int noteId, bool? descarca, HttpContext context, IConsumptionNoteRepository notes, IConsumptionNotePdfWriter writer, CancellationToken token) =>
{
    try
    {
        var note = await notes.GetAsync(noteId, token);
        if (note is null) return Results.NotFound();
        var bytes = writer.Write(note, DateTime.Now);
        context.Response.Headers.ContentDisposition = ConsumptionNoteFiles.ContentDisposition(ConsumptionNoteFiles.FileName(note.Note), attachment: descarca == true);
        return Results.File(bytes, "application/pdf");
    }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("stoc.view"));
// Several notes at once (wizard "Generează bon de consum"): a zip with one PDF per note, one PDF with all the notes (to print them together) and the total note of several projects.
static int[] NoteIds(string ids) => ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(item => int.TryParse(item, out var n) ? n : 0).Where(n => n > 0).Distinct().Take(200).ToArray();
app.MapGet("/api/bonuri/arhiva.zip", async (string ids, HttpContext context, IConsumptionNoteRepository notes, IConsumptionNotePdfWriter writer, CancellationToken token) =>
{
    try
    {
        var numbers = NoteIds(ids);
        if (numbers.Length == 0) return Results.BadRequest();
        using var stream = new MemoryStream();
        using (var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            foreach (var number in numbers)
            {
                var note = await notes.GetAsync(number, token);
                if (note is null) continue;
                var entry = archive.CreateEntry(ConsumptionNoteFiles.FileName(note.Note), System.IO.Compression.CompressionLevel.Fastest);
                await using var entryStream = entry.Open();
                await entryStream.WriteAsync(writer.Write(note, DateTime.Now), token);
            }
        context.Response.Headers.ContentDisposition = ConsumptionNoteFiles.ContentDisposition(ConsumptionNoteFiles.ZipName(DateTime.Now), attachment: true);
        return Results.File(stream.ToArray(), "application/zip");
    }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("stoc.view"));
app.MapGet("/api/bonuri/toate.pdf", async (string ids, HttpContext context, IConsumptionNoteRepository notes, IConsumptionNotePdfWriter writer, IConsumptionNoteTotalWriter total, CancellationToken token) =>
{
    try
    {
        var documents = new List<byte[]>();
        foreach (var number in NoteIds(ids))
            if (await notes.GetAsync(number, token) is { } note) documents.Add(writer.Write(note, DateTime.Now));
        if (documents.Count == 0) return Results.NotFound();
        context.Response.Headers.ContentDisposition = ConsumptionNoteFiles.ContentDisposition(ConsumptionNoteFiles.MergedName(DateTime.Now), attachment: false);
        return Results.File(total.Merge(documents), "application/pdf");
    }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("stoc.view"));
app.MapGet("/api/bonuri/total.pdf", async (string ids, bool? descarca, HttpContext context, IConsumptionNoteRepository notes, IConsumptionNoteTotalWriter total, CancellationToken token) =>
{
    try
    {
        var details = new List<ConsumptionNoteDetails>();
        foreach (var number in NoteIds(ids))
            if (await notes.GetAsync(number, token) is { } note) details.Add(note);
        if (details.Count == 0) return Results.NotFound();
        if (details.Select(item => item.Note.BeneficiaryId).Distinct().Count() > 1) return Results.BadRequest();
        var now = DateTime.Now;
        context.Response.Headers.ContentDisposition = ConsumptionNoteFiles.ContentDisposition(ConsumptionNoteFiles.TotalFileName(details.Select(item => item.Note).ToArray(), now), attachment: descarca == true);
        return Results.File(total.Write(details, now), "application/pdf");
    }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("stoc.view"));
// A package of proposals or bug reports of the package server, downloaded through the application (the token of the server stays on the server of the application).
app.MapGet("/api/server-pachete/{folder}/{name}", async (string folder, string name, HttpContext context, CancellationToken cancellationToken) =>
{
    var client = context.RequestServices.GetService<BlazorStoc.Modules.PackageServer.PackageServerClient>();
    if (client is null || folder is not ("proposals" or "bugs")) return Results.NotFound();
    if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"^[A-Za-z0-9][A-Za-z0-9._-]{0,150}\.zip$")) return Results.BadRequest();
    try { return Results.Stream(await client.OpenReadAsync(folder, name, cancellationToken), "application/zip", name); }
    catch (PackageServerOperationException exception) { return Results.Problem(exception.Message, statusCode: StatusCodes.Status502BadGateway); }
}).RequireAuthorization(PermissionPolicy.For("setari-server-pachete.view"));
// Foi de pontaj generate (modulul Pontaj): PDF of the sheets chosen by id ("ids" = the ids of the sheets separated by commas). "actiune": vezi (view, not journaled), descarca (download),
// tipareste (print, journaled with the properties). The properties of the print come as query values (orientare, hartie, margini, scala, culoare, exemplare, randuri).
app.MapGet("/api/pontaj/foi.pdf", async (string? ids, string? actiune, string? orientare, string? hartie, string? margini, string? scala, string? culoare, int? exemplare, string? randuri,
    HttpContext context, CancellationToken token) =>
{
    var repository = context.RequestServices.GetService<BlazorStoc.Modules.Pontaj.IPontajRepository>();
    var writer = context.RequestServices.GetService<BlazorStoc.Modules.Pontaj.IPontajSheetPdfWriter>();
    if (repository is null || writer is null) return Results.NotFound();
    var wanted = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(item => int.TryParse(item, out var id) ? id : 0).Where(id => id > 0).ToHashSet();
    if (wanted.Count == 0) return Results.NotFound();
    try
    {
        var sheets = (await repository.GetSheetsAsync(token)).Where(sheet => wanted.Contains(sheet.Id)).OrderBy(sheet => sheet.Year).ThenBy(sheet => sheet.Month).ThenBy(sheet => sheet.Number).ToList();
        if (sheets.Count == 0) return Results.NotFound();
        var options = BlazorStoc.Modules.Pontaj.PontajPrintOptions.From(orientare, hartie, margini, scala != "100", culoare, exemplare, randuri == "inalte");
        var what = string.Join("; ", sheets.GroupBy(sheet => sheet.MonthTitle).Select(group => $"{group.Key}: {string.Join(", ", group.Select(sheet => sheet.EmployeeName))}"));
        if (actiune == "descarca") await repository.RecordSheetAsync(AuditActions.PontajSheetExported, $"PDF {what}", token);
        else if (actiune == "tipareste") await repository.RecordSheetAsync(AuditActions.PontajSheetsPrinted, $"{what} · {options.Describe()}", token);
        var bytes = writer.Write(sheets, options);
        return actiune == "descarca"
            ? Results.File(bytes, "application/pdf", sheets.Select(sheet => sheet.MonthTitle).Distinct().Count() == 1 ? $"foi-pontaj-{sheets[0].Year}-{sheets[0].Month:00}.pdf" : "foi-pontaj.pdf")
            : Results.File(bytes, "application/pdf");
    }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("pontaj.view"));
// Pontaj lunar (modulul Pontaj): the monthly grid as an Excel workbook, with the types of day on its right. Journaled (right to export).
app.MapGet("/api/pontaj/luna.xlsx", async (int? an, int? luna, HttpContext context, CancellationToken token) =>
{
    var repository = context.RequestServices.GetService<BlazorStoc.Modules.Pontaj.IPontajRepository>();
    if (repository is null || an is not (>= 2000 and <= 2100) || luna is not (>= 1 and <= 12)) return Results.NotFound();
    try
    {
        await repository.RecordSheetAsync(AuditActions.PontajMonthExported, $"{BlazorStoc.Modules.Pontaj.PontajRules.MonthName(luna.Value)} {an}", token);
        var bytes = await BlazorStoc.Modules.Pontaj.PontajMonthExcel.BuildAsync(repository, an.Value, luna.Value, (await context.RequestServices.GetRequiredService<ICompanySettings>().GetNameAsync()) ?? "", cancellationToken: token);
        return Results.File(bytes, BlazorStoc.Modules.Pontaj.PontajMonthExcel.ContentType, $"pontaj-{an}-{luna:00}.xlsx");
    }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("pontaj.view"));
// PROP-0075: the monthly pontaj as a PDF (view in the popup, print, download); the print and the download are journaled, the view is not.
app.MapGet("/api/pontaj/luna.pdf", async (int? an, int? luna, string? actiune, HttpContext context, CancellationToken token) =>
{
    var repository = context.RequestServices.GetService<BlazorStoc.Modules.Pontaj.IPontajRepository>();
    if (repository is null || an is not (>= 2000 and <= 2100) || luna is not (>= 1 and <= 12)) return Results.NotFound();
    try
    {
        var title = $"{BlazorStoc.Modules.Pontaj.PontajRules.MonthName(luna.Value)} {an}";
        if (actiune == "descarca") await repository.RecordSheetAsync(AuditActions.PontajMonthPdfExported, title, token);
        else if (actiune == "tipareste") await repository.RecordSheetAsync(AuditActions.PontajMonthPrinted, title, token);
        var bytes = await BlazorStoc.Modules.Pontaj.PontajMonthPdf.BuildAsync(repository, an.Value, luna.Value, (await context.RequestServices.GetRequiredService<ICompanySettings>().GetNameAsync()) ?? "", cancellationToken: token);
        return actiune == "descarca" ? Results.File(bytes, "application/pdf", $"pontaj-{an}-{luna:00}.pdf") : Results.File(bytes, "application/pdf");
    }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("pontaj.view"));
// Concediul de odihna pe an (modulul Pontaj): the leave of every employee as an Excel workbook. Journaled (right to export).
app.MapGet("/api/pontaj/concedii.xlsx", async (int? an, HttpContext context, CancellationToken token) =>
{
    var repository = context.RequestServices.GetService<BlazorStoc.Modules.Pontaj.IPontajRepository>();
    if (repository is null || an is not (>= 2000 and <= 2100)) return Results.NotFound();
    try
    {
        await repository.RecordSheetAsync(AuditActions.PontajLeaveExported, $"Concediu de odihnă {an}", token);
        var bytes = await BlazorStoc.Modules.Pontaj.PontajLeaveExcel.BuildAsync(repository, an.Value, token);
        return Results.File(bytes, BlazorStoc.Modules.Pontaj.PontajMonthExcel.ContentType, $"concedii-{an}.xlsx");
    }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("pontaj.view"));
// Sold angajat (modulul Pontaj): the balances and the leave of one employee as a PDF (actiune: vezi / descarca / tipareste) or as an Excel workbook; an export and a print are journaled.
app.MapGet("/api/pontaj/sold-angajat.pdf", async (int? id, int? an, string? actiune, HttpContext context, CancellationToken token) =>
{
    var repository = context.RequestServices.GetService<BlazorStoc.Modules.Pontaj.IPontajRepository>();
    if (repository is null || id is not > 0 || an is not (>= 2000 and <= 2100)) return Results.NotFound();
    try
    {
        var report = await BlazorStoc.Modules.Pontaj.PontajEmployeeReport.LoadAsync(repository, id.Value, an.Value, (await context.RequestServices.GetRequiredService<ICompanySettings>().GetNameAsync()) ?? "", cancellationToken: token);
        if (report is null) return Results.NotFound();
        if (actiune == "descarca") await repository.RecordSheetAsync(AuditActions.PontajBalanceExported, $"PDF {report.Employee.FullName}, concediu {an}", token);
        else if (actiune == "tipareste") await repository.RecordSheetAsync(AuditActions.PontajBalancePrinted, $"{report.Employee.FullName}, concediu {an}", token);
        var bytes = new BlazorStoc.Modules.Pontaj.PontajEmployeePdfWriter().Write(report);
        return actiune == "descarca" ? Results.File(bytes, "application/pdf", report.FileStem + ".pdf") : Results.File(bytes, "application/pdf");
    }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("pontaj.view"));
app.MapGet("/api/pontaj/sold-angajat.xlsx", async (int? id, int? an, HttpContext context, CancellationToken token) =>
{
    var repository = context.RequestServices.GetService<BlazorStoc.Modules.Pontaj.IPontajRepository>();
    if (repository is null || id is not > 0 || an is not (>= 2000 and <= 2100)) return Results.NotFound();
    try
    {
        var report = await BlazorStoc.Modules.Pontaj.PontajEmployeeReport.LoadAsync(repository, id.Value, an.Value, (await context.RequestServices.GetRequiredService<ICompanySettings>().GetNameAsync()) ?? "", cancellationToken: token);
        if (report is null) return Results.NotFound();
        await repository.RecordSheetAsync(AuditActions.PontajBalanceExported, $"Excel {report.Employee.FullName}, concediu {an}", token);
        return Results.File(BlazorStoc.Modules.Pontaj.PontajEmployeeExcel.Build(report), BlazorStoc.Modules.Pontaj.PontajMonthExcel.ContentType, report.FileStem + ".xlsx");
    }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("pontaj.view"));
// Bonuri de masa: the situation of one position for one month as PDF (view / print / download) and Excel; print and exports are journaled.
app.MapGet("/api/pontaj/bonuri-masa.{kind}", async (string kind, int? id, int? an, int? luna, string? actiune, HttpContext context, CancellationToken token) =>
{
    var repository = context.RequestServices.GetService<BlazorStoc.Modules.Pontaj.IPontajRepository>();
    if (repository is null || id is not > 0 || an is not (>= 2000 and <= 2100) || luna is not (>= 1 and <= 12) || kind is not ("pdf" or "xlsx")) return Results.NotFound();
    try
    {
        var report = await BlazorStoc.Modules.Pontaj.PontajMealVouchers.LoadAsync(repository, id.Value, an.Value, luna.Value, (await context.RequestServices.GetRequiredService<ICompanySettings>().GetNameAsync()) ?? "", cancellationToken: token);
        if (report is null) return Results.NotFound();
        var title = $"{report.Employee.FullName}, {BlazorStoc.Modules.Pontaj.PontajRules.MonthName(luna.Value)} {an}";
        if (kind == "xlsx") { await repository.RecordSheetAsync(AuditActions.PontajMealVouchersExported, $"Excel {title}", token); return Results.File(BlazorStoc.Modules.Pontaj.PontajMealVouchers.BuildExcel(report), BlazorStoc.Modules.Pontaj.PontajMonthExcel.ContentType, report.FileStem + ".xlsx"); }
        if (actiune == "descarca") await repository.RecordSheetAsync(AuditActions.PontajMealVouchersExported, $"PDF {title}", token);
        else if (actiune == "tipareste") await repository.RecordSheetAsync(AuditActions.PontajMealVouchersPrinted, title, token);
        var bytes = BlazorStoc.Modules.Pontaj.PontajMealVouchers.BuildPdf(report);
        return actiune == "descarca" ? Results.File(bytes, "application/pdf", report.FileStem + ".pdf") : Results.File(bytes, "application/pdf");
    }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("pontaj.view"));
// Bonuri de masa ale firmei (PROP-0079): the situation of a month for all the positions that generate vouchers, PDF (view / print / download) and Excel.
app.MapGet("/api/pontaj/bonuri-masa-firma.{kind}", async (string kind, int? an, int? luna, string? actiune, HttpContext context, CancellationToken token) =>
{
    var repository = context.RequestServices.GetService<BlazorStoc.Modules.Pontaj.IPontajRepository>();
    if (repository is null || an is not (>= 2000 and <= 2100) || luna is not (>= 1 and <= 12) || kind is not ("pdf" or "xlsx")) return Results.NotFound();
    try
    {
        var report = await BlazorStoc.Modules.Pontaj.PontajMealVouchersCompany.LoadAsync(repository, an.Value, luna.Value, (await context.RequestServices.GetRequiredService<ICompanySettings>().GetNameAsync()) ?? "", cancellationToken: token);
        if (report is null) return Results.NotFound();
        var title = $"firma, {BlazorStoc.Modules.Pontaj.PontajRules.MonthName(luna.Value)} {an}";
        if (kind == "xlsx") { await repository.RecordSheetAsync(AuditActions.PontajMealVouchersExported, $"Excel {title}", token); return Results.File(BlazorStoc.Modules.Pontaj.PontajMealVouchersCompany.BuildExcel(report), BlazorStoc.Modules.Pontaj.PontajMonthExcel.ContentType, report.FileStem + ".xlsx"); }
        if (actiune == "descarca") await repository.RecordSheetAsync(AuditActions.PontajMealVouchersExported, $"PDF {title}", token);
        else if (actiune == "tipareste") await repository.RecordSheetAsync(AuditActions.PontajMealVouchersPrinted, title, token);
        var bytes = BlazorStoc.Modules.Pontaj.PontajMealVouchersCompany.BuildPdf(report);
        return actiune == "descarca" ? Results.File(bytes, "application/pdf", report.FileStem + ".pdf") : Results.File(bytes, "application/pdf");
    }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("pontaj.view"));
// Situatia proiectului: PDF and CSV exports (the same calculation as the page).
// The update package (Setari -> Actualizare) arrives as one raw HTTP body (a file of about 100 MB: through the connection of the page it takes many minutes on a phone).
// The custom header keeps another site from posting a file with the cookie of the administrator (a cross-site request cannot set it without a preflight).
app.MapPost("/api/actualizare/pachet", async (HttpContext context, BlazorStoc.Services.Update.ApplicationUpdateService updates, CancellationToken token) =>
{
    if (context.Request.Headers["X-Requested-With"] != "BlazorStoc") return Results.BadRequest(new { error = "Cerere nevalidă." });
    if (context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = BlazorStoc.Services.Update.ApplicationUpdateService.MaximumPackageBytes + 1024;
    var name = Path.GetFileName(Uri.UnescapeDataString(context.Request.Headers["X-Package-Name"].ToString()));
    try
    {
        var report = await updates.UploadAndCheckAsync(context.Request.Body, name, token);
        return Results.Ok(new { id = report.Id });
    }
    catch (BlazorStoc.Services.Update.UpdateOperationException exception) { return Results.BadRequest(new { error = exception.Message }); }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For(BlazorStoc.Services.Update.ApplicationUpdateService.ApplyPermission));
// The trust statement (.bst) of a development machine (Setari -> Dezvoltare -> Chei de amprentare): a few hundred bytes, accepted only when the request comes from the server itself (the
// connection is loopback and no proxy header is present: decided here from the connection, never inside the page), and still only applied by the updater after it verifies the signature.
app.MapPost("/api/chei/declaratie", async (HttpContext context, BlazorStoc.Modules.PackageServer.TrustStatementService trust, CancellationToken token) =>
{
    if (context.Request.Headers["X-Requested-With"] != "BlazorStoc") return Results.BadRequest(new { error = "Cerere nevalidă." });
    if (context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = 16 * 1024;
    var serverLocal = AccessSecurityRules.IsServerLocal(context.Connection.RemoteIpAddress, context.Request.Headers);
    try
    {
        var result = await trust.UploadStatementAsync(context.Request.Body, serverLocal, token);
        return Results.Ok(new { ok = result.Ok, message = result.Message });
    }
    catch (PackageServerOperationException exception) { return Results.BadRequest(new { error = exception.Message }); }
    catch (BlazorStoc.Modules.ModuleUnavailableException) { return Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("setari-server-pachete.edit"));
// The Elcomtur backup (Administrare -> Preluare date Elcomtur, hundreds of MB) arrives as one raw HTTP body, like the update package; same header against a cross-site post.
app.MapPost("/api/elcomtur/incarcare", async (HttpContext context, BlazorStoc.Modules.Elcomtur.IElcomturImportService import, CancellationToken token) =>
{
    if (context.Request.Headers["X-Requested-With"] != "BlazorStoc") return Results.BadRequest(new { error = "Cerere nevalidă." });
    if (context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = BlazorStoc.Modules.Elcomtur.ElcomturImportService.MaximumBytes + 1024;
    var name = Path.GetFileName(Uri.UnescapeDataString(context.Request.Headers["X-File-Name"].ToString()));
    try { return Results.Ok(new { id = await import.UploadAsync(context.Request.Body, name, token) }); }
    catch (BlazorStoc.Modules.Elcomtur.ElcomturOperationException exception) { return Results.BadRequest(new { error = exception.Message }); }
    catch (BlazorStoc.Modules.ModuleUnavailableException) { return Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For(BlazorStoc.Modules.Elcomtur.ElcomturImportService.ImportKey));
// The address ANAF sends the administrator back to after the sign-in (registered at ANAF as the redirect address of the application).
app.MapGet(AnafAuthRules.CallbackPath, async (string? code, string? state, string? error, IAnafAuthService auth, CancellationToken token) =>
{
    var target = $"/setari?{SettingsNavigation.TabParameter}=anaf&{SettingsNavigation.SubtabParameter}=factura&anafauth=";
    if (!string.IsNullOrEmpty(error)) return Results.Redirect(target + "refuzat");
    try { await auth.CompleteAsync(code, state, token); return Results.Redirect(target + "ok"); }
    catch (AnafException) { return Results.Redirect(target + "eroare"); }
    catch (BlazorStoc.Modules.ModuleUnavailableException) { return Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("setari-anaf.edit"));
// The invoices of e-Factura (Setari -> ANAF -> E-Factura): the list of the messages as a CSV and the download of one message (the ZIP of ANAF). Read only.
app.MapGet("/api/anaf/efactura/lista.csv", async (string? cif, int? zile, string? filtru, IAnafEFacturaService efactura, CancellationToken token) =>
{
    try
    {
        var days = zile ?? EFacturaRules.DefaultDays;
        var list = await efactura.ListAsync(cif, days, "P", token);
        return Results.File(System.Text.Encoding.UTF8.GetBytes(EFacturaRules.ToCsv(list)), "text/csv; charset=utf-8", $"efactura-{list.Cif}-{days}z-{DateTime.Now:yyyyMMdd}.csv");
    }
    catch (AnafException exception) { return Results.Text(exception.Message, "text/plain; charset=utf-8", statusCode: StatusCodes.Status400BadRequest); }
    catch (BlazorStoc.Modules.ModuleUnavailableException) { return Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("efactura.add"));
// The invoice as a PDF laid out like the one of ANAF: ?inline=1 opens it in the browser (for print), without it the browser saves it. Made from the copy kept on the server.
app.MapGet("/api/anaf/efactura/{id}/factura.pdf", async (string id, string? inline, IAnafEFacturaService efactura, CancellationToken token) =>
{
    try
    {
        var file = await efactura.DownloadAsync(id, token);
        var document = EFacturaDocumentReader.Read(file.Content);
        var bytes = EFacturaPdfWriter.Write(document);
        return inline is "1" or "true" ? Results.File(bytes, "application/pdf") : Results.File(bytes, "application/pdf", EFacturaPdfWriter.FileName(document));
    }
    catch (AnafException exception) { return Results.Text(exception.Message, "text/plain; charset=utf-8", statusCode: StatusCodes.Status400BadRequest); }
    catch (InvalidDataException) { return Results.Text("Factura nu a putut fi citită din fișierul descărcat.", "text/plain; charset=utf-8", statusCode: StatusCodes.Status400BadRequest); }
    catch (BlazorStoc.Modules.ModuleUnavailableException) { return Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("efactura.add"));
app.MapGet("/api/anaf/efactura/{id}", async (string id, IAnafEFacturaService efactura, CancellationToken token) =>
{
    try
    {
        var file = await efactura.DownloadAsync(id, token);
        // Named "efactura-<numar>-<data>-<furnizor>.zip" from what the invoice says; an unreadable file keeps the name of the message.
        var name = file.FileName;
        try { name = EFacturaPdfWriter.ZipFileName(EFacturaDocumentReader.Read(file.Content)); }
        catch (InvalidDataException) { }
        return Results.File(file.Content, "application/zip", name);
    }
    catch (AnafException exception) { return Results.Text(exception.Message, "text/plain; charset=utf-8", statusCode: StatusCodes.Status400BadRequest); }
    catch (BlazorStoc.Modules.ModuleUnavailableException) { return Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("efactura.add"));
app.MapGet("/api/backup/{fileName}",async (string fileName, IBackupDownloadService downloads, CancellationToken token) =>
{
    try
    {
        var file = await downloads.OpenAsync(fileName, token);
        return Results.File(file.Content, file.ContentType, file.DownloadName, enableRangeProcessing: !file.Archived);
    }
    catch (BackupDownloadException) { return Results.NotFound(); }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("setari-backup.edit"));
app.MapGet("/api/consum.csv", async (int? beneficiar, int? proiect, string? de, string? pana, IConsumptionReader reader, CancellationToken token) =>
{
    try
    {
        var query = new ConsumptionQuery(beneficiar, proiect, ConsumptionExportRules.ParseDate(de), ConsumptionExportRules.ParseDate(pana));
        var csv = ConsumptionExportRules.ToCsv(query, await reader.GetAsync(query, token));
        return Results.File(System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(csv)).ToArray(), "text/csv; charset=utf-8", "consum.csv");
    }
    catch (BlazorStoc.Modules.ModuleUnavailableException) { return Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("export-consum.export"));
app.MapGet("/api/proiecte/{projectId:int}/situatie.pdf", async (int projectId, IProjectSituationReader reader, IProjectSituationPdfWriter writer, CancellationToken token) =>
{
    try { return Results.File(writer.Write(await reader.GetAsync(projectId, token), DateTime.Now), "application/pdf"); }
    catch (BlazorStoc.Modules.ModuleUnavailableException) { return Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
    catch (OfferException) { return Results.NotFound(); }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("beneficiari.export"));
app.MapGet("/api/proiecte/{projectId:int}/situatie.csv", async (int projectId, IProjectSituationReader reader, CancellationToken token) =>
{
    try
    {
        var situation = await reader.GetAsync(projectId, token);
        var bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(ProjectSituationRules.ToCsv(situation))).ToArray();
        return Results.File(bytes, "text/csv; charset=utf-8", $"situatie-proiect-{projectId}.csv");
    }
    catch (BlazorStoc.Modules.ModuleUnavailableException) { return Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
    catch (OfferException) { return Results.NotFound(); }
    catch (AccessDeniedException) { return Results.Forbid(); }
}).RequireAuthorization(PermissionPolicy.For("beneficiari.export"));
app.MapGet("/api/maintenance", (HttpContext context) =>
{
    context.Response.Headers.CacheControl = "no-store";
    return Results.Json(new { active = MaintenanceGate.Active is not null });
}).RequireAuthorization();
// Polled by wwwroot/notification-watch.js: the number of notifications that warn now (also re-evaluates the templates
// at most every few minutes, so a session left open still learns about new notifications).
app.MapGet("/api/notifications/alerts", async (HttpContext context, IExpiryNotificationService notifications, CancellationToken token) =>
{
    context.Response.Headers.CacheControl = "no-store";
    try
    {
        await notifications.EvaluateAsync(TimeSpan.FromMinutes(5), token);
        return Results.Json(new { count = await notifications.AlertCountAsync(token) });
    }
    catch (OperationCanceledException) when (token.IsCancellationRequested) { return Results.StatusCode(499); }
    catch (Exception) { return Results.Json(new { count = -1 }); }
}).RequireAuthorization();
app.MapGet("/media/products/{productId:int}", async (int productId, IProductImageStore images, CancellationToken token) =>
{
    var image = await images.GetAsync(productId, token);
    return image is null
        ? Results.Redirect(ProductImageRules.PlaceholderUrl)
        : Results.File(image.Content, image.ContentType, enableRangeProcessing: true);
}).RequireAuthorization(PermissionPolicy.For("stoc.view"));
// A picture of an announcement: shown inside the announcements, only to signed-in users (the type comes from the bytes, nosniff).
app.MapGet("/media/anunturi/{imageId:int}", async (int imageId, HttpContext context, BlazorStoc.Modules.Announcements.IAnnouncementService announcements, CancellationToken token) =>
{
    try
    {
        var image = await announcements.GetImageAsync(imageId, token);
        if (image is null) return Results.NotFound();
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return Results.File(image.Content, image.ContentType);
    }
    catch (BlazorStoc.Modules.ModuleUnavailableException) { return Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
    catch (AccessDeniedException) { return Results.Unauthorized(); }
}).RequireAuthorization();
app.MapGet("/media/project-files/{fileId:int}", async (int fileId, IObservationFiles files, CancellationToken token) =>
{
    try
    {
        var file = await files.GetContentAsync(fileId, token);
        return file is null
            ? Results.NotFound()
            : Results.File(file.Content, file.ContentType, file.OriginalName, enableRangeProcessing: true);
    }
    catch (BlazorStoc.Modules.ModuleUnavailableException) { return Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
}).RequireAuthorization(PermissionPolicy.For("beneficiari.view"));
// A page picture of the invoice under analysis (Settings -> Facturi): kept in memory, served only to the administrator who uploaded the file.
app.MapGet("/media/invoice-analysis/{id:guid}/{page:int}", (Guid id, int page, HttpContext context, IInvoiceAnalysisStore store) =>
{
    var session = store.Get(id, context.User.Identity?.Name ?? "necunoscut");
    if (session is null || page < 1 || page > session.Previews.Count) return Results.NotFound();
    context.Response.Headers.CacheControl = "no-store";
    return Results.File(session.Previews[page - 1], "image/png");
}).RequireAuthorization(PermissionPolicy.For("preluare-factura.view", "setari-facturi.view"));
app.MapGet("/media/service-photos/{photoId:int}", async (int photoId, IServicePhotoStore photos, CancellationToken token) =>
{
    var photo = await photos.GetContentAsync(photoId, token);
    return photo is null ? Results.NotFound() : Results.File(photo.Content, photo.ContentType, photo.OriginalName, enableRangeProcessing: true);
}).RequireAuthorization(PermissionPolicy.For("mentenanta.view"));
app.MapGet("/media/entity-files/{fileId:int}", async (int fileId, HttpContext context, IEntityFileStore files, CancellationToken token) =>
{
    var file = await files.GetContentAsync(fileId, token);
    // "?inline=1" shows the file in the preview window (no download name, so the browser displays it); the type is always one sniffed from the bytes.
    if (file is not null && context.Request.Query["inline"] == "1")
    {
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return Results.File(file.Content, file.ContentType, enableRangeProcessing: true);
    }
    return file is null ? Results.NotFound() : Results.File(file.Content, file.ContentType, file.OriginalName, enableRangeProcessing: true);
}).RequireAuthorization(PermissionPolicy.For("mentenanta.view", "analize-risc.view"));
// The files of a task: any signed-in user, the module checks that the task is addressed to them or that they hold taskuri.view (503 while the module is out).
app.MapGet("/media/task-files/{fileId:int}", async (int fileId, HttpContext context, BlazorStoc.Modules.Tasks.IUserTaskFiles files, CancellationToken token) =>
{
    try
    {
        var file = await files.GetContentAsync(fileId, token);
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        // Only the types the application knows are shown inline; any other file of a task is always a download.
        if (file is not null && context.Request.Query["inline"] == "1" && BlazorStoc.Modules.Tasks.UserTaskFileRules.CanShowInline(file.ContentType))
            return Results.File(file.Content, file.ContentType, enableRangeProcessing: true);
        return file is null ? Results.NotFound() : Results.File(file.Content, file.ContentType, file.OriginalName, enableRangeProcessing: true);
    }
    catch (BlazorStoc.Modules.ModuleUnavailableException) { return Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
    catch (AccessDeniedException) { return Results.NotFound(); }
}).RequireAuthorization();
app.MapHub<ChangesHub>(ChangesHub.Path);
app.MapRazorPages().RequireRateLimiting("login");
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
// MariaDB mode: bring the schema up to date with the migrator account before serving requests (idempotent). Without
// that account only a warning is logged. "--migrate-schema" applies the migrations and exits (0 = schema is current).
var migrateOnly = args.Contains("--migrate-schema");
// "--schema-status": prints one line "SCHEMA-STATUS {json}" (ledger version, version of the code, pending migrations, missing columns, drift) and exits; changes nothing.
var statusOnly = args.Contains("--schema-status");
{
    var migrator = app.Services.GetRequiredService<MariaSchemaMigrator>();
    if (statusOnly)
    {
        try
        {
            Console.Out.WriteLine("SCHEMA-STATUS " + System.Text.Json.JsonSerializer.Serialize(await migrator.StatusAsync(), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
            return 0;
        }
        catch (Exception exception)
        {
            app.Logger.LogError("The schema status could not be read ({ErrorType}): {Message}", exception.GetType().Name, exception.Message);
            return 1;
        }
    }
    try
    {
        var report = await migrator.MigrateAsync(force: migrateOnly);
        if (report.MissingColumns.Count > 0)
            app.Logger.LogError("MariaDB schema is behind the application: missing {Columns}. {Hint}", string.Join(", ", report.MissingColumns),
                report.MigratorConfigured ? "The migration ran but the columns are still missing." : "Configure Database:MigratorUser/MigratorPassword (migration-account.private.json) and restart, or run --migrate-schema.");
        else app.Logger.LogInformation("BlazorStoc {Version}: MariaDB schema is current, version {Schema} ({Applied} migration(s) applied now).", AppVersion.Current, report.SchemaVersion, report.Applied.Count);
        if (report.MissingColumns.Count == 0)
        {
            await MariaBackupSettingsStore.CopyFromNasSettingsAsync(app.Configuration);
            // The main work point of the beneficiaries that existed before migration 7 (idempotent: creates only what is missing).
            await UserTypeSeeder.EnsureAsync(app.Configuration);
            // Nomenclator -> Monede: the first currencies and the currency of the invoices taken by hand (idempotent; the migrator account has no data rights).
            {
                using var currencyScope = app.Services.CreateScope();
                var currencySeed = await CurrencySeeder.EnsureAsync(app.Configuration, currencyScope.ServiceProvider.GetService<IAuditTrail>());
                if (currencySeed.Seeded > 0 || currencySeed.Completed > 0 || currencySeed.Skipped > 0)
                    app.Logger.LogInformation("Currencies: {Seeded} currency(ies) added, {Completed} invoice(s) taken by hand completed with their currency, {Skipped} left without (not certain).", currencySeed.Seeded, currencySeed.Completed, currencySeed.Skipped);
            }
            var backfill = await WorkPointBackfill.EnsurePrimariesAsync(app.Configuration);
            if (backfill.Created + backfill.Promoted > 0 || backfill.EmptyAddress > 0)
                app.Logger.LogInformation("Main work points: {Created} created, {Promoted} promoted from an additional point, {Empty} beneficiary(ies) without an address.", backfill.Created, backfill.Promoted, backfill.EmptyAddress);
            // The projects of the mandatory types (Nomenclator -> Proiecte obligatorii) for the beneficiaries that exist (idempotent: makes only what is missing).
            var mandatoryProjects = await new MariaBeneficiaryProjectTypeRepository(app.Configuration).EnsureProjectsAsync();
            if (mandatoryProjects > 0) app.Logger.LogInformation("Mandatory projects: {Made} project(s) made for the existing beneficiaries.", mandatoryProjects);
            // 0.6.55: the XML templates made by hand are removed once (the XML templates come from RO-eFactura only).
            try
            {
                var removedXml = await BlazorStoc.Modules.Invoices.LegacyXmlTemplateCleanup.RunOnceAsync(app.Services, app.Configuration);
                if (removedXml > 0) app.Logger.LogInformation("XML invoice templates: {Removed} template(s) removed (made by hand, before 0.6.55).", removedXml);
            }
            catch (Exception cleanupException) when (cleanupException is MySqlConnector.MySqlException or InvalidOperationException or IOException)
            {
                app.Logger.LogWarning("XML invoice templates: the removal of the hand-made ones did not run ({ErrorType}: {Reason}); it is tried again at the next start.", cleanupException.GetType().Name, cleanupException.Message);
            }
        }
        // Exit codes of --migrate-schema (also used by the updater): 0 = schema current, 1 = columns still missing, 3 = an applied migration was edited (drift).
        if (migrateOnly) return report.MissingColumns.Count > 0 ? 1 : report.Drifted.Count > 0 ? 3 : 0;
    }
    catch (Exception exception) when (!migrateOnly)
    {
        app.Logger.LogError("MariaDB schema check/migration failed ({ErrorType}); the application starts without it.", exception.GetType().Name);
    }
    catch (Exception exception)
    {
        app.Logger.LogError("MariaDB schema migration failed ({ErrorType}): {Message}", exception.GetType().Name, exception.Message);
        return 1;
    }
}
// "--create-administrator": the installer makes the first administrator account (details on the standard input) after the schema is current, then exits.
if (args.Contains("--create-administrator"))
{
    try { return await BlazorStoc.Services.AdministratorBootstrap.RunAsync(app.Services, app.Configuration, Console.In, Console.Out); }
    catch (Exception exception)
    {
        app.Logger.LogError("The administrator account was not made ({ErrorType}): {Message}", exception.GetType().Name, exception.Message);
        return BlazorStoc.Services.AdministratorBootstrap.Failed;
    }
}
// "--reset-authenticator <user>": the way back when no administrator can sign in with a code (lost phone). Runs on the server, needs access to its system, removes the authenticator of the
// account (the administrator of the configuration is "admin" or its configured name) and leaves a journal entry made by the system.
if (args.Contains("--reset-authenticator"))
{
    try { return await BlazorStoc.Services.AuthenticatorReset.RunAsync(app.Services, app.Configuration, args, Console.Out); }
    catch (Exception exception)
    {
        app.Logger.LogError("The authenticator was not reset ({ErrorType}): {Message}", exception.GetType().Name, exception.Message);
        return 1;
    }
}
app.Run();
return 0;
public partial class Program { }
