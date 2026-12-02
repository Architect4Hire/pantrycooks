using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.BuildingBlocks.Persistence.Outbox;

/// <summary>
/// The only way a service publishes anything (<c>.claude/rules/messaging.md</c>, "Publishing"). It adds a row to
/// the service's own <c>OutboxMessages</c> through the request's <c>DbContext</c>, so the message commits — or
/// rolls back — with the state change in the same <c>SaveChanges</c> or transaction. Nothing is sent here; the
/// dispatcher sends committed rows afterwards. Called from a DataLayer.
/// </summary>
public interface IOutbox
{
    /// <summary>Adds <paramref name="message"/> to the outbox. Visible to the dispatcher once the caller commits.</summary>
    /// <returns>The message id it will carry on the wire.</returns>
    Guid Enqueue<TMessage>(TMessage message) where TMessage : class, IIntegrationMessage;
}

internal sealed class Outbox(
    ServiceDbContext context,
    IClock clock,
    IMessageCorrelation correlation,
    IOptions<ServicePersistenceOptions> service) : IOutbox
{
    public Guid Enqueue<TMessage>(TMessage message) where TMessage : class, IIntegrationMessage
    {
        ArgumentNullException.ThrowIfNull(message);

        var type = MessageType.Of(message.GetType());
        var producer = service.Value.ServiceName;

        // An event is published only by the service that owns it, on that service's topic. A command is owned by
        // the service that receives it, so its sender is anyone.
        if (!type.IsCommand && !string.Equals(type.Service, producer, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"{type.EventType} belongs to {type.Service}; {producer} cannot publish it.");
        }

        // Strictly increasing within one context, so two messages written by one request keep the order they were
        // written in: an ordered (session) stream is sent in OccurredAt order.
        var now = clock.UtcNow;
        var occurredAt = now > context.LastOutboxOccurredAt ? now : context.LastOutboxOccurredAt.AddTicks(1);
        context.LastOutboxOccurredAt = occurredAt;
        var id = Guid.CreateVersion7(occurredAt);

        context.OutboxMessages.Add(new OutboxMessage
        {
            Id = id,
            EventType = type.EventType,
            Destination = type.Destination,
            Body = JsonSerializer.Serialize(message, message.GetType(), MessageEnvelope.JsonOptions),
            CorrelationId = Truncate(correlation.CorrelationId, OutboxPolicy.CorrelationIdMaxLength),
            CausationId = correlation.CausationId,
            HouseholdId = (message as IHouseholdMessage)?.HouseholdId,
            AccountId = (message as IAccountMessage)?.AccountId,
            SessionId = (message as IOrderedMessage)?.OrderingKey,
            TraceParent = Activity.Current?.Id,
            OccurredAt = occurredAt,
            Status = OutboxMessageStatus.Pending,
            Attempts = 0,
            AvailableAt = now,
        });

        context.OutboxRowsAdded = true;
        return id;
    }

    private static string Truncate(string value, int length) => value.Length > length ? value[..length] : value;
}

/// <summary>
/// Wakes the dispatcher as soon as a transaction that wrote outbox rows commits, so a message leaves within
/// milliseconds rather than at the next poll. In process only; the poll is what guarantees delivery.
/// </summary>
public sealed class OutboxSignal
{
    private readonly SemaphoreSlim signal = new(0, 1);

    public void Notify()
    {
        // At most one pending wake: a burst of commits is one dispatch pass, which takes them all.
        if (signal.CurrentCount == 0)
        {
            try
            {
                signal.Release();
            }
            catch (SemaphoreFullException)
            {
                // Another commit released it first.
            }
        }
    }

    /// <summary>Waits for a commit or for <paramref name="timeout"/>, whichever is first.</summary>
    public Task WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        signal.WaitAsync(timeout, cancellationToken);
}
