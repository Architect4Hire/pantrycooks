using PantryCooks.Ai.Domain.Facade;

namespace PantryCooks.Ai.Worker.Hosting;

/// <summary>
/// Releases the hold of any run whose lease has lapsed (RP.3.3).
/// </summary>
/// <remarks>
/// <para>
/// <b>Why it has to exist.</b> A hold is taken before a provider is called and settled when the run finishes. A
/// worker that is killed mid-call finishes nothing, so its hold would stand until the period closed — and an account
/// would be refused work it plainly has allowance for, for up to a month, with nothing on any screen to explain why.
/// The sweep is what makes a crash cost nothing.
/// </para>
/// <para>
/// A pass reads the accounts holding a lapsed hold — identifiers only, through the one documented exemption to the
/// schema's query filter — and then works through each account's holds along the ordinary filtered path
/// (<c>.claude/rules/tenancy.md</c>, "Persistence"). Bounded per pass, so a backlog is worked through over several
/// rather than in one transaction long enough to hold contended rows against live admissions.
/// </para>
/// <para>
/// Every two minutes, and once shortly after the host starts: a lease runs ten minutes, so a stale hold is released
/// well inside the period it was taken in, and a failed pass simply waits for the next one. A released hold is marked
/// <c>Expired</c> rather than <c>Released</c>, because a period full of them is telling an operator that workers are
/// dying mid-run — which is a different thing from runs that were cancelled.
/// </para>
/// </remarks>
internal sealed partial class AiHoldExpirySweep(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<AiHoldExpirySweep> logger) : BackgroundService
{
    private static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delay = FirstDelay;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(delay, time, stoppingToken).ConfigureAwait(false);

                await using var scope = scopes.CreateAsyncScope();
                var released = await scope.ServiceProvider.GetRequiredService<IAiMaintenanceFacade>()
                    .ReleaseExpiredHoldsAsync(stoppingToken).ConfigureAwait(false);

                if (released > 0)
                {
                    LogReleased(logger, released);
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
        Message = "Released {Count} AI holds whose runs had abandoned their leases.")]
    private static partial void LogReleased(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "An AI hold-expiry pass failed; the next pass will try again.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
