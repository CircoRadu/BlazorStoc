using BlazorStoc.Services;

namespace BlazorStoc.Modules.EFactura;

// The RO-eFactura module: the list of the invoices received through RO-eFactura (SPV), their download from ANAF (once each, kept on the disk), the view / PDF / CSV, the pickup
// of an invoice into "Preluare factura", the background pickup job and the register of excluded issuers. The sign-in to ANAF (tokens, key and secret) stays with the ANAF module
// (IAnafAuthService); without it the list is made from the local archive. Introduced in test view: visible only to the developers until it is released to everyone.
public sealed class EFacturaModule : IModule
{
    public const string ModuleId = "efactura";

    public string Id => ModuleId;
    public string Name => "Preluare RO-eFactura";
    public Version Version { get; } = new(1, 8, 1);
    public IReadOnlyList<ModuleNavItem> Nav { get; } = [];
    public bool TestView => false;   // launched live (0.6.62): every account with the efactura permissions sees the pickup page

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IAnafEFacturaService>(provider => new GuardedAnafEFacturaService(
            ActivatorUtilities.CreateInstance<AnafEFacturaService>(provider), provider.GetRequiredService<ModuleRegistry>()));
        services.AddSingleton<EFacturaPickupJob>(provider => new EFacturaPickupJob(provider.GetRequiredService<IServiceScopeFactory>(), provider.GetRequiredService<IConfiguration>(), provider.GetRequiredService<ILogger<EFacturaPickupJob>>(), provider.GetService<BlazorStoc.Services.Update.UpdateCoordinator>()));
        services.AddSingleton<IPickupGuard>(provider => provider.GetRequiredService<EFacturaPickupJob>());
        services.AddSingleton<Microsoft.Extensions.Hosting.IHostedService>(provider => provider.GetRequiredService<EFacturaPickupJob>());
        services.AddScoped<IEFacturaExclusions, MariaEFacturaExclusions>();
    }

    public void RegisterUnavailable(IServiceCollection services)
    {
        services.AddScoped<IAnafEFacturaService, UnavailableAnafEFacturaService>();
        services.AddScoped<IEFacturaExclusions, UnavailableEFacturaExclusions>();
    }
}
