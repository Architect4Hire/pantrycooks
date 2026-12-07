using PantryCooks.Recipes.Domain.Facade;

namespace PantryCooks.Recipes.Api.Hosting;

/// <summary>
/// Fills the projection of Catalog's canonical ingredients from Catalog's paged internal read when the service starts
/// (RP.1.8, PC-141), so an ingredient whose event the broker lost — or every ingredient the starter catalogue loaded
/// before Catalog published anything — is in the projection anyway. Each is applied by the rule an event is.
/// </summary>
/// <remarks>
/// Behind startup, as the taxonomy's backfill is (PC-130): the service answers meanwhile and does not wait for
/// Catalog. Until it has run, a line is parsed against what the projection holds, and an ingredient it does not
/// hold yet is "no ingredient" — a line in the review queue, never a guess.
/// </remarks>
internal sealed partial class IngredientBackfill(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<IngredientBackfill> logger) : BackgroundService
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
                var changed = await scope.ServiceProvider.GetRequiredService<IRecipeIngredientFacade>()
                    .BackfillAsync(stoppingToken).ConfigureAwait(false);

                LogFilled(logger, changed);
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

    [LoggerMessage(Level = LogLevel.Information, Message = "The ingredient projection is filled from Catalog; {Changed} ingredients changed.")]
    private static partial void LogFilled(ILogger logger, int changed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The ingredient projection could not be filled from Catalog yet; trying again in {Delay}.")]
    private static partial void LogRetrying(ILogger logger, Exception exception, TimeSpan delay);
}
