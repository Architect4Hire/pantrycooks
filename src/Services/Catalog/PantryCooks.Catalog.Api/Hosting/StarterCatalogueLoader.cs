using PantryCooks.Catalog.Domain.Facade;

namespace PantryCooks.Catalog.Api.Hosting;

/// <summary>
/// Loads the embedded starter catalogue (RP.0.9) and starter taxonomy (RP.1.6) behind startup, each once per version.
/// The service answers meanwhile, and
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
                var starter = scope.ServiceProvider.GetRequiredService<IStarterCatalogueFacade>();
                await starter.ImportEmbeddedAsync(stoppingToken).ConfigureAwait(false);

                // The diet review answers the starter ingredients, so it follows them (RP.1.9).
                await starter.ImportStarterDietsAsync(stoppingToken).ConfigureAwait(false);

                // So does the measure review (RP.2.2).
                await starter.ImportStarterMeasuresAsync(stoppingToken).ConfigureAwait(false);

                // Each is loaded once per version and finds itself loaded on a retry, so a failure in the second
                // retries both without doing the first twice.
                await starter.ImportStarterTaxonomyAsync(stoppingToken).ConfigureAwait(false);

                // The starter hubs' words belong to the starter terms, so they follow them (RP.4.5).
                await starter.ImportStarterHubCopyAsync(stoppingToken).ConfigureAwait(false);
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
