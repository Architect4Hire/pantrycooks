using Microsoft.Extensions.Options;
using PantryCooks.Search.Domain.Facade;
using PantryCooks.Search.Domain.Managers.Home;

namespace PantryCooks.Search.Worker.Hosting;

/// <summary>
/// Works out the home page's trending row, on a schedule, from Search's copy of Recipes' view leaderboard (RP.1.17,
/// PC-203).
/// </summary>
/// <remarks>
/// <para>
/// In the Worker, which is where the prompt puts it: ranking is a pass over the leaderboard, so a visitor's request
/// reads the row the pass wrote and does no arithmetic of its own.
/// </para>
/// <para>
/// A pass costs one short transaction. It runs a little after the index has had its chance to bootstrap, and then
/// every fifteen minutes: the leaderboard itself only changes when Recipes publishes a new snapshot (hourly), and a
/// pass between two of them simply re-weighs the same counts as the recipes in them age. A failed pass is logged
/// and the next one runs; the row the last pass wrote stays on the page meanwhile.
/// </para>
/// </remarks>
internal sealed partial class TrendingSweep(
    IServiceScopeFactory scopes,
    TimeProvider time,
    IOptions<TrendingOptions> options,
    ILogger<TrendingSweep> logger) : BackgroundService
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
                var placed = await scope.ServiceProvider.GetRequiredService<ITrendingFacade>()
                    .RankAsync(stoppingToken).ConfigureAwait(false);

                if (placed > 0)
                {
                    LogRanked(logger, placed);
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

    [LoggerMessage(Level = LogLevel.Information, Message = "The trending row was worked out: {Placed} recipes.")]
    private static partial void LogRanked(ILogger logger, int placed);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The trending row could not be worked out; the last one stands and the next pass tries again.")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "The trending pass is switched off; the last row stands.")]
    private static partial void LogDisabled(ILogger logger);
}
