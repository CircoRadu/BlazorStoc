using MySqlConnector;
using static BlazorStoc.Services.MariaDb;

namespace BlazorStoc.Services;

// Themes (Setari -> Teme and Setari afisare -> Tema mea). A theme has three independent layers:
//  - mode: light or dark;
//  - palette: the colours of the light theme (wwwroot/theme-palettes.css), "original" = the original green look;
//  - decor: a seasonal decoration over the page (none / craciun).
// The administrator sets the global theme (table app_theme_settings); every user may override each layer in their own display settings
// (DisplaySettings.Mode / Palette / Decor, null = "as in the application"). Effective theme = the layer of the user, else the global one, else the default.
public sealed record AppTheme(string Mode = ThemeRules.LightMode, string Palette = ThemeRules.OriginalPalette, string Decor = ThemeRules.NoDecor);

// What the page is drawn with. Palette "" is the original look (no data-palette attribute); Decor "none" draws nothing.
public sealed record EffectiveTheme(string Mode, string Palette, string Decor)
{
    public static EffectiveTheme Default { get; } = new(ThemeRules.LightMode, "", ThemeRules.NoDecor);
    public bool Dark => Mode == ThemeRules.DarkMode;
}

public static class ThemeRules
{
    public const string LightMode = "light", DarkMode = "dark", OriginalPalette = "original", NoDecor = "none", ChristmasDecor = "craciun";
    // The key that marks a developer account (honoured only for accounts flagged as developers, administrators too): the decors in testing belong to them.
    public const string DeveloperKey = "setari-bug-raport.view";

    public sealed record ModeOption(string Id, string Name);
    public static readonly IReadOnlyList<ModeOption> Modes = [new(LightMode, "Luminos"), new(DarkMode, "Întunecat")];

    // DevelopersOnly: a decor can be put "in testing" (since 09.12.2026 the Christmas decor is open to everybody); while it is in testing it is drawn only for the accounts flagged as developers, even when the administrator chose it for everybody.
    public sealed record DecorOption(string Id, string Name, bool DevelopersOnly);
    public static readonly IReadOnlyList<DecorOption> Decors = [new(NoDecor, "Fără decor", false), new(ChristmasDecor, "Crăciun", false)];

    public static string? KnownMode(string? id) => id is LightMode or DarkMode ? id : null;
    public static string? KnownDecor(string? id) => Decors.Any(decor => decor.Id == id) ? id : null;

    // The palettes as the choices of a theme: the original one has the explicit id "original" (null in a user's settings means "as in the application").
    public static IReadOnlyList<(string Id, string Name)> PaletteOptions { get; } = [.. DisplayRules.Palettes.Select(palette => (palette.Id.Length == 0 ? OriginalPalette : palette.Id, palette.Name))];
    // The palettes of one mode (light or dark), the original one first: a palette belongs to a mode, the original look to both.
    public static IReadOnlyList<(string Id, string Name)> PaletteOptionsFor(string? mode) => [.. DisplayRules.Palettes.Where(palette => palette.Id.Length == 0 || palette.Mode == (mode == DarkMode ? DarkMode : LightMode)).Select(palette => (palette.Id.Length == 0 ? OriginalPalette : palette.Id, palette.Name))];
    public static bool PaletteFits(string? id, string? mode) => string.IsNullOrEmpty(id) || id == OriginalPalette || DisplayRules.Palettes.Any(palette => palette.Id == id && palette.Mode == (mode == DarkMode ? DarkMode : LightMode));
    public static string PaletteName(string? id) => PaletteOptions.FirstOrDefault(option => option.Id == id).Name ?? PaletteOptions[0].Name;
    public static string ModeName(string? id) => Modes.FirstOrDefault(option => option.Id == id)?.Name ?? Modes[0].Name;
    public static string DecorName(string? id) => Decors.FirstOrDefault(option => option.Id == id)?.Name ?? Decors[0].Name;
    public static bool DecorsInTesting(string? id) => Decors.FirstOrDefault(option => option.Id == id)?.DevelopersOnly ?? false;

    public static AppTheme Normalize(AppTheme theme) => new(KnownMode(theme.Mode) ?? LightMode, DisplayRules.KnownPalette(theme.Palette) ?? OriginalPalette, KnownDecor(theme.Decor) ?? NoDecor);

    // user layer -> global layer -> default; a decor in testing is dropped for an account that is not a developer.
    public static EffectiveTheme Resolve(AppTheme global, DisplaySettings? user, bool isDeveloper)
    {
        var baseTheme = Normalize(global);
        var mode = KnownMode(user?.Mode) ?? baseTheme.Mode;
        var palette = DisplayRules.KnownPalette(user?.Palette) ?? baseTheme.Palette;
        if (!PaletteFits(palette, mode)) palette = OriginalPalette;   // a light palette is not drawn on the dark theme and the other way round
        var decor = KnownDecor(user?.Decor) ?? baseTheme.Decor;
        if (DecorsInTesting(decor) && !isDeveloper) decor = NoDecor;
        return new(mode, palette == OriginalPalette ? "" : palette, decor);
    }
}

// The global theme (administrator). The row is created by the first save; until then the defaults apply. Readable by every signed-in user (the page is drawn with it).
public interface IAppThemeSettings
{
    Task<AppTheme> GetAsync(CancellationToken cancellationToken = default);
    /// <summary>Administrator only; returns the theme as saved. A change is written to the journal with the old and the new value of each layer.</summary>
    Task<AppTheme> SaveAsync(AppTheme theme, CancellationToken cancellationToken = default);
}

public sealed class MariaAppThemeSettings(IConfiguration configuration, IAccessControl? access = null, IAuditTrail? audit = null) : IAppThemeSettings
{
    public async Task<AppTheme> GetAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await MariaDb.OpenAsync(configuration, cancellationToken).ConfigureAwait(false);
        return await ReadAsync(connection, null, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<AppTheme> ReadAsync(MySqlConnection connection, MySqlTransaction? transaction, CancellationToken token)
    {
        await using var command = Command(connection, transaction, "SELECT mode, palette, decor FROM app_theme_settings WHERE id=1");
        await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        return await reader.ReadAsync(token).ConfigureAwait(false) ? ThemeRules.Normalize(new AppTheme(reader.GetString(0), reader.GetString(1), reader.GetString(2))) : new AppTheme();
    }

    public async Task<AppTheme> SaveAsync(AppTheme theme, CancellationToken cancellationToken = default)
    {
        if (access is not null) await access.EnsureAdministratorAsync(cancellationToken).ConfigureAwait(false);
        var value = ThemeRules.Normalize(theme);
        var by = access is null ? "" : await access.GetUsernameAsync(cancellationToken).ConfigureAwait(false) ?? "";
        var old = await MariaDb.WriteAsync(configuration, async (connection, transaction) =>
        {
            var before = await ReadAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
            await using var save = Command(connection, transaction, """
                INSERT INTO app_theme_settings(id,mode,palette,decor,updated_by,updated_utc) VALUES(1,@mode,@palette,@decor,@by,@now)
                ON DUPLICATE KEY UPDATE mode=@mode,palette=@palette,decor=@decor,updated_by=@by,updated_utc=@now
                """, ("@mode", value.Mode), ("@palette", value.Palette), ("@decor", value.Decor), ("@by", by), ("@now", MariaTimeText.Format(DateTime.UtcNow)));
            await save.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return before;
        }, message => new ProductOperationException(message), cancellationToken,
            "Modificările sunt permise numai în baza BlazorStoc. Verifică numele bazei configurate.").ConfigureAwait(false);
        if (old != value)
        {
            var changes = new List<AuditChange>();
            if (old.Mode != value.Mode) changes.Add(new AuditChange("Mod", ThemeRules.ModeName(old.Mode), ThemeRules.ModeName(value.Mode)));
            if (old.Palette != value.Palette) changes.Add(new AuditChange("Paletă", ThemeRules.PaletteName(old.Palette), ThemeRules.PaletteName(value.Palette)));
            if (old.Decor != value.Decor) changes.Add(new AuditChange("Decor", ThemeRules.DecorName(old.Decor), ThemeRules.DecorName(value.Decor)));
            await AuditRecorder.RecordActionAsync(audit, access, AuditEntities.ThemeSettings, AuditActions.EditGlobalTheme, "", "Teme", AuditDetails.Changes(changes.ToArray()), "", cancellationToken).ConfigureAwait(false);
        }
        return value;
    }
}

// The theme a page is drawn with for the signed-in user (or the global one while nobody is signed in). A database problem never stops the page: the default theme is used.
public interface IThemeResolver
{
    Task<EffectiveTheme> GetEffectiveAsync(CancellationToken cancellationToken = default);
}

public sealed class ThemeResolver(IAppThemeSettings app, IUserDisplayService display, IAccessControl access, ILogger<ThemeResolver> logger) : IThemeResolver
{
    public async Task<EffectiveTheme> GetEffectiveAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var global = await app.GetAsync(cancellationToken).ConfigureAwait(false);
            var user = (await display.GetAsync(cancellationToken).ConfigureAwait(false)).Global;
            var developer = await access.HasAsync(ThemeRules.DeveloperKey, cancellationToken).ConfigureAwait(false);
            return ThemeRules.Resolve(global, user, developer);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("The theme could not be read ({ErrorType}); the default theme is used.", exception.GetType().Name);
            return EffectiveTheme.Default;
        }
    }
}

// The body of POST /api/tema/mod (the button of the top bar): the mode of the signed-in user; null = back to the global one.
public sealed record ThemeModeRequest(string? Mode);
