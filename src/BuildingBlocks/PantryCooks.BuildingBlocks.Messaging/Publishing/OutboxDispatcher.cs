using System.Diagnostics;
using Azure.Messaging.ServiceBus;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Inbox;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.BuildingBlocks.Messaging.Publishing;

/// <summary>What one dispatch pass did.</summary>
internal sealed record OutboxDispatchSummary(int Claimed, int Sent, int Retrying, int Failed)
{
    public static OutboxDispatchSummary None { get; } = new(0, 0, 0, 0);
}

/// <summary>
/// Sends committed outbox rows, at least once (<c>.claude/rules/messaging.md</c>, "Publishing"). A pass claims due
/// rows under a lease, sends each, and records each outcome on its own: Sent; or back to Pending with a doubling
/// backoff; or, after <see cref="OutboxPolicy.MaxAttempts"/>, Failed.
/// </summary>
/// <remarks>
/// <para>
/// A crash between the broker accepting a message and the row being marked Sent re-sends it with the same id when
/// the lease runs out; the consumer's inbox recognises it. That is the "at least" of at-least-once.
/// </para>
/// <para>
/// An ordered message (one with a session id) is sent only when it is the earliest unsent message of its session,
/// so a send that fails, backs off or fails for good holds back the rest of its stream rather than letting a later
/// message overtake it.
/// </para>
/// </remarks>
internal sealed class OutboxDispatcher(
    ServiceDbContext context,
    IMessagePublisher publisher,
    IClock clock,
    IOptions<ServicePersistenceOptions> service,
    ILogger<OutboxDispatcher> logger)
{
    public async Task<OutboxDispatchSummary> DispatchDueAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var leaseToken = Guid.NewGuid();

        var due = await context.OutboxMessages
            .Where(message => message.Status == OutboxMessageStatus.Pending && message.AvailableAt <= now)
            .OrderBy(message => message.OccurredAt)
            .Take(OutboxPolicy.BatchSize)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        // A pass that died holding a lease: its rows are taken over once the lease runs out.
        var abandoned = await context.OutboxMessages
            .Where(message => message.Status == OutboxMessageStatus.Leased && message.LeaseExpiresAt < now)
            .OrderBy(message => message.OccurredAt)
            .Take(OutboxPolicy.BatchSize)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var candidates = await HoldBackOrderedAsync(
            [.. due.Concat(abandoned).OrderBy(message => message.OccurredAt).Take(OutboxPolicy.BatchSize)],
            cancellationToken).ConfigureAwait(false);

        if (candidates.Count == 0)
        {
            return OutboxDispatchSummary.None;
        }

        var claimed = new List<OutboxMessage>(candidates.Count);
        foreach (var message in candidates)
        {
            message.Status = OutboxMessageStatus.Leased;
            message.LeasedBy = leaseToken;
            message.LeaseExpiresAt = now + OutboxPolicy.LeaseDuration;

            // One UPDATE per row, guarded by the state this pass read: if another instance claimed the row in the
            // meantime, nothing matches and this pass leaves it to them.
            if (await TrySaveAsync(message, cancellationToken).ConfigureAwait(false))
            {
                claimed.Add(message);
            }
        }

        int sent = 0, retrying = 0, failed = 0;
        var producer = service.Value.ServiceName;

        foreach (var message in claimed)
        {
            message.Attempts++;

            // A message written outside any trace (a job, say) starts one of its own rather than joining the
            // unrecorded poll.
            var pass = Activity.Current;
            if (message.TraceParent is null)
            {
                Activity.Current = null;
            }

            var activity = MessagingTelemetry.StartLinked(
                $"{message.Destination} publish", ActivityKind.Producer, message.TraceParent);
            activity?.SetTag("messaging.system", "servicebus");
            activity?.SetTag("messaging.destination.name", message.Destination);
            activity?.SetTag("messaging.message.id", message.Id.ToString());
            activity?.SetTag("pantrycooks.event_type", message.EventType);

            bool saved;
            try
            {
                try
                {
                    await publisher.PublishAsync(message, producer, activity?.Id ?? message.TraceParent, cancellationToken)
                        .ConfigureAwait(false);

                    message.Status = OutboxMessageStatus.Sent;
                    message.SentAt = clock.UtcNow;
                    message.LastError = null;
                    message.LeasedBy = null;
                    message.LeaseExpiresAt = null;
                }
                catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    activity?.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
                    message.LastError = Describe(exception);
                    message.LeasedBy = null;
                    message.LeaseExpiresAt = null;

                    // A refusal the broker says will never change (no such topic, a message too large) fails at once
                    // rather than being retried ten times over half an hour; anything else may be an outage.
                    if (message.Attempts >= OutboxPolicy.MaxAttempts || exception is ServiceBusException { IsTransient: false })
                    {
                        message.Status = OutboxMessageStatus.Failed;
                    }
                    else
                    {
                        message.Status = OutboxMessageStatus.Pending;
                        message.AvailableAt = clock.UtcNow + OutboxPolicy.BackoffFor(message.Attempts);
                    }
                }

                // Recorded per message, so one failure never undoes another message's outcome.
                saved = await TrySaveAsync(message, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                // On every path, so a failed save never leaves this message's span current for the next one.
                activity?.Dispose();
                Activity.Current = pass;
            }

            if (!saved)
            {
                // The lease ran out while sending and another pass took the row over; the outcome is theirs.
                continue;
            }

            switch (message.Status)
            {
                case OutboxMessageStatus.Sent:
                    sent++;
                    MessagingTelemetry.Published.Add(1, new KeyValuePair<string, object?>("event_type", message.EventType));
                    break;
                case OutboxMessageStatus.Failed:
                    failed++;
                    MessagingTelemetry.Failed.Add(1, new KeyValuePair<string, object?>("event_type", message.EventType));
                    logger.LogError(
                        "Outbox message {MessageId} ({EventType} to {Destination}) failed after {Attempts} attempts and will not be sent again until it is replayed. Last error: {LastError}",
                        message.Id, message.EventType, message.Destination, message.Attempts, message.LastError);
                    break;
                default:
                    retrying++;
                    MessagingTelemetry.PublishFailures.Add(1, new KeyValuePair<string, object?>("event_type", message.EventType));
                    logger.LogWarning(
                        "Outbox message {MessageId} ({EventType} to {Destination}) was not accepted on attempt {Attempts}; retrying at {AvailableAt}. {LastError}",
                        message.Id, message.EventType, message.Destination, message.Attempts, message.AvailableAt, message.LastError);
                    break;
            }
        }

        return new OutboxDispatchSummary(claimed.Count, sent, retrying, failed);
    }

    /// <summary>Deletes sent outbox rows and handled inbox rows past their retention, and expired idempotency keys.</summary>
    public async Task<int> PurgeAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var sentBefore = now - OutboxPolicy.SentRetention;
        var handledBefore = now - InboxPolicy.Retention;

        var deleted = await context.OutboxMessages
            .Where(message => message.Status == OutboxMessageStatus.Sent && message.SentAt < sentBefore)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        deleted += await context.InboxMessages
            .Where(message => message.HandledAt < handledBefore)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        deleted += await context.IdempotencyRecords
            .Where(record => record.ExpiresAt < now)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        return deleted;
    }

    /// <summary>Drops each ordered candidate that is not the earliest unsent message of its session.</summary>
    private async Task<List<OutboxMessage>> HoldBackOrderedAsync(List<OutboxMessage> candidates, CancellationToken cancellationToken)
    {
        var sessions = candidates.Where(message => message.SessionId is not null).Select(message => message.SessionId!).Distinct().ToList();
        if (sessions.Count == 0)
        {
            return candidates;
        }

        // The unsent rows of just these sessions — a handful each — reduced to each session's earliest here, so
        // the comparison is the same on every provider.
        var unsent = await context.OutboxMessages
            .Where(message => message.SessionId != null && sessions.Contains(message.SessionId)
                && message.Status != OutboxMessageStatus.Sent)
            .Select(message => new { Session = message.SessionId!, message.OccurredAt })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var heads = unsent
            .GroupBy(row => row.Session, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Min(row => row.OccurredAt), StringComparer.Ordinal);

        // At most one message per session per pass: two that tie on OccurredAt are never sent in one pass, so
        // the second never overtakes the first if the first is refused.
        var taken = new HashSet<string>(StringComparer.Ordinal);
        return
        [
            .. candidates.Where(message => message.SessionId is null
                || (heads.TryGetValue(message.SessionId, out var first) && message.OccurredAt == first
                    && taken.Add(message.SessionId))),
        ];
    }

    private async Task<bool> TrySaveAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Detached rather than reverted: the row is no longer in the state this pass read, and a still-modified
            // entity would be written again by the next save.
            context.Entry(message).State = EntityState.Detached;
            return false;
        }
    }

    /// <summary>What went wrong, in words safe to store: the exception's type and the broker's reason, never a body.</summary>
    private static string Describe(Exception exception)
    {
        var description = exception is ServiceBusException busException
            ? $"{nameof(ServiceBusException)}: {busException.Reason}"
            : exception.GetType().Name;

        return description.Length > OutboxPolicy.LastErrorMaxLength ? description[..OutboxPolicy.LastErrorMaxLength] : description;
    }
}

/// <summary>Runs dispatch passes: at once after a commit that wrote outbox rows, and on a poll regardless.</summary>
internal sealed class OutboxDispatcherService(
    IServiceScopeFactory scopes,
    OutboxSignal signal,
    IOptions<MessagingOptions> options,
    ILogger<OutboxDispatcherService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var nextPurge = DateTimeOffset.MinValue;

        while (!stoppingToken.IsCancellationRequested)
        {
            var didWork = false;

            // Every pass runs under an unrecorded parent, so an idle poll's SELECT is not exported as a trace of its
            // own every two seconds. A message's publish span starts from the trace context the message carries, so
            // the work that matters is still recorded, in the trace of the request that caused it.
            using var quiet = new Activity("pantrycooks.outbox.poll");
            quiet.ActivityTraceFlags = ActivityTraceFlags.None;
            quiet.Start();

            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var dispatcher = scope.ServiceProvider.GetRequiredService<OutboxDispatcher>();
                var summary = await dispatcher.DispatchDueAsync(stoppingToken).ConfigureAwait(false);
                didWork = summary.Claimed > 0;

                var now = scope.ServiceProvider.GetRequiredService<IClock>().UtcNow;
                if (now >= nextPurge)
                {
                    await dispatcher.PurgeAsync(stoppingToken).ConfigureAwait(false);
                    nextPurge = now + options.Value.PurgeInterval;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                // The database or the broker is unavailable: the service stays up, degraded, and tries again.
                logger.LogWarning(exception, "An outbox dispatch pass failed; trying again shortly.");
            }

            if (!didWork)
            {
                try
                {
                    await signal.WaitAsync(options.Value.OutboxPollInterval, stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }
}
