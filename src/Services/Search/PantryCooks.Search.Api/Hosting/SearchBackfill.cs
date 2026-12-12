using PantryCooks.Search.Domain.Facade;

namespace PantryCooks.Search.Api.Hosting;

/// <summary>
/// Fills Search's copies when the service starts (RP.1.13): Catalog's ingredients and taxonomy terms every time, as
/// Recipes does (PC-130, PC-141), and Recipes' published recipes only while the copy is empty (PC-179). Each is applied
/// by the rule an event is, and what changed is indexed by the Worker from the commands written with it.
/// </summary>
/// <remarks>
/// Behind startup: the service answers meanwhile and does not wait for Recipes or Catalog, which it does not wait for
/// in the AppHost either (<c>.claude/rules/services.md</c>, "Operation"). Until it has run, a search answers from what
/// the index holds.
/// </remarks>
internal sealed partial class SearchBackfill(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<SearchBackfill> logger) : BackgroundService
{
    private static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LongestDelay = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delay = FirstDelay;
        var catalogDone = false;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var projection = scope.ServiceProvider.GetRequiredService<ISearchProjectionFacade>();

                // Catalog first, so the first recipes indexed already have their tags' names.
                if (!catalogDone)
                {
                    LogCatalog(logger, await projection.BackfillCatalogAsync(stoppingToken).ConfigureAwait(false));
                    catalogDone = true;
                }

                LogRecipes(logger, await projection.BackfillRecipesAsync(stoppingToken).ConfigureAwait(false));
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Search's copy of Catalog is filled; {Changed} ingredients and terms changed.")]
    private static partial void LogCatalog(ILogger logger, int changed);

    [LoggerMessage(Level = LogLevel.Information, Message = "Search's copy of the published recipes is filled; {Written} were written.")]
    private static partial void LogRecipes(ILogger logger, int written);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Search's copies could not be filled yet; trying again in {Delay}.")]
    private static partial void LogRetrying(ILogger logger, Exception exception, TimeSpan delay);
}
