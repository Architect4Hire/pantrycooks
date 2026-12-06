using PantryCooks.Recipes.Domain.Facade;

namespace PantryCooks.Recipes.Api.Hosting;

/// <summary>
/// Fills the projection of Catalog's taxonomy from Catalog's internal read when the service starts (RP.1.6, PC-130),
/// so a term whose event the broker lost — or that existed before this service subscribed — is in the projection
/// anyway. Every term is applied by the rule an event is: only when its version is newer than the row's.
/// </summary>
/// <remarks>
/// <para>
/// Behind startup: the service answers meanwhile, and does not wait for Catalog, which it never waits for
/// (<c>.claude/rules/aspire.md</c>, "Dependency order"). While Catalog cannot be reached it keeps trying with backoff
/// (<c>.claude/rules/services.md</c>, "Operation"), and an editor's save that names a term the projection does not
/// have yet is refused with the term's path rather than accepted unchecked.
/// </para>
/// <para>
/// One read, made by the service for itself and never inside anyone's request: the one synchronous hop
/// <c>.claude/rules/services.md</c> allows, declared as an edge in the AppHost so the gateway mints the token.
/// </para>
/// </remarks>
internal sealed partial class TaxonomyBackfill(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<TaxonomyBackfill> logger) : BackgroundService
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
                var changed = await scope.ServiceProvider.GetRequiredService<IRecipeTaxonomyFacade>()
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

    [LoggerMessage(Level = LogLevel.Information, Message = "The taxonomy projection is filled from Catalog; {Changed} terms changed.")]
    private static partial void LogFilled(ILogger logger, int changed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The taxonomy projection could not be filled from Catalog yet; trying again in {Delay}.")]
    private static partial void LogRetrying(ILogger logger, Exception exception, TimeSpan delay);
}
