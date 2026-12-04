using BlazorStoc.Services;

namespace BlazorStoc.Modules.Pontaj;

// The timesheet module: the register of employees (apart from the application users), the editable register of day types, the monthly timesheet filled in by an operator,
// the balances (days to recover, days worked extra) and the printable / PDF timesheets. Nothing else depends on it, so a failure here does not reach the other modules.
public sealed class PontajModule : IModule
{
    public const string ModuleId = "pontaj";

    public string Id => ModuleId;
    public string Name => "Pontaj";
    public Version Version { get; } = new(1, 15, 6);
    // The entry is a collapsible section of its own in MainLayout (with the pages of the module as children); no item of the flat list here.
    public IReadOnlyList<ModuleNavItem> Nav { get; } = [];
    // Introduced in test view: visible only to the developers (accounts marked as developer) until the administrator takes it out (Setari -> Module, switch "Test view").
    public bool TestView => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IPontajRepository>(provider => ActivatorUtilities.CreateInstance<MariaPontajRepository>(provider));
        services.AddSingleton<IPontajSheetPdfWriter, PontajSheetPdfWriter>();
    }
}
