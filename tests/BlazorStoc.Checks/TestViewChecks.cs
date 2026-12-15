using BlazorStoc.Modules;
using BlazorStoc.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BlazorStoc.Checks;

// Test view of a module: only the accounts marked as developers keep its permission keys (whatever their user type); the module is marked when it is registered.
public static class TestViewChecks
{
    private sealed class BetaModule : IModule
    {
        public string Id => "beta-test";
        public string Name => "Beta";
        public Version Version { get; } = new(0, 1, 0);
        public IReadOnlyList<ModuleNavItem> Nav { get; } = [];
        public bool TestView => true;
        public void Register(IServiceCollection services, IConfiguration configuration) { }
    }

    public static Task RunAsync(Action<bool, string> check)
    {
        var registry = new ModuleRegistry();
        registry.Add(new BetaModule(), new ServiceCollection(), new ConfigurationBuilder().Build());
        try
        {
            IReadOnlySet<string> keys = new HashSet<string> { "beta-test.view", "beta-test.add", "stoc.view" };
            // RO-eFactura was launched live (0.6.62): it is no longer declared in test view, so its keys belong to every account that has them.
            check(!new BlazorStoc.Modules.EFactura.EFacturaModule().TestView, "Test view: the RO-eFactura module is launched live (not in test view)");
            check(registry.IsTestView("beta-test") && !registry.IsTestView("vehicule"), "Test view: the registry knows which modules are in test view");
            var others = TestView.Apply(keys, developer: false);
            check(!others.Contains("beta-test.view") && !others.Contains("beta-test.add") && others.Contains("stoc.view"), "Test view: an account that is not a developer loses the keys of the module and keeps the others");
            check(TestView.Apply(keys, developer: true).Contains("beta-test.view") && TestView.Apply(keys, developer: true).Contains("beta-test.add"), "Test view: a developer keeps the keys of the module (whatever the user type, the administrator too)");
            var before = TestView.Version;
            TestView.Mark("beta-test", false);
            check(TestView.Version != before && TestView.Apply(keys, developer: false).Contains("beta-test.view"), "Test view: a module taken out of test view is visible to everyone again, and the cached permissions are read again");
        }
        finally { TestView.Mark("beta-test", false); }
        return Task.CompletedTask;
    }
}
