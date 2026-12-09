namespace BlazorStoc.Services;

// Test view of a module: a module in test view is visible and usable only by the accounts marked as developers (Setari -> Utilizatori -> Dezvoltatori, the flag is_developer of the
// account), whatever their user type: an administrator who is a developer sees it, an administrator who is not does not. For everyone else the keys of the module are taken out of
// the permissions where they are resolved (MariaUserPermissions), so its menu entry, its pages, its repository calls and its endpoints all refuse together (they all ask for a key
// of the module). The set of test-view modules is filled by ModuleRegistry.Add and changed from Setari -> Module; the permission module key is the module id.
public static class TestView
{
    private static readonly object Gate = new();
    private static HashSet<string> modules = new(StringComparer.Ordinal);
    private static int version;

    /// <summary>Changes whenever the set changes: the cached permissions of the users are read again.</summary>
    public static int Version { get { lock (Gate) return version; } }

    public static void Mark(string moduleId, bool testView)
    {
        lock (Gate)
        {
            var copy = new HashSet<string>(modules, StringComparer.Ordinal);
            if (testView) copy.Add(moduleId); else copy.Remove(moduleId);
            modules = copy;
            version++;
        }
    }

    public static bool IsTestView(string moduleId) { lock (Gate) return modules.Contains(moduleId); }

    /// <summary>The keys without those of the modules in test view, unless the account is a developer.</summary>
    public static IReadOnlySet<string> Apply(IReadOnlySet<string> keys, bool developer)
    {
        HashSet<string> current;
        lock (Gate) current = modules;
        if (developer || current.Count == 0) return keys;
        return keys.Any(key => current.Contains(ModuleOf(key))) ? keys.Where(key => !current.Contains(ModuleOf(key))).ToHashSet(StringComparer.Ordinal) : keys;
    }

    private static string ModuleOf(string key) => key[..Math.Max(key.IndexOf('.'), 0)];
}
