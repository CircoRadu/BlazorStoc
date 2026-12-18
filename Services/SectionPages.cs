namespace BlazorStoc.Services;

/// <summary>A child of a section of the main menu, as a tile of the page of the section.</summary>
public sealed record SectionChild(string Title, string Href, string Icon, string Permission, string ModuleId = "", bool AdminOnly = false)
{
    public string Policy => "perm:" + Permission;
}

/// <summary>A section of the main menu that has children (Produse, Inventar, Pontaj, Administrare): its page (/sectiune/{slug}) shows one tile for each child.</summary>
public sealed record SectionPage(string Slug, string Title, IReadOnlyList<SectionChild> Children)
{
    public string Href => SectionPages.HrefOf(Slug);
}

public static class SectionPages
{
    public const string Prefix = "/sectiune/";

    public static string HrefOf(string slug) => Prefix + slug;

    // The children of the sections that are in the catalog of the menu come from it (the same titles, icons and permissions as the tiles of the main page); Pontaj is not in the catalog.
    private static SectionChild[] FromCatalog(string group) =>
        [.. MenuCatalog.Entries.Where(entry => entry.Group == group && entry.Kind == MenuEntryKind.Menu)
            .Select(entry => new SectionChild(entry.Title, entry.Href, entry.Icon, entry.Permission, entry.Key == "administrare.taskuri" ? BlazorStoc.Modules.Tasks.TasksModule.ModuleId : entry.ModuleId, entry.AdminOnly))];

    public static readonly IReadOnlyList<SectionPage> All =
    [
        new("produse", "Produse", FromCatalog("Produse")),
        new("facturi", "Facturi", FromCatalog("Facturi")),
        new("inventar", "Inventar", FromCatalog("Inventar")),
        new("pontaj", "Pontaj",
        [
            new("Pontaj lunar", "/pontaj", "◷", "pontaj.view", BlazorStoc.Modules.Pontaj.PontajModule.ModuleId),
            new("Sold angajat", "/pontaj/solduri", "⚖", "pontaj.view", BlazorStoc.Modules.Pontaj.PontajModule.ModuleId),
            new("Foi de pontaj", "/pontaj/foi", "▤", "pontaj.view", BlazorStoc.Modules.Pontaj.PontajModule.ModuleId),
            new("Situație bonuri de masă", "/pontaj/bonuri-masa", "🍽", "pontaj.view", BlazorStoc.Modules.Pontaj.PontajModule.ModuleId),
            new("Nomenclatoare", HrefOf("pontaj-nomenclatoare"), "☰", "pontaj.view", BlazorStoc.Modules.Pontaj.PontajModule.ModuleId)
        ]),
        new("pontaj-nomenclatoare", "Nomenclatoare pontaj",
        [
            new("Angajați", "/pontaj/angajati", "♙", "pontaj.view", BlazorStoc.Modules.Pontaj.PontajModule.ModuleId),
            new("Tipuri de zile", "/pontaj/tipuri-zile", "◧", "pontaj.view", BlazorStoc.Modules.Pontaj.PontajModule.ModuleId),
            new("Zile nelucrătoare", "/pontaj/zile-nelucratoare", "☼", "pontaj.view", BlazorStoc.Modules.Pontaj.PontajModule.ModuleId)
        ]),
        new("administrare", "Administrare", FromCatalog("Administrare"))
    ];

    /// <summary>The slug of the section whose page is at this path (/sectiune/pontaj gives "pontaj"), or empty.</summary>
    public static string SlugOf(string path) =>
        path.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) && Find(path[Prefix.Length..].Trim('/')) is { } section ? section.Slug : "";

    public static SectionPage? Find(string? slug) => All.FirstOrDefault(section => string.Equals(section.Slug, slug, StringComparison.OrdinalIgnoreCase));
}
