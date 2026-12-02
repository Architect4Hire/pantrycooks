using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.BuildingBlocks.Messaging.Consuming;

/// <summary>
/// Handles one message type for a consuming service. Lives in the consumer's Api (or Worker) and calls that
/// service's own facade (<c>.claude/rules/messaging.md</c>, "Consuming").
/// </summary>
/// <remarks>
/// <para>
/// The consumer host runs it inside a transaction on the service's <c>DbContext</c> and records the message in the
/// inbox in that same transaction, so a handler is idempotent without doing anything itself: a duplicate never
/// reaches it. What the handler writes, including any outbox message it causes, commits with the inbox row or not
/// at all.
/// </para>
/// <para>
/// A household or account id in a message is trusted only because the producer's outbox wrote it, and is still
/// resolved and checked to exist before anything is read. A projection compares versions with
/// <c>ProjectionGuard</c>, because the inbox catches duplicates, not stale messages.
/// </para>
/// <para>
/// Throw <see cref="PoisonMessageException"/> for a message that can never succeed; anything else is treated as
/// transient and retried.
/// </para>
/// </remarks>
public interface IIntegrationMessageHandler<in TMessage> where TMessage : class, IIntegrationMessage
{
    Task HandleAsync(TMessage message, MessageContext context, CancellationToken cancellationToken);
}

/// <summary>The envelope of the message being handled (<see cref="MessageEnvelope"/>).</summary>
public sealed record MessageContext(
    Guid MessageId,
    string EventType,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    Guid? CausationId,
    string Producer,
    Guid? HouseholdId,
    string? AccountId,
    int DeliveryCount,
    string Source);

/// <summary>
/// A message that will never be handled however often it is retried: the handler throws this, and the message goes
/// straight to the dead-letter queue with <see cref="Exception.Message"/> as its description. Say what is wrong in
/// words safe to store — never the message's content.
/// </summary>
public sealed class PoisonMessageException : Exception
{
    public PoisonMessageException()
    {
    }

    public PoisonMessageException(string message)
        : base(message)
    {
    }

    public PoisonMessageException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Why a message went to the dead-letter queue: the reasons the consumer host gives.</summary>
public static class DeadLetterReasons
{
    /// <summary>A required envelope property is missing or unreadable, or the producer does not own the event.</summary>
    public const string EnvelopeInvalid = "envelope.invalid";

    /// <summary>The body is not the JSON contract its <c>EventType</c> names.</summary>
    public const string BodyInvalid = "body.invalid";

    /// <summary>The handler said the message can never succeed (<see cref="PoisonMessageException"/>).</summary>
    public const string HandlerPoison = "handler.poison";

    /// <summary>Set by Service Bus itself once a message was delivered <c>MaxDeliveryCount</c> times.</summary>
    public const string MaxDeliveryCountExceeded = "MaxDeliveryCountExceeded";
}
