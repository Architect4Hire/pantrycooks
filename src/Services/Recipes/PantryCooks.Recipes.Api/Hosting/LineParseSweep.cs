using PantryCooks.Recipes.Domain.Facade;

namespace PantryCooks.Recipes.Api.Hosting;

/// <summary>
/// Parses again, on a schedule, every ingredient line that is not settled (RP.1.8, PC-145): lines written before the
/// parser existed, lines waiting for a person that a word Catalog has added since may settle, and lines an older
/// grammar parsed. A person's confirmation is never touched, and a line whose text a save has changed meanwhile is
/// left to that save.
/// </summary>
/// <remarks>
/// First a short while after the service starts — long enough for the ingredient backfill to have filled the
/// projection the lines are matched against — and then every hour. A failed pass is logged and the next one tries
/// again; the sweep is never allowed to stop the host.
/// </remarks>
internal sealed partial class LineParseSweep(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<LineParseSweep> logger) : BackgroundService
{
    private static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delay = FirstDelay;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(delay, time, stoppingToken).ConfigureAwait(false);

                await using var scope = scopes.CreateAsyncScope();
                var changed = await scope.ServiceProvider.GetRequiredService<IRecipeIngredientFacade>()
                    .SweepLinesAsync(stoppingToken).ConfigureAwait(false);

                LogSwept(logger, changed);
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

    [LoggerMessage(Level = LogLevel.Information, Message = "The ingredient line sweep changed {Changed} parses.")]
    private static partial void LogSwept(ILogger logger, int changed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The ingredient line sweep failed; it runs again at its next pass.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
