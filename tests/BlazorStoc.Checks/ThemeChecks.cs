using BlazorStoc.Services;

namespace BlazorStoc.Checks;

// Themes (Setari -> Teme, Setari afisare -> Tema mea): the three layers (mode, palette, decor), the order user -> global -> default, the decor in testing reserved
// to developers, the values kept in the settings of the user, and the files of the decor.
public static class ThemeChecks
{
    public static void Run(Action<bool, string> check)
    {
        var fresh = new AppTheme();
        check(ThemeRules.Resolve(fresh, null, false) == new EffectiveTheme("light", "", "none"), "Without any choice the default theme is light, original palette, no decor");
        var global = new AppTheme(ThemeRules.DarkMode, "n-albastru", ThemeRules.NoDecor);
        var inherited = ThemeRules.Resolve(global, new DisplaySettings(), false);
        check(inherited == new EffectiveTheme("dark", "n-albastru", "none"), "A user without a choice of their own gets the global theme");
        check(ThemeRules.Resolve(global, new DisplaySettings(Mode: "light"), false) is { Mode: "light", Palette: "" }, "The mode of the user overrides the global one; a palette of the other mode is not drawn");
        check(ThemeRules.Resolve(global, new DisplaySettings(Palette: ThemeRules.OriginalPalette), false) is { Palette: "", Mode: "dark" }, "The original palette chosen by the user overrides a global palette (it is not 'no choice')");
        check(ThemeRules.Resolve(global, new DisplaySettings(Palette: "n-indigo"), false).Palette == "n-indigo", "The palette of the user overrides the global one");
        check(ThemeRules.Resolve(new AppTheme(Palette: "lavanda"), null, false).Palette == "lavanda" && ThemeRules.Resolve(new AppTheme(Palette: ThemeRules.OriginalPalette), null, false).Palette == "", "The global palette reaches the page; original becomes the empty attribute");

        var christmas = new AppTheme(Decor: ThemeRules.ChristmasDecor);
        check(ThemeRules.Resolve(christmas, null, false).Decor == "craciun", "The Christmas decor chosen for everybody is drawn for every account, developer or not");
        check(ThemeRules.Resolve(christmas, null, true).Decor == "craciun", "A developer gets the Christmas decor too");
        check(ThemeRules.Resolve(christmas, new DisplaySettings(Decor: ThemeRules.NoDecor), false).Decor == "none", "Any user can turn the global decor off for themselves");
        check(ThemeRules.Resolve(fresh, new DisplaySettings(Decor: ThemeRules.ChristmasDecor), false).Decor == "craciun", "A user can choose the Christmas decor for themselves when the global theme has none");

        check(ThemeRules.Normalize(new AppTheme("blue", "nope", "x")) == new AppTheme(), "A global theme with unknown values falls back to the defaults");
        check(ThemeRules.Resolve(new AppTheme("blue", "nope", "x"), new DisplaySettings(Mode: "x", Decor: "y", Palette: "z"), true) == EffectiveTheme.Default, "Unknown values never reach the page");
        check(ThemeRules.PaletteOptions[0].Id == ThemeRules.OriginalPalette && ThemeRules.PaletteOptions.Count == DisplayRules.Palettes.Count && ThemeRules.PaletteOptions.Select(option => option.Id).Distinct().Count() == ThemeRules.PaletteOptions.Count, "The palette choices are the known palettes, the original one with its own id");
        // PROP-0070: the palettes are split by mode; the original look belongs to both, a palette of the other mode is dropped when the page is resolved.
        var lightChoices = ThemeRules.PaletteOptionsFor(ThemeRules.LightMode); var darkChoices = ThemeRules.PaletteOptionsFor(ThemeRules.DarkMode);
        check(lightChoices[0].Id == ThemeRules.OriginalPalette && darkChoices[0].Id == ThemeRules.OriginalPalette && darkChoices.Count > 3 && darkChoices.Skip(1).All(option => option.Id.StartsWith("n-")) && lightChoices.All(option => !option.Id.StartsWith("n-")), "The palette choices are split into light and dark ones, each starting with the original look");
        check(ThemeRules.Resolve(new AppTheme(ThemeRules.DarkMode, "salvie", ThemeRules.NoDecor), null, false).Palette.Length == 0 && ThemeRules.Resolve(new AppTheme(ThemeRules.DarkMode, "n-albastru", ThemeRules.NoDecor), null, false).Palette == "n-albastru" && ThemeRules.Resolve(new AppTheme(ThemeRules.LightMode, "n-albastru", ThemeRules.NoDecor), null, false).Palette.Length == 0 && ThemeRules.Resolve(new AppTheme(ThemeRules.LightMode, "salvie", ThemeRules.NoDecor), new DisplaySettings(Mode: ThemeRules.DarkMode), false).Palette.Length == 0, "A palette is drawn only on the theme of its own mode");
        check(ThemeRules.Decors.All(decor => !decor.DevelopersOnly) && !ThemeRules.DecorsInTesting(ThemeRules.ChristmasDecor), "No decor is reserved to developers any more (the mechanism stays for future decors)");

        // The choices of the user live in the display settings: normalised, merged, kept as JSON, and 'empty' when nothing is chosen.
        var own = new DisplaySettings(Mode: "dark", Palette: ThemeRules.OriginalPalette, Decor: ThemeRules.ChristmasDecor);
        var round = DisplayRules.FromJson(DisplayRules.ToJson(own));
        check(round == own && !own.IsEmpty && new DisplaySettings().IsEmpty && !new DisplaySettings(Mode: "dark").IsEmpty && !new DisplaySettings(Decor: "none").IsEmpty, "Mode, palette and decor are kept in the settings of the user and count as a choice");
        check(DisplayRules.Normalize(new DisplaySettings(Mode: "blue", Decor: "zzz", Palette: "zzz")) is { Mode: null, Decor: null, Palette: null }, "Unknown mode, decor and palette are dropped, not kept");
        check(DisplayRules.Merge(new DisplaySettings(Mode: "dark", Decor: "craciun"), new DisplaySettings(Mode: "light")) is { Mode: "dark", Decor: "craciun" }, "Only the global rules carry the theme: a table setting does not change it");
        check(DisplayRules.FromJson("""{"Palette":"salvie"}""") is { Palette: "salvie", Mode: null, Decor: null }, "Settings saved before the themes (palette only) still read, the new layers inherit");

        // The files the decor needs and the places that carry the theme.
        var files = new[] { "wwwroot/tema-decor.js", "wwwroot/tema-decor.css", "wwwroot/images/craciun/mos.png", "wwwroot/images/craciun/brad.png", "wwwroot/images/craciun/cadou.svg", "wwwroot/images/craciun/glyph-caciula.png", "Assets/Migrations/115.sql", "Components/Shared/ThemesPanel.razor" };
        foreach (var file in files) check(Read(file) is not null, $"The theme file {file} exists");
        var app = Read("Components/App.razor") ?? "";
        check(app.Contains("data-decor=") && app.Contains("tema-decor.js") && app.Contains("tema-decor.css") && !app.Contains("localStorage"), "The page root carries the theme from the server and loads the decor");
        var layout = Read("Components/Layout/MainLayout.razor") ?? "";
        check(layout.Contains("id=\"theme-data\"") && layout.Contains("class=\"decor-props\"") && layout.Contains("decor-hat"), "The layout carries the theme data, the props of the decor and the hat");
        var settings = Read("Components/Pages/Settings.razor") ?? "";
        check(settings.Contains("ThemesTab = \"teme\"") && settings.Contains("<ThemesPanel />") && settings.Contains("allowedTabs.Add(ThemesTab)"), "Setari has the Teme tile, only for the administrator");
        var script = Read("wwwroot/tema-decor.js") ?? "";
        check(script.Contains("prefers-reduced-motion") && script.Contains("data-permanent") && script.Contains("propStepMs"), "The decor respects reduced motion, survives navigation and steps Santa, tree and gift");
    }

    private static string? Read(string relative)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(path) && File.Exists(Path.Combine(directory.FullName, "BlazorStoc.csproj"))) return relative.EndsWith(".png") ? "" : File.ReadAllText(path);
        }
        return null;
    }
}
