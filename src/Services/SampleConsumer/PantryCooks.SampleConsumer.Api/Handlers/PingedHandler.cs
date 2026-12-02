using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.SampleConsumer.Domain;
using PantryCooks.SamplePublisher.Contracts;

namespace PantryCooks.SampleConsumer.Api.Handlers;

/// <summary>
/// THROWAWAY (RP.0.3): projects <c>SamplePublisher.Pinged.v1</c> into this service's own schema. The consumer host
/// makes it idempotent through the inbox; the facade drops an event older than the row it holds.
/// </summary>
internal sealed class PingedHandler(IPongFacade pongs) : IIntegrationMessageHandler<PingedV1>
{
    public Task HandleAsync(PingedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        // A ping with no id or no text can never be projected, however often it is retried.
        if (message.PingId == Guid.Empty || string.IsNullOrWhiteSpace(message.Message))
        {
            throw new PoisonMessageException("A ping needs an id and a message.");
        }

        return pongs.ApplyPingedAsync(message.PingId, message.Message, context.OccurredAt, cancellationToken);
    }
}
