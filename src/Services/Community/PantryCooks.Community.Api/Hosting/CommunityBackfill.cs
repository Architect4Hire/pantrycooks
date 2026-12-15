using PantryCooks.Community.Domain.Facade;

namespace PantryCooks.Community.Api.Hosting;

/// <summary>
/// Fills Community's copy of the published recipes when the service starts (CM-03, RP.3.7), as Search fills its own
/// (PC-179): once, resumably, and then kept current by Recipes' events.
/// </summary>
/// <remarks>
/// Behind startup: the service answers meanwhile and does not wait for Recipes, which it does not wait for in the
/// AppHost either (<c>.claude/rules/services.md</c>, "Operation"). Until the fill has run, a rating for a recipe the
/// copy has not reached answers <c>community.review.recipe.not_found</c> — which is the safe way round: a rating
/// refused is a cook asked to try again, and a rating accepted for an id nobody can check is words in the
/// moderators' queue about nothing.
/// </remarks>
internal sealed partial class CommunityBackfill(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<CommunityBackfill> logger) : BackgroundService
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
                await Task.Delay(delay, time, stoppingToken).ConfigureAwait(false);

                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IReviewProjectionFacade>()
                    .BackfillRecipesAsync(stoppingToken).ConfigureAwait(false);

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

            delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, LongestDelay.Ticks));
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Community's copy of the recipes could not be filled yet; trying again in {Delay}.")]
    private static partial void LogRetrying(ILogger logger, Exception exception, TimeSpan delay);
}
