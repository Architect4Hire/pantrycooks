using System.Collections.Concurrent;
using System.Globalization;
using Azure.Messaging.ServiceBus;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Persistence.Outbox;

namespace PantryCooks.BuildingBlocks.Messaging.Publishing;

/// <summary>
/// Sends one committed outbox row to its topic or queue. Internal on purpose: the outbox dispatcher is its only
/// caller, so no service can publish except by writing to its outbox (<c>.claude/rules/messaging.md</c>).
/// </summary>
internal interface IMessagePublisher
{
    Task PublishAsync(OutboxMessage message, string producer, string? traceParent, CancellationToken cancellationToken);
}

internal sealed class ServiceBusMessagePublisher(ServiceBusClient client) : IMessagePublisher, IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, ServiceBusSender> senders = new(StringComparer.Ordinal);

    public Task PublishAsync(OutboxMessage message, string producer, string? traceParent, CancellationToken cancellationToken)
    {
        var sender = senders.GetOrAdd(message.Destination, client.CreateSender);
        return sender.SendMessageAsync(ToServiceBusMessage(message, producer, traceParent), cancellationToken);
    }

    /// <summary>The envelope (<see cref="MessageEnvelope"/>) as Service Bus properties, the contract as the body.</summary>
    internal static ServiceBusMessage ToServiceBusMessage(OutboxMessage message, string producer, string? traceParent)
    {
        var busMessage = new ServiceBusMessage(BinaryData.FromString(message.Body))
        {
            // The outbox row id: a re-send after a crash carries the same id, which the consumer's inbox recognises.
            MessageId = message.Id.ToString(),
            ContentType = "application/json",
            CorrelationId = message.CorrelationId,
            Subject = message.EventType,
            SessionId = message.SessionId,
        };

        var properties = busMessage.ApplicationProperties;
        properties[MessageEnvelope.MessageId] = message.Id.ToString();
        properties[MessageEnvelope.EventType] = message.EventType;
        properties[MessageEnvelope.OccurredAt] = message.OccurredAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        properties[MessageEnvelope.CorrelationId] = message.CorrelationId;
        properties[MessageEnvelope.Producer] = producer;

        if (message.CausationId is { } causation)
        {
            properties[MessageEnvelope.CausationId] = causation.ToString();
        }

        if (message.HouseholdId is { } household)
        {
            properties[MessageEnvelope.HouseholdId] = household.ToString();
        }

        if (message.AccountId is { } account)
        {
            properties[MessageEnvelope.AccountId] = account;
        }

        if (traceParent is not null)
        {
            properties[MessageEnvelope.TraceParent] = traceParent;
            properties["Diagnostic-Id"] = traceParent;
        }

        return busMessage;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var sender in senders.Values)
        {
            await sender.DisposeAsync().ConfigureAwait(false);
        }
    }
}
