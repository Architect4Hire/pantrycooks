using Microsoft.Extensions.Options;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Community.Domain.Managers.Reviews;

namespace PantryCooks.Community.Api.Hosting;

/// <summary>
/// Reconciles every recipe's rating figures with its own rows, on a schedule (CM-03, RP.3.7): the restriction's
/// "reconciled nightly".
/// </summary>
/// <remarks>
/// <para>
/// A rating moves the figures by a delta, in one arithmetic <c>UPDATE</c> inside the rating's own transaction, so
/// two cooks rating at once cannot lose each other's star. That is exact and it is no proof against a row repaired
/// by hand, a bug in a later change, or a restore from a backup — and the figure it would be wrong about is the one
/// on every card of that recipe. A pass recomputes the count and the sum from the rows, puts right what had drifted,
/// and publishes the recipe's event again, because every consumer has been drawing the wrong figure.
/// </para>
/// <para>
/// In the Api, because Community has no Worker, as Recipes keeps <c>TagRefreshSweep</c> in its own
/// (<c>.claude/rules/aspire.md</c>: a Worker is for work that needs its own host). A pass is a page of recipes, each
/// in a short transaction of its own, so a long-neglected table is put right in steps and a failure costs one recipe
/// rather than the pass. A failed pass is logged and the next one runs.
/// </para>
/// </remarks>
internal sealed partial class RatingReconcileSweep(
    IServiceScopeFactory scopes,
    TimeProvider time,
    IOptions<CommunityReviewOptions> options,
    ILogger<RatingReconcileSweep> logger) : BackgroundService
{
    /// <summary>A little after the service has started, so the first pass does not race the fill of the copy.</summary>
    private static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(3);

    /// <summary>
    /// How often a pass runs. "Nightly" is the restriction; a pass is a page, so it runs often enough that a day's
    /// recipes are all read within a day whatever the deployment's size, and costs one short transaction each.
    /// </summary>
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.ReconcileEnabled)
        {
            LogDisabled(logger);
            return;
        }

        var delay = FirstDelay;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(delay, time, stoppingToken).ConfigureAwait(false);

                await using var scope = scopes.CreateAsyncScope();
                var pass = await scope.ServiceProvider.GetRequiredService<IReviewReconcileFacade>()
                    .ReconcileAsync(stoppingToken).ConfigureAwait(false);

                if (pass.Corrected > 0)
                {
                    // Said rather than quietly fixed: a figure that had drifted is a defect somewhere, and a count of
                    // corrections is how anyone would ever know.
                    LogCorrected(logger, pass.Corrected, pass.Read);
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

            delay = Interval;
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Rating figures had drifted: {Corrected} of {Read} recipes were put right and said their figures again.")]
    private static partial void LogCorrected(ILogger logger, int corrected, int read);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The rating reconciliation failed; it runs again at its next pass.")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Rating reconciliation is off in this deployment; figures are whatever the incremental writes left.")]
    private static partial void LogDisabled(ILogger logger);
}
