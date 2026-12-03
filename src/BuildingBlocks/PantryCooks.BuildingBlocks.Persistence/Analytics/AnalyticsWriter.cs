using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.BuildingBlocks.Persistence.Analytics;

/// <summary>What one write pass did.</summary>
internal sealed record AnalyticsWritePass(int Written, int Dropped);

/// <summary>
/// Writes buffered events into the service's own <c>AnalyticsEvents</c> table in batches, and sweeps the table at
/// its retention (RP.0.11).
/// </summary>
/// <remarks>
/// A batch that cannot be written is logged and dropped rather than retried forever: the funnel is approximate by
/// design, and a database that is unwell must not grow an unbounded queue behind it. Nothing in the batch belongs
/// to a request that is still waiting.
/// </remarks>
internal sealed class AnalyticsWriter(
    AnalyticsBuffer buffer,
    IServiceScopeFactory scopes,
    IOptions<AnalyticsOptions> options,
    ILogger<AnalyticsWriter> logger)
{
    /// <summary>Writes up to one batch of what is waiting. Returns what it did.</summary>
    public async Task<AnalyticsWritePass> WritePendingAsync(CancellationToken cancellationToken)
    {
        var batch = new List<PendingAnalyticsEvent>(options.Value.BatchSize);
        while (batch.Count < options.Value.BatchSize && buffer.Reader.TryRead(out var recorded))
        {
            batch.Add(recorded);
        }

        if (batch.Count == 0)
        {
            return new AnalyticsWritePass(0, 0);
        }

        // Everything from here is inside the try: the batch has left the buffer, so a failure anywhere — making
        // the scope, resolving the context, the save itself, a shutdown mid-save — loses it, and every loss is
        // counted rather than quietly gone.
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<ServiceDbContext>();

            context.AnalyticsEvents.AddRange(batch.Select(recorded => new AnalyticsEventRow
            {
                Id = recorded.Id,
                EventName = recorded.EventName,
                Version = recorded.Version,
                Service = recorded.Service,
                AccountId = recorded.AccountId,
                SpanId = recorded.SpanId,
                OccurredAt = recorded.OccurredAt,
                Fields = recorded.Fields,
            }));

            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // The batch is gone: it is counted as dropped, and the next pass starts clean.
            foreach (var group in batch.GroupBy(recorded => recorded.EventName, StringComparer.Ordinal))
            {
                buffer.Drop(group.Count(), group.Key);
            }

            if (exception is OperationCanceledException or ObjectDisposedException)
            {
                logger.LogInformation("{Count} analytics events were dropped as the host stopped.", batch.Count);
            }
            else
            {
                logger.LogWarning(exception, "A batch of {Count} analytics events could not be written and was dropped.", batch.Count);
            }

            return new AnalyticsWritePass(0, batch.Count);
        }

        foreach (var group in batch.GroupBy(recorded => recorded.EventName, StringComparer.Ordinal))
        {
            AnalyticsTelemetry.Written.Add(group.Count(), new KeyValuePair<string, object?>("event", group.Key));
        }

        return new AnalyticsWritePass(batch.Count, 0);
    }

    /// <summary>
    /// Takes the person out of what is kept: an account is dropped from a row older than
    /// <see cref="AnalyticsOptions.SubjectRetention"/>, leaving the count, and the row itself goes at
    /// <see cref="AnalyticsOptions.RowRetention"/>.
    /// </summary>
    /// <remarks>
    /// Both passes work in bounded batches, as many as <see cref="AnalyticsOptions.SweepBatchSize"/> at a time and
    /// at most <see cref="AnalyticsOptions.SweepBatchesPerPass"/> of them, so a first sweep over a year of rows
    /// cannot hold one statement — or the connection — open for minutes. What is left over goes in the next sweep.
    /// </remarks>
    /// <returns>How many rows lost their account, and how many were deleted.</returns>
    public async Task<(int Anonymised, int Deleted)> SweepAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ServiceDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<IClock>().UtcNow;

        var namedBefore = now - options.Value.SubjectRetention;
        var keptBefore = now - options.Value.RowRetention;
        var size = options.Value.SweepBatchSize;

        var anonymised = await InBatchesAsync(
            () => context.AnalyticsEvents
                .Where(row => row.AccountId != null && row.OccurredAt < namedBefore)
                .OrderBy(row => row.OccurredAt)
                .Take(size)
                .ExecuteUpdateAsync(row => row.SetProperty(entry => entry.AccountId, (Guid?)null), cancellationToken),
            cancellationToken).ConfigureAwait(false);

        var deleted = await InBatchesAsync(
            () => context.AnalyticsEvents
                .Where(row => row.OccurredAt < keptBefore)
                .OrderBy(row => row.OccurredAt)
                .Take(size)
                .ExecuteDeleteAsync(cancellationToken),
            cancellationToken).ConfigureAwait(false);

        if (anonymised > 0)
        {
            AnalyticsTelemetry.SubjectsDropped.Add(anonymised);
        }

        return (anonymised, deleted);
    }

    private async Task<int> InBatchesAsync(Func<Task<int>> batch, CancellationToken cancellationToken)
    {
        var total = 0;
        for (var pass = 0; pass < options.Value.SweepBatchesPerPass; pass++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var affected = await batch().ConfigureAwait(false);
            total += affected;

            if (affected < options.Value.SweepBatchSize)
            {
                break;
            }
        }

        return total;
    }
}

/// <summary>
/// Runs write passes as events arrive, and the retention sweep on its own schedule beside them (RP.0.11).
/// </summary>
/// <remarks>
/// Two loops, not one: a sweep over a long-neglected table must not hold up the writing of what is buffered, and a
/// sweep that fails must not be retried on every flush. The sweep runs once at startup as well, because a host that
/// restarts more often than the sweep interval would otherwise never enforce the retention at all.
/// </remarks>
internal sealed class AnalyticsWriterService(
    AnalyticsWriter writer,
    AnalyticsBuffer buffer,
    IOptions<AnalyticsOptions> options,
    ILogger<AnalyticsWriterService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var sweeping = SweepLoopAsync(stoppingToken);
        await WriteLoopAsync(stoppingToken).ConfigureAwait(false);
        await sweeping.ConfigureAwait(false);
    }

    /// <summary>
    /// The retention sweep: at startup, then every <see cref="AnalyticsOptions.SweepInterval"/>. A failure is logged
    /// and waits for the next turn rather than being retried at once, so a database that is unwell is not hammered.
    /// </summary>
    private async Task SweepLoopAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var (anonymised, deleted) = await writer.SweepAsync(stoppingToken).ConfigureAwait(false);
                if (anonymised > 0 || deleted > 0)
                {
                    logger.LogInformation(
                        "The analytics sweep dropped the account from {Anonymised} row(s) and deleted {Deleted}.",
                        anonymised, deleted);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "The analytics retention sweep failed; it runs again at its next turn.");
            }

            try
            {
                await Task.Delay(options.Value.SweepInterval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task WriteLoopAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var pass = await writer.WritePendingAsync(stoppingToken).ConfigureAwait(false);

                if (pass.Written == 0)
                {
                    // Waits for the next event, or for the flush interval, whichever comes first.
                    using var idle = new CancellationTokenSource(options.Value.FlushInterval);
                    using var linked = CancellationTokenSource.CreateLinkedTokenSource(idle.Token, stoppingToken);
                    try
                    {
                        await buffer.Reader.WaitToReadAsync(linked.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
                    {
                        // The flush interval passed with nothing waiting.
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "An analytics write pass failed; trying again shortly.");
                try
                {
                    await Task.Delay(options.Value.FlushInterval, stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        // Shutdown: nothing new is accepted, and what is already buffered gets one last pass.
        buffer.Complete();
        try
        {
            using var grace = new CancellationTokenSource(options.Value.ShutdownGrace);
            while (await writer.WritePendingAsync(grace.Token).ConfigureAwait(false) is { Written: > 0 })
            {
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
            // Out of time, or the host is already tearing its services down: the rest is dropped.
        }
    }
}
