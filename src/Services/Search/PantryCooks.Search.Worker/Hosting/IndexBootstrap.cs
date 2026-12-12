using PantryCooks.Search.Domain.Facade;

namespace PantryCooks.Search.Worker.Hosting;

/// <summary>
/// Prepares the index when the Worker starts (RP.1.13, PC-177): creates it and applies its settings, writes the
/// synonyms, and rebuilds every document from Search's copy when the engine holds none — a fresh volume, or one lost.
/// Retried with a backoff until the engine answers; the commands on the queue wait meanwhile and are retried by the bus.
/// </summary>
internal sealed partial class IndexBootstrap(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<IndexBootstrap> logger) : BackgroundService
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
                var rebuilt = await scope.ServiceProvider.GetRequiredService<ISearchIndexingFacade>()
                    .BootstrapAsync(stoppingToken).ConfigureAwait(false);

                LogReady(logger, rebuilt);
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

    [LoggerMessage(Level = LogLevel.Information, Message = "The search index is ready; {Rebuilt} documents were rebuilt from Search's copy.")]
    private static partial void LogReady(ILogger logger, int rebuilt);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The search index could not be prepared yet; trying again in {Delay}.")]
    private static partial void LogRetrying(ILogger logger, Exception exception, TimeSpan delay);
}
