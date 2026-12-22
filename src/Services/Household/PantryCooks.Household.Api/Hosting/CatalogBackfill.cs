using PantryCooks.Household.Domain.Facade;

namespace PantryCooks.Household.Api.Hosting;

/// <summary>
/// Fills Household's copy of Catalog's aisles and ingredients from Catalog's internal reads when the service starts
/// (SL-04, RP.5.4), so an ingredient whose event the broker lost, or every one the starter catalogue loaded before
/// Household subscribed, is in the copy anyway. Each is applied by the rule an event is.
/// </summary>
/// <remarks>
/// <para>
/// Behind startup: the service answers meanwhile and does not wait for Catalog. Until it has run, a line whose ingredient
/// the copy does not hold yet is in "Other", which is never hidden.
/// </para>
/// <para>
/// Then it reads the aisles again every <see cref="AisleRefresh"/>, because no event announces an aisle: Catalog's aisles
/// change with a Catalog release, and an ingredient placed in an aisle the copy does not know yet is in "Other" until
/// the next read.
/// </para>
/// </remarks>
internal sealed partial class CatalogBackfill(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<CatalogBackfill> logger) : BackgroundService
{
    private static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LongestDelay = TimeSpan.FromMinutes(1);

    /// <summary>How often the aisles are read again once the copy is filled.</summary>
    internal static readonly TimeSpan AisleRefresh = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delay = FirstDelay;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var changed = await scope.ServiceProvider.GetRequiredService<ICatalogCopyFacade>()
                    .BackfillAsync(stoppingToken).ConfigureAwait(false);

                LogFilled(logger, changed);
                await RefreshAislesAsync(stoppingToken).ConfigureAwait(false);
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

    private async Task RefreshAislesAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(AisleRefresh, time, stoppingToken).ConfigureAwait(false);
                await using var scope = scopes.CreateAsyncScope();
                var changed = await scope.ServiceProvider.GetRequiredService<ICatalogCopyFacade>()
                    .RefreshAislesAsync(stoppingToken).ConfigureAwait(false);
                if (changed > 0)
                {
                    LogAislesChanged(logger, changed);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // A failed refresh is tried again at the next one; the copy it has stays.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogRefreshFailed(logger, exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Catalog's aisles were read again; {Changed} changed.")]
    private static partial void LogAislesChanged(ILogger logger, int changed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Catalog's aisles could not be read again; the copy stays as it was.")]
    private static partial void LogRefreshFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "The copy of Catalog's aisles and ingredients is filled; {Changed} changed.")]
    private static partial void LogFilled(ILogger logger, int changed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The copy of Catalog's aisles and ingredients could not be filled yet; trying again in {Delay}.")]
    private static partial void LogRetrying(ILogger logger, Exception exception, TimeSpan delay);
}
