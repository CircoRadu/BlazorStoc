using BlazorStoc.Services;

namespace BlazorStoc.Modules.PackageServer;

// The package server module (docs/PROPUNERE_SERVER_PACHETE.md): the connection settings (Setari -> Dezvoltare -> Server de pachete), the client of the server (tools/BlazorStoc.PackageServer), the
// sending of the packages of proposals and bug reports with its queue and worker, the tables of the packages on the server with their download and taking over, and the manual check of the server
// for a newer version in Setari -> Actualizare. It does not change what the proposals and bug report modules keep: they only tell it (IPackageSyncHook) when an item is saved or deleted.
public sealed class PackageServerModule : IModule
{
    public const string ModuleId = "server-pachete";

    public string Id => ModuleId;
    public string Name => "Server de pachete";
    public Version Version { get; } = new(1, 3, 0);
    // The screens are in Setari (Dezvoltare, Actualizare); the module has no menu entry.
    public IReadOnlyList<ModuleNavItem> Nav { get; } = [];

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IPackageServerSettingsStore, MariaPackageServerSettingsStore>();
        services.AddScoped<PackageServerSettingsService>();
        services.AddScoped<PackageServerClient>();
        services.AddScoped<DevMachineKeyService>();
        services.AddScoped<IDevMachineKeyStore, MariaDevMachineKeyStore>();
        services.AddScoped<TrustStatementService>();
        services.AddScoped<IPackageQueueStore, MariaPackageQueueStore>();
        services.AddSingleton<PackageSyncSignal>();
        services.AddScoped<PackageSyncService>();
        services.AddScoped<IPackageSyncHook>(provider => provider.GetRequiredService<PackageSyncService>());
        services.AddScoped<IPackageUpload>(provider => provider.GetRequiredService<PackageSyncService>());
        services.AddScoped<PackageImportService>();
        services.AddScoped<IUpdatePackageChecker, ApplicationUpdateChecker>();
        services.AddScoped<ServerUpdateService>();
        services.AddHostedService<PackageSyncWorker>();
    }
}
