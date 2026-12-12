using PantryCooks.Recipes.Domain.Facade;

namespace PantryCooks.Recipes.Api.Hosting;

/// <summary>
/// Publishes again, on a schedule, every published recipe whose diet tags or allergen flags a changed Catalog answer
/// may have moved (RP.1.16, PC-197).
/// </summary>
/// <remarks>
/// <para>
/// A recipe's tags are computed on every read and stored nowhere (PC-149), so a correction to what an ingredient
/// contains changes nothing in the recipe and raises no event. The consumer of
/// <c>Catalog.IngredientChanged.v1</c> queues the ingredient instead, in its own transaction, and this pass works
/// through the queue a page of recipes at a time so that no one change ever writes thousands of events at once.
/// </para>
/// <para>
/// First a short while after the service starts — after the ingredient backfill, whose own answers queue the same
/// work — and then every few minutes, because the staleness it clears is an index saying a recipe is free of an
/// allergen. A failed pass is logged and the next one tries again, resuming where it stopped; the sweep is never
/// allowed to stop the host.
/// </para>
/// </remarks>
internal sealed partial class TagRefreshSweep(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<TagRefreshSweep> logger) : BackgroundService
{
    private static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delay = FirstDelay;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(delay, time, stoppingToken).ConfigureAwait(false);

                await using var scope = scopes.CreateAsyncScope();
                var published = await scope.ServiceProvider.GetRequiredService<IRecipeTagFacade>()
                    .SweepTagRefreshesAsync(stoppingToken).ConfigureAwait(false);

                if (published > 0)
                {
                    LogSwept(logger, published);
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
        Level = LogLevel.Information,
        Message = "A Catalog answer changed: {Published} published recipes said their diet and allergen tags again.")]
    private static partial void LogSwept(ILogger logger, int published);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The recipe tag refresh failed; it runs again at its next pass.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
