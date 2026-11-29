namespace BlazorStoc.Services;

// The permission catalog: every module of the application and the actions a user type can be given on it. A permission key is "module.action".
// The configuration screen (Setari -> Tipuri de utilizatori) is generated from this list, so a new module appears there by being added here.
// UserDefault marks what the system type "Utilizator" has (what every non-administrator could do before user types existed); the
// administrator type always has every key.
public sealed record PermissionAction(string Id, string Label, bool UserDefault = true);

public sealed record PermissionModule(string Id, string Title, string Group, IReadOnlyList<PermissionAction> Actions)
{
    public string Key(string action) => Permissions.Key(Id, action);
}

public static class Permissions
{
    public const string View = "view";
    public const string Add = "add";
    public const string Edit = "edit";
    public const string Delete = "delete";
    public const string Export = "export";

    public static string Key(string module, string action) => $"{module}.{action}";

    // noun: what is added, edited or deleted, when the module name alone would be ambiguous (the products, not their stock movements).
    private static PermissionAction[] Crud(bool export = false, bool admin = false, string noun = "")
    {
        var suffix = noun.Length == 0 ? "" : " " + noun;
        var actions = new List<PermissionAction>
        {
            new(View, "Vizualizare", !admin), new(Add, "Adaugare" + suffix, !admin), new(Edit, "Editare" + suffix, !admin), new(Delete, "Stergere" + suffix, !admin)
        };
        if (export) actions.Add(new(Export, "Export", !admin));
        return [.. actions];
    }

    private static PermissionAction[] Plus(PermissionAction[] actions, PermissionAction extra) => [.. actions, extra];

    public static readonly IReadOnlyList<PermissionModule> Modules =
    [
        new("stoc", "Stoc (lista de produse, cantitati, intrari si iesiri)", "Produse", [new(View, "Vizualizare stoc"), new("intrare", "Intrare in stoc"), new("iesire", "Iesire din stoc"), new("modificare", "Modificare / stergere miscare"), new("stornare", "Stornare / returnare"), new("minim", "Setare stoc minim"), new("rezervare", "Rezervare produse pentru proiect")]),
        new("produse", "Produse (adaugare / modificare in lista de stoc)", "Produse", [new(Add, "Adaugare produs"), new(Edit, "Editare produs"), new(Delete, "Stergere produs"), new(Export, "Export")]),
        new("preluare-factura", "Preluare factura", "Produse", [new(View, "Vizualizare"), new(Add, "Preluare in stoc")]),
        new("iesire-multipla", "Iesire multipla", "Produse", [new(View, "Vizualizare"), new(Add, "Efectuare iesire")]),
        new("export-consum", "Export consum", "Produse", [new(View, "Vizualizare"), new(Export, "Export")]),
        new("inventar", "Generare situatie inventar", "Inventar", [new(View, "Vizualizare"), new(Export, "Export")]),
        new("inventar-preluare", "Preluare inventar", "Inventar", [new(View, "Vizualizare"), new(Add, "Preluare inventar")]),
        new("categorii", "Categorii", "Administrare", Crud()),
        new("beneficiari", "Beneficiari", "Administrare", Plus(Crud(export: true), new PermissionAction("validare", "Validare beneficiari ActivityApp", false))),
        new("furnizori", "Furnizori", "Administrare", Crud()),
        new("facturi", "Facturi", "Administrare", Crud(export: true)),
        new("vehicule", "Vehicule", "Administrare", Crud()),
        new("oferte", "Oferte", "Oferte", Plus(Crud(export: true), new PermissionAction("sabloane", "Sabloane de oferta"))),
        new("mentenanta", "Mentenanta", "Mentenanta", Plus(Plus(Crud(export: true), new PermissionAction("contracte", "Activare contracte")), new PermissionAction("validare", "Validare tichete ActivityApp", false))),
        new("analize-risc", "Analize de risc", "Analize de risc", Crud()),
        // Tasks given to users on a beneficiary (Modules/Tasks): the administrator has them all; a user of any type sees and works on the tasks addressed to them without a key.
        new("taskuri", "Taskuri utilizatori", "Administrare", Crud(admin: true, noun: "task")),
        // Timesheet (Modules/Pontaj): the operator who fills in the timesheets from the sheets of the employees; the administrator has every key, a user type is given them explicitly.
        new("pontaj", "Pontaj (operator pontaj)", "Pontaj", Crud(export: true, admin: true, noun: "pontaj")),
        new("elcomtur", "Balante Elcomtur", "Administrare", [new(View, "Vizualizare balante", false), new("import", "Preluare date Elcomtur", false)]),
        new("notificari", "Notificari", "Notificari", [new(View, "Vizualizare"), new(Edit, "Marcare / rezolvare")]),
        new("setari-facturi", "Setari: Facturi (sabloane)", "Setari", [new(View, "Vizualizare"), new(Add, "Creare sablon"), new(Edit, "Modificare sablon"), new(Delete, "Stergere sablon", false)]),
        new("setari-import-activityapp", "Setari: Preluare tichete ActivityApp", "Setari", [new(View, "Vizualizare", false), new(Edit, "Modificare setari si tipuri", false), new("run", "Rulare import", false), new("reset", "Resetare import", false)]),
        new("setari-import-elcomtur", "Setari: Preluare automata Elcomtur", "Setari", [new(View, "Vizualizare", false), new(Edit, "Modificare setari", false), new("run", "Verificare / preluare la cerere", false)]),
        new("setari-import-espstoc", "Setari: Preluare stoc ESPStoc", "Setari", [new(View, "Vizualizare", false), new("run", "Analiza si aplicare (punct zero)", false)]),
        new("setari-anaf", "Setari: Preluare date ANAF", "Setari", [new(View, "Vizualizare", false), new(Edit, "Modificare", false)]),
        new("setari-notificari", "Setari: Notificari", "Setari", [new(View, "Vizualizare", false), new(Edit, "Modificare", false)]),
        new("setari-harta", "Setari: Harta", "Setari", [new(View, "Vizualizare", false), new(Edit, "Modificare", false)]),
        new("setari-backup", "Setari: Backup", "Setari", [new(View, "Vizualizare", false), new(Edit, "Modificare setari", false), new("backup", "Efectuare backup", false), new("restore", "Restaurare", false)]),
        new("setari-module", "Setari: Module", "Setari", [new(View, "Vizualizare", false), new("retry", "Reincercare modul", false), new("toggle", "Oprire / pornire modul", false)]),
        new("setari-jurnal", "Setari: Jurnal activitate", "Setari", [new(View, "Vizualizare", false), new(Edit, "Modificare", false)]),
        new("setari-bug-raport", "Setari: Rapoarte erori", "Setari", [new(View, "Vizualizare", false), new(Edit, "Schimbare stare / stergere raport", false), new(Export, "Export ZIP", false)]),
        new("setari-propuneri", "Setari: Propuneri", "Setari", [new(View, "Vizualizare", false), new(Edit, "Schimbare stare / raspuns / stergere propunere", false), new(Export, "Export ZIP", false)]),
        new("setari-server-pachete", "Setari: Server de pachete (dezvoltare)", "Setari", [new(View, "Vizualizare", false), new(Edit, "Modificare setari", false), new("run", "Trimitere / sincronizare / preluare pachete", false)]),
        new("setari-anunturi", "Setari: Anunturi", "Setari", [new(View, "Vizualizare", false), new(Edit, "Creare / modificare / publicare / stergere anunt", false)]),
        new("setari-actualizare", "Setari: Actualizare aplicatie", "Setari", [new(View, "Vizualizare", false), new("apply", "Incarcare si aplicare pachet de actualizare", false)]),
        new("utilizatori", "Utilizatori", "Administrare sistem", Crud(admin: true)),
        new("tipuri-utilizatori", "Tipuri de utilizatori", "Administrare sistem", Crud(admin: true)),
        new("nomenclator", "Nomenclator", "Administrare sistem", Crud(admin: true)),
        new("jurnal", "Jurnal activitate", "Administrare sistem", [new(View, "Vizualizare", false), new(Export, "Export", false)])
    ];

    public static IReadOnlyList<string> AllKeys { get; } = [.. Modules.SelectMany(module => module.Actions.Select(action => module.Key(action.Id)))];

    // What the system type "Utilizator" starts with: the current rights of a non-administrator.
    public static IReadOnlyList<string> DefaultUserKeys { get; } =
        [.. Modules.SelectMany(module => module.Actions.Where(action => action.UserDefault).Select(action => module.Key(action.Id)))];

    // The keys of a module that change or hand out something (every action but viewing).
    public static IReadOnlyList<string> WriteKeys(string module) =>
        Modules.Single(item => item.Id == module).Actions.Where(action => action.Id != View).Select(action => Key(module, action.Id)).ToArray();

    // Hard prerequisites between permissions: a key listed here is useless (or would escalate through the workflow) without the keys it needs.
    // Never granted automatically: the configuration screen reports what is missing and the save is refused until the administrator grants it.
    public static readonly IReadOnlyDictionary<string, string[]> Requires = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["preluare-factura.add"] = ["facturi.add"],
        ["facturi.add"] = ["furnizori.view"],
        // The validation of a ticket records or removes interventions of the register.
        ["mentenanta.validare"] = ["mentenanta.add", "mentenanta.delete"],
        // Accepting a beneficiary of ActivityApp creates or changes the beneficiary.
        ["beneficiari.validare"] = ["beneficiari.add", "beneficiari.edit"],
        // The tasks are listed and created per beneficiary (search of the beneficiary, link to the page).
        ["taskuri.view"] = ["beneficiari.view"],
        // The import shows its result (the balances) to who runs it.
        ["elcomtur.import"] = ["elcomtur.view", "beneficiari.view"]
    };

    private static string Label(string key)
    {
        foreach (var module in Modules)
            foreach (var action in module.Actions)
                if (module.Key(action.Id) == key) return $"{module.Title} - {action.Label}";
        return key;
    }

    // What is granted without what it requires, as readable messages (empty when consistent).
    public static IReadOnlyList<string> MissingRequirements(IEnumerable<string> keys)
    {
        var set = Normalize(keys).ToHashSet(StringComparer.Ordinal);
        return [.. Requires.Where(pair => set.Contains(pair.Key)).SelectMany(pair => pair.Value.Where(need => !set.Contains(need))
            .Select(need => $"„{Label(pair.Key)}” necesită „{Label(need)}”."))];
    }

    public static bool IsKnown(string key) => AllKeys.Contains(key, StringComparer.Ordinal);

    // Modules reserved to the administrator: never offered to, saved for, or honoured for any other user type.
    public static readonly IReadOnlySet<string> AdminOnlyModules = new HashSet<string>(StringComparer.Ordinal) { "setari-anaf", "setari-backup", "setari-module", "setari-actualizare", "setari-bug-raport", "setari-propuneri", "setari-server-pachete", "setari-anunturi", "setari-import-activityapp", "setari-import-elcomtur", "setari-import-espstoc", "setari-jurnal" };

    public static bool IsAdminOnly(string key) => AdminOnlyModules.Contains(key[..Math.Max(key.IndexOf('.'), 0)]);
    /// <summary>The keys of the reports of errors and of the proposals of Setari -> Dezvoltare: honoured only for the accounts marked as developers (Utilizatori).</summary>
    public static bool IsDeveloperOnly(string key) => key.StartsWith("setari-bug-raport.", StringComparison.Ordinal) || key.StartsWith("setari-propuneri.", StringComparison.Ordinal) || key.StartsWith("setari-anunturi.", StringComparison.Ordinal) || key.StartsWith("setari-server-pachete.", StringComparison.Ordinal);

    // Every key a type other than the administrator may hold.
    public static IReadOnlyList<string> GrantableKeys { get; } = [.. AllKeys.Where(key => !IsAdminOnly(key))];

    // Consistency: any action on a module implies viewing it, and unknown keys are dropped. Returns the keys in catalog order.
    public static IReadOnlyList<string> Normalize(IEnumerable<string> keys)
    {
        var set = keys.Where(key => IsKnown(key) && !IsAdminOnly(key)).ToHashSet(StringComparer.Ordinal);
        foreach (var module in Modules)
            if (module.Actions.Any(action => set.Contains(module.Key(action.Id))) && module.Actions.Any(action => action.Id == View))
                set.Add(module.Key(View));
        return [.. AllKeys.Where(set.Contains)];
    }
}
