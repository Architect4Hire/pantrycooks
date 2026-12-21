using PantryCooks.Recipes.Domain.Facade;

namespace PantryCooks.Recipes.Api.Hosting;

/// <summary>
/// Moves every recipe off a taxonomy term its editors have merged away and onto the term that stands for it
/// (AD-04, RP.4.5, PC-392).
/// </summary>
/// <remarks>
/// <para>
/// A merge may touch thousands of recipes, each of which publishes itself again, so the event that announces it only
/// changes the projection, and this works through the recipes a page at a time. There is no queue: the recipes that
/// still name a merged term <b>are</b> the work, whatever order the events arrived in and wherever a pass stopped, so
/// nothing can be left behind by a lost row or finished too early.
/// </para>
/// <para>
/// It runs often because its cost when there is nothing to do is one read of an index that is almost always empty, and
/// because until it has run a published recipe shows neither the old term nor the new one. A failed pass is logged
/// and the next one tries again; the sweep is never allowed to stop the host.
/// </para>
/// </remarks>
internal sealed partial class TaxonomyMergeSweep(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<TaxonomyMergeSweep> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(Interval, time, stoppingToken).ConfigureAwait(false);

                await using var scope = scopes.CreateAsyncScope();
                var rewritten = await scope.ServiceProvider.GetRequiredService<IRecipeTaxonomyFacade>()
                    .SweepMergesAsync(stoppingToken).ConfigureAwait(false);

                if (rewritten > 0)
                {
                    LogSwept(logger, rewritten);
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
        }
    }

    [LoggerMessage(
        Level = LogLevel.Information, Message = "A taxonomy term was merged: {Rewritten} recipes now name the one that stands for it.")]
    private static partial void LogSwept(ILogger logger, int rewritten);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The taxonomy merge sweep failed; it runs again at its next pass.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
