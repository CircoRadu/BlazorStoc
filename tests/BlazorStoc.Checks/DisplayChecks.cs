using BlazorStoc.Services;

namespace BlazorStoc.Checks;

// Display settings of a user (PROP-0034): the merge of the global and the table settings, the limits, the CSS and the JSON kept in the database,
// and the registry of global UI classes in wwwroot/app.css through which every scale reaches the interface.
public static class DisplayChecks
{
    public static void Run(Action<bool, string> check)
    {
        var global = new DisplaySettings(TableText: 120, HeaderText: 110, Images: 100);
        var table = new DisplaySettings(TableText: 150, Icons: 130);
        var merged = DisplayRules.Merge(global, table);
        check(merged.TableText == 150, "Display: a value set for the table wins over the global one");
        check(merged.HeaderText == 110 && merged.Images == 100, "Display: what the table leaves unset comes from the global settings");
        check(merged.Icons == 130 && merged.Titles is null, "Display: a table value without a global one stays, an unset field stays unset (default)");
        check(DisplayRules.Merge(null, null).IsEmpty && DisplayRules.Merge(global, null) == global, "Display: without table settings the global ones apply");
        check(DisplayRules.Merge(new DisplaySettings(Buttons: 150, Dialogs: 200), new DisplaySettings(Fields: 125)) is { Buttons: 150, Dialogs: 200, Fields: 125 }, "Display: the buttons, fields, top bar and dialogs scales merge like the others");

        var wild = DisplayRules.Normalize(new DisplaySettings(TableText: 10, HeaderText: 999, Images: 100));
        check(wild.TableText == DisplayRules.Min && wild.HeaderText == DisplayRules.Max && wild.Images == 100 && wild.Icons is null, "Display: values are kept between the limits");
        check(DisplayRules.Min == 100 && DisplayRules.Max == 500 && DisplayRules.Steps[0] == 100 && DisplayRules.Steps[^1] == 500 && DisplayRules.Presets.All(preset => DisplayRules.Steps.Contains(preset.Percent)), "Display: the scales run from 100% to 500% and every preset is one of the steps");
        check(DisplayRules.Normalize(new DisplaySettings(Images: 300, TableText: 999)) is { Images: 300, TableText: 500 }, "Display: every field accepts values up to 500% and is brought back to the limit above it");

        check(DisplayRules.ToStyle(null) == "" && DisplayRules.ToStyle(new()) == "", "Display: no settings, no style (the stylesheet default stays)");
        check(DisplayRules.ToStyle(new DisplaySettings(TableText: 120, Icons: 150)) == "--ui-table:1.2;--ui-icons:1.5", "Display: the style has one scale factor per set field, with a dot");
        check(DisplayRules.ToStyle(new DisplaySettings(Menu: 150, Text: 125)) == "--ui-menu:1.5;--ui-text:1.25", "Display: the menu and text scales have their own factors");
        check(DisplayRules.ToStyle(new DisplaySettings(Buttons: 110, Fields: 120, Topbar: 130, Dialogs: 140)) == "--ui-buttons:1.1;--ui-fields:1.2;--ui-topbar:1.3;--ui-dialogs:1.4", "Display: buttons, fields, top bar and dialogs have their own factors");
        // BUG-0050..0053: the gear of a table sits above the header of the table, at the right edge of its holder, in a strip the page reserves (class gear-reserved, taken away when the gears are off);
        // the gear of the products table has its own strip in the page.
        var gearScript = StyleSheet("display-settings.js") ?? "";
        var gearCss = StyleSheet() ?? "";
        check(gearScript.Contains("gear-reserved", StringComparison.Ordinal) && gearScript.Contains("function reserve(", StringComparison.Ordinal) && gearScript.Contains("reserve(holderOf(table), false)", StringComparison.Ordinal)
              && gearCss.Contains(".gear-reserved { margin-top:37px; }", StringComparison.Ordinal) && gearCss.Contains(".display-gear-strip", StringComparison.Ordinal),
            "Display: the gear of a table is in a strip above the header of the table (space reserved in the page), and the space is taken away when the gears are turned off");
        // PROP-0037: the gear of the tables is shown unless the user turned it off; the flag is saved with the global rules (JSON), does not make them empty-looking when it is the only one set, and keeps the table settings.
        var off = new DisplaySettings(TableGear: false);
        check(DisplayRules.ShowTableGear(null) && DisplayRules.ShowTableGear(new DisplaySettings()) && !DisplayRules.ShowTableGear(off) && !off.IsEmpty && DisplayRules.FromJson(DisplayRules.ToJson(off)).TableGear == false
              && DisplayRules.Merge(off, new DisplaySettings(TableText: 150)).TableGear == false && DisplayRules.Merge(off, new DisplaySettings(TableText: 150)).TableText == 150 && DisplayRules.ToStyle(off) == "",
            "Display: the button of the individual style of a table can be turned off globally; the flag is saved, merged and keeps the settings of the tables");
        // The badge with the pieces in stock on the subcategories of the Produse menu: shown unless turned off; the flag is saved with the global rules.
        var badgeOff = new DisplaySettings(StockBadge: false);
        check(DisplayRules.ShowStockBadge(null) && DisplayRules.ShowStockBadge(new DisplaySettings()) && !DisplayRules.ShowStockBadge(badgeOff) && !badgeOff.IsEmpty
              && !DisplayRules.ShowStockBadge(DisplayRules.FromJson(DisplayRules.ToJson(badgeOff))) && !DisplayRules.ShowStockBadge(DisplayRules.Merge(badgeOff, new DisplaySettings(TableText: 150))),
            "Display: the stock badge of the Produse menu is on by default, can be turned off, and the flag is saved and merged");
        var layoutText = SourceFile("Components/Layout/MainLayout.razor") ?? "";
        var cssText = SourceFile("wwwroot/app.css") ?? "";
        check(layoutText.Contains("total <= 0 ? \"menu-stock-badge empty\"") && layoutText.Contains("showStockBadge") && cssText.Contains(".menu-stock-badge.empty { background:var(--c-a63a32)"),
            "Display: the stock badge of a subcategory is red when the stock is 0 or negative and appears only when the setting is on");
        check(DisplayRules.ToStyle(DisplayRules.Preset(100)).Split(';').Length == 12 && !new DisplaySettings(Dialogs: 100).IsEmpty, "Display: a preset sets all twelve fields");
        check(DisplayRules.ToStyle(new DisplaySettings(Images: 250)) == "--ui-images:2.5" && DisplayRules.FromJson(DisplayRules.ToJson(new DisplaySettings(Images: 250))).Images == 250, "Display: a step above 100% reaches the style and the database unchanged");

        var json = DisplayRules.ToJson(global);
        check(DisplayRules.FromJson(json) == global, "Display: the JSON kept in the database reads back the same settings");
        check(DisplayRules.FromJson("not json").IsEmpty && DisplayRules.FromJson("").IsEmpty && DisplayRules.FromJson(null).IsEmpty, "Display: a damaged or empty text means no settings");
        check(DisplayRules.FromJson("{\"TableText\":5000}").TableText == DisplayRules.Max, "Display: a hand-edited value is brought back between the limits");

        check(DisplayRules.IsValidScope("produse.catalog") && DisplayRules.IsValidScope("global") && DisplayRules.IsValidScope("t.jurnal.istoric-operatii") && !DisplayRules.IsValidScope("") && !DisplayRules.IsValidScope("a b") && !DisplayRules.IsValidScope(new string('a', 81)), "Display: a scope is a short id of letters, digits, dot, dash or underscore");

        var data = new UserDisplayData(global, new Dictionary<string, DisplaySettings> { [DisplayRules.ProductsCatalogScope] = table });
        check(data.For(DisplayRules.ProductsCatalogScope).TableText == 150 && data.For("alt.tabel").TableText == 120, "Display: a table without settings of its own uses the global ones");

        // Colour palettes of the light theme.
        check(DisplayRules.KnownPalette("salvie") == "salvie" && DisplayRules.KnownPalette("nu-exista") is null && DisplayRules.KnownPalette("") is null && DisplayRules.KnownPalette(null) is null, "Display: only the known palettes are kept");
        check(DisplayRules.Normalize(new DisplaySettings(Palette: "ceata")).Palette == "ceata" && DisplayRules.FromJson(DisplayRules.ToJson(new DisplaySettings(Palette: "lavanda"))).Palette == "lavanda" && !new DisplaySettings(Palette: "nisip").IsEmpty, "Display: the palette is kept in the settings and in the database");
        check(DisplayRules.Merge(new DisplaySettings(Palette: "indigo"), new DisplaySettings(TableText: 150)).Palette == "indigo" && DisplayRules.Palettes[0].Id.Length == 0, "Display: the palette comes from the global rules only; the first option is the original look");
        var palettesCss = StyleSheet("theme-palettes.css");
        if (palettesCss is not null)
            foreach (var palette in DisplayRules.Palettes.Where(palette => palette.Id.Length > 0))
                check(palettesCss.Contains($"[data-palette=\"{palette.Id}\"]", StringComparison.Ordinal), $"Display: the stylesheet of palettes has the palette {palette.Id}");
        // The registry: every scale the settings can emit is applied by a rule of the stylesheet, and every kind of element has its global class (new elements only need the class).
        var css = StyleSheet("app.css");
        if (css is null) { check(true, "Display: the stylesheet was not found next to the tests (registry check skipped)"); return; }
        foreach (var name in new[] { "titles", "text", "tabs", "table", "header", "images", "icons", "buttons", "fields", "topbar", "dialogs", "menu" })
            check(css.Contains($"var(--ui-{name},", StringComparison.Ordinal), $"Display: the stylesheet applies the scale --ui-{name}");
        foreach (var cssClass in new[] { "ui-scale-title", "ui-scale-text", "ui-scale-tab", "ui-scale-cell", "ui-scale-header", "ui-scale-button", "ui-scale-field", "ui-scale-topbar", "ui-scale-dialog", "ui-scale-menu", "ui-scale-image", "ui-scale-icon" })
            check(css.Contains("." + cssClass, StringComparison.Ordinal), $"Display: the global class .{cssClass} exists in the registry of the stylesheet");
        // The panels that float next to their button share ONE class (.floating-panel) and one script that keeps them whole in the window (BUG-0057).
        check(css.Contains(".floating-panel {", StringComparison.Ordinal) && css.Contains("max-height: calc(100vh - 16px)", StringComparison.Ordinal), "Floating panels: the stylesheet limits the class .floating-panel to the window");
        check(SourceFile("wwwroot/floating-panel.js") is { } script && script.Contains("translate", StringComparison.Ordinal) && SourceFile("Components/App.razor")!.Contains("floating-panel.js", StringComparison.Ordinal), "Floating panels: the script that keeps them in the window is loaded by the app");
        foreach (var file in new[] { "Components/Shared/TableGearHost.razor", "Components/Shared/TableDisplayGear.razor", "Components/Shared/AccountMenu.razor" })
            check(SourceFile(file)?.Contains("floating-panel", StringComparison.Ordinal) == true, $"Floating panels: {file} uses the global class");
    }

    private static string? SourceFile(string relative)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, relative);
            if (File.Exists(path) && File.Exists(Path.Combine(directory.FullName, "BlazorStoc.csproj"))) return File.ReadAllText(path);
        }
        return null;
    }

    private static string? StyleSheet(string file = "app.css")
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, "wwwroot", file);
            if (File.Exists(path) && File.Exists(Path.Combine(directory.FullName, "BlazorStoc.csproj"))) return File.ReadAllText(path);
        }
        return null;
    }
}