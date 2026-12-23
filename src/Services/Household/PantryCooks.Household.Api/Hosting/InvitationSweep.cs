using PantryCooks.Household.Domain.Facade;

namespace PantryCooks.Household.Api.Hosting;

/// <summary>
/// Deletes invitations once they have expired, used or not (PC-409). An emailed one holds the address of somebody who
/// may never have heard of PantryCooks, and nothing else would ever remove it.
/// </summary>
/// <remarks>
/// In the Api, because Household has no Worker, as Community's own sweep is. It runs when the host has started and then
/// every hour, a batch at a time. A failed pass is logged and the next one runs. Two hosts sweeping at once delete the
/// same rows, which is once.
/// </remarks>
internal sealed partial class InvitationSweep(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<InvitationSweep> logger) : BackgroundService
{
    private static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(2);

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
                var swept = await scope.ServiceProvider.GetRequiredService<IInvitationFacade>()
                    .SweepAsync(stoppingToken).ConfigureAwait(false);
                if (swept > 0)
                {
                    LogSwept(logger, swept);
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} rows of expired invitations.")]
    private static partial void LogSwept(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The invitation sweep failed; it runs again at its next pass.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
