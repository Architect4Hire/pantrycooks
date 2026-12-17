using Microsoft.Extensions.Options;
using PantryCooks.Editorial.Domain.Facade;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Worker.Hosting;

/// <summary>
/// Publishes every scheduled piece whose instant has come (AD-01, RP.4.1).
/// </summary>
/// <remarks>
/// <para>
/// In the Worker, which is where the prompt puts it. A pass costs one short transaction and publishes at most a
/// batch, so a desk that scheduled a season's worth for one instant is worked through in steps and the next pass
/// takes the rest. A failed pass is logged and the next one runs; nothing is lost, because what to publish is read
/// from the pieces themselves rather than from a list the sweep kept.
/// </para>
/// <para>
/// <b>Recorded as the service.</b> Each piece's transition is written to the append-only admin audit log in the
/// transaction that publishes it, as <c>service:editorial</c> with no actor, because nobody was asking (RP.3.1). It is
/// the same action a publisher's own <c>publish</c> records, because the same thing happened to the piece — what
/// differs is who did it, which is what the row says.
/// </para>
/// <para>
/// <b>It cannot publish anything twice.</b> The instant is cleared and the piece leaves <c>scheduled</c> inside the
/// publishing transaction, so a later pass finds nothing due; and where two hosts read the same piece at once, the
/// version's concurrency token refuses the losing pass's batch outright rather than publishing it again (PC-364).
/// A publisher taking a piece off the schedule wins the same way.
/// </para>
/// </remarks>
internal sealed partial class ScheduledPublishSweep(
    IServiceScopeFactory scopes,
    TimeProvider time,
    IOptions<EditorialScheduleOptions> options,
    ILogger<ScheduledPublishSweep> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            LogDisabled(logger);
            return;
        }

        var delay = options.Value.FirstDelay;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(delay, time, stoppingToken).ConfigureAwait(false);

                await using var scope = scopes.CreateAsyncScope();
                var pass = await scope.ServiceProvider.GetRequiredService<IEditorialScheduleFacade>()
                    .PublishDueAsync(options.Value.Batch, stoppingToken).ConfigureAwait(false);

                if (pass.Published > 0)
                {
                    LogPublished(logger, pass.Published);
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

            delay = options.Value.Interval;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Published {Published} scheduled editorial pieces.")]
    private static partial void LogPublished(ILogger logger, int published);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "A scheduled-publishing pass failed; nothing was published and the next pass tries again.")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Scheduled publishing is switched off; a scheduled piece stays scheduled until somebody publishes it.")]
    private static partial void LogDisabled(ILogger logger);
}
