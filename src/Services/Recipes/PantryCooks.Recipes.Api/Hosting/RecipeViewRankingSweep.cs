using Microsoft.Extensions.Options;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Managers.Views;

namespace PantryCooks.Recipes.Api.Hosting;

/// <summary>
/// Publishes, on a schedule, how often each of the most-viewed published recipes was looked at over the last week
/// (RP.1.17, PC-202): the read model Search's trending row is ranked on.
/// </summary>
/// <remarks>
/// <para>
/// Recipes is the service that serves a recipe page, so its own funnel is where a view is counted; each service holds
/// its own rows and no query crosses a schema (RP.0.11, PC-73, PC-81), so the count is published rather than queried.
/// </para>
/// <para>
/// Hourly, and the first pass a short while after the service starts, because a home page's first row goes stale in
/// hours, not minutes, and a snapshot costs a read of a week of funnel rows. Trending moves slowly enough that the
/// pass need not: more often would read the same week again for almost the same answer.
/// </para>
/// <para>
/// A failed pass is logged and the next one counts the same window again; it is never allowed to stop the host, and
/// a window nobody viewed publishes nothing.
/// </para>
/// </remarks>
internal sealed partial class RecipeViewRankingSweep(
    IServiceScopeFactory scopes,
    TimeProvider time,
    IOptions<RecipeViewRankingOptions> options,
    ILogger<RecipeViewRankingSweep> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            LogDisabled(logger);
            return;
        }

        var delay = options.Value.FirstDelay;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(delay, time, stoppingToken).ConfigureAwait(false);

                await using var scope = scopes.CreateAsyncScope();
                var named = await scope.ServiceProvider.GetRequiredService<IRecipeViewRankingFacade>()
                    .PublishRankingAsync(stoppingToken).ConfigureAwait(false);

                if (named > 0)
                {
                    LogPublished(logger, named);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // A failure here is retried at the next pass, never allowed to stop the host.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogFailed(logger, exception);
            }

            delay = options.Value.Interval;
        }
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "The week's most-viewed recipes were published: {Named} recipes.")]
    private static partial void LogPublished(ILogger logger, int named);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The recipe view ranking could not be published; it runs again at its next pass.")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "The recipe view ranking is switched off; Search's trending row stands where it is.")]
    private static partial void LogDisabled(ILogger logger);
}
