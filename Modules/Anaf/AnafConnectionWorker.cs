using BlazorStoc.Services;

namespace BlazorStoc.Modules.Anaf;

// Keeps the sign-in to ANAF alive: a week before the access token ends it is renewed with the refresh token (twice a day it is looked at), so a lost sign-in
// (renewal refused, token unreadable, no refresh token) is found and shown to the administrators in the banner long before a pickup needs it.
public sealed class AnafConnectionWorker(IServiceScopeFactory scopes, ModuleRegistry modules, ILogger<AnafConnectionWorker> logger) : BackgroundService
{
    public TimeSpan Tick { get; init; } = TimeSpan.FromHours(12);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken).ConfigureAwait(false);
            using var timer = new PeriodicTimer(Tick);
            do { await CheckAsync(stoppingToken).ConfigureAwait(false); }
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) { }
    }

    public async Task CheckAsync(CancellationToken cancellationToken)
    {
        if (!modules.IsAvailable(AnafModule.ModuleId)) return;
        try
        {
            using var scope = scopes.CreateScope();
            var service = ActivatorUtilities.CreateInstance<AnafAuthService>(scope.ServiceProvider, new PickupSystemAccess("Sistem (reînnoire ANAF)", AccessRoles.Administrator));
            await service.RenewAheadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (AnafException exception) { logger.LogWarning("The ANAF sign-in could not be renewed ahead of time: {Message}", exception.Message); }
        catch (Exception exception) when (exception is not OperationCanceledException) { logger.LogError(exception, "The ANAF sign-in check failed"); }
    }
}

