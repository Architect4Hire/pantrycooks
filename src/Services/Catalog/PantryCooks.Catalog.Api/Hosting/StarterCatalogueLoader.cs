using PantryCooks.Catalog.Domain.Facade;

namespace PantryCooks.Catalog.Api.Hosting;

/// <summary>
/// Loads the embedded starter catalogue behind startup, once per version (RP.0.9). The service answers meanwhile, and
/// while the database cannot be reached it keeps trying with backoff rather than failing to start
/// (<c>.claude/rules/services.md</c>, "Operation"). Several instances may try at once: one loads it, and the others
/// find it loaded.
/// </summary>
internal sealed partial class StarterCatalogueLoader(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<StarterCatalogueLoader> logger) : BackgroundService
{
    private static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LongestDelay = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delay = FirstDelay;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IStarterCatalogueFacade>().ImportEmbeddedAsync(stoppingToken).ConfigureAwait(false);
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // A failure here is retried, never allowed to stop the host.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogRetrying(logger, exception, delay);
            }

            await Task.Delay(delay, time, stoppingToken).ConfigureAwait(false);
            delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, LongestDelay.Ticks));
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The starter catalogue could not be loaded yet; trying again in {Delay}.")]
    private static partial void LogRetrying(ILogger logger, Exception exception, TimeSpan delay);
}
