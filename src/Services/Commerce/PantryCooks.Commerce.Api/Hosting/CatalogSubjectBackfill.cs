using PantryCooks.Commerce.Domain.Facade;

namespace PantryCooks.Commerce.Api.Hosting;

/// <summary>
/// Fills Commerce's copy of Catalog's equipment and ingredients when the service starts (RP.4.6), so one that existed
/// before Commerce subscribed, or whose event the broker lost, is there anyway. Applied by the rule an event is.
/// </summary>
/// <remarks>
/// Behind startup: the service answers meanwhile and does not wait for Catalog (<c>.claude/rules/services.md</c>,
/// "Operation"). Until it has run, the desk's picker offers what the copy holds and a recipe page shows no link it
/// cannot place.
/// </remarks>
internal sealed partial class CatalogSubjectBackfill(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<CatalogSubjectBackfill> logger) : BackgroundService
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
                LogFilled(logger, await scope.ServiceProvider.GetRequiredService<ICatalogSubjectFacade>()
                    .BackfillAsync(stoppingToken).ConfigureAwait(false));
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Commerce's copy of Catalog is filled; {Changed} pieces of equipment and ingredients changed.")]
    private static partial void LogFilled(ILogger logger, int changed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Commerce's copy of Catalog could not be filled yet; trying again in {Delay}.")]
    private static partial void LogRetrying(ILogger logger, Exception exception, TimeSpan delay);
}
