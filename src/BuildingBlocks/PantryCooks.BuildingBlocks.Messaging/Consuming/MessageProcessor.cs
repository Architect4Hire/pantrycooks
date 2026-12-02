using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Inbox;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.BuildingBlocks.Messaging.Consuming;

/// <summary>One message as it arrived, whatever the transport: what the processor decides about.</summary>
internal sealed record InboundMessage(
    MessageSource Source,
    string? BrokerMessageId,
    IReadOnlyDictionary<string, object> Properties,
    BinaryData Body,
    int DeliveryCount);

/// <summary>What happens to a message after it was processed.</summary>
internal abstract record InboundDisposition
{
    /// <summary>Handled, a duplicate, or a type this service does not handle: remove it.</summary>
    public sealed record Complete(string Outcome) : InboundDisposition;

    /// <summary>Never going to succeed: to the dead-letter queue, with a reason and a description safe to store.</summary>
    public sealed record DeadLetter(string Reason, string Description) : InboundDisposition;

    /// <summary>A transient failure: give it back after <paramref name="Delay"/>, for Service Bus to redeliver.</summary>
    public sealed record Abandon(TimeSpan Delay) : InboundDisposition;
}

/// <summary>
/// The consumer host's decision for one message (<c>.claude/rules/messaging.md</c>, "Consuming"):
/// <list type="number">
/// <item>An envelope missing <c>MessageId</c>, <c>EventType</c>, <c>OccurredAt</c>, <c>CorrelationId</c> or
/// <c>Producer</c> is dead-lettered as <see cref="DeadLetterReasons.EnvelopeInvalid"/>.</item>
/// <item>A type this source does not handle is completed and ignored, so a producer can add events freely.</item>
/// <item>A body that is not the contract is dead-lettered as <see cref="DeadLetterReasons.BodyInvalid"/>. Unknown
/// fields are skipped, never an error.</item>
/// <item>Otherwise, in one transaction: a message already in the inbox is completed unhandled; else the handler
/// runs, the inbox row is added, and both commit.</item>
/// <item><see cref="PoisonMessageException"/> dead-letters as <see cref="DeadLetterReasons.HandlerPoison"/>; any
/// other failure is abandoned after a backoff of <c>min(2^(n-1) s, 30 s)</c> for delivery <c>n</c>, and Service Bus
/// dead-letters it itself after <c>MaxDeliveryCount</c> (10, declared in the AppHost).</item>
/// </list>
/// </summary>
internal sealed class MessageProcessor(
    IServiceScopeFactory scopes,
    MessageRoutes routes,
    IClock clock,
    IOptions<MessagingOptions> options,
    ILogger<MessageProcessor> logger)
{
    private const int MaxDescriptionLength = 1000;

    public async Task<InboundDisposition> ProcessAsync(InboundMessage inbound, CancellationToken cancellationToken)
    {
        if (!TryReadEnvelope(inbound, out var context, out var problem))
        {
            return DeadLetter(inbound, DeadLetterReasons.EnvelopeInvalid, problem);
        }

        if (!routes.TryGet(inbound.Source, context.EventType, out var route))
        {
            MessagingTelemetry.Ignored.Add(1, new KeyValuePair<string, object?>("event_type", context.EventType));
            return new InboundDisposition.Complete("ignored");
        }

        // An event is published only by the service that owns it (the first segment of its name). One that claims
        // another producer did not come from that service's outbox, whatever its body says.
        var declared = MessageType.Of(route.MessageType);
        if (!declared.IsCommand && !string.Equals(declared.Service, context.Producer, StringComparison.OrdinalIgnoreCase))
        {
            return DeadLetter(inbound, DeadLetterReasons.EnvelopeInvalid,
                $"{context.EventType} belongs to {declared.Service}; the envelope's Producer names another service.");
        }

        object? message;
        try
        {
            message = JsonSerializer.Deserialize(inbound.Body.ToMemory().Span, route.MessageType, MessageEnvelope.JsonOptions);
        }
        catch (JsonException exception)
        {
            // The path, never the value: a description is stored with the message and read by people.
            return DeadLetter(inbound, DeadLetterReasons.BodyInvalid,
                $"The body is not a {context.EventType}" + (exception.Path is { } path ? $" (at {path})." : "."));
        }

        if (message is null)
        {
            return DeadLetter(inbound, DeadLetterReasons.BodyInvalid, $"The body is not a {context.EventType}.");
        }

        using var activity = MessagingTelemetry.StartLinked(
            $"{inbound.Source.EntityPath} process", ActivityKind.Consumer,
            inbound.Properties.TryGetValue(MessageEnvelope.TraceParent, out var traceParent) ? traceParent as string : null);
        activity?.SetTag("messaging.system", "servicebus");
        activity?.SetTag("messaging.destination.name", inbound.Source.EntityPath);
        activity?.SetTag("messaging.message.id", context.MessageId.ToString());
        activity?.SetTag("pantrycooks.event_type", context.EventType);

        using var correlation = MessageCorrelation.Begin(new InboundMessageScope(context.MessageId, context.CorrelationId));

        try
        {
            var handled = await HandleOnceAsync(route, message, context, cancellationToken).ConfigureAwait(false);
            if (!handled)
            {
                MessagingTelemetry.Duplicates.Add(1, new KeyValuePair<string, object?>("event_type", context.EventType));
                return new InboundDisposition.Complete("duplicate");
            }

            MessagingTelemetry.Handled.Add(1, new KeyValuePair<string, object?>("event_type", context.EventType));
            return new InboundDisposition.Complete("handled");
        }
        catch (PoisonMessageException exception)
        {
            activity?.SetStatus(ActivityStatusCode.Error, DeadLetterReasons.HandlerPoison);
            return DeadLetter(inbound, DeadLetterReasons.HandlerPoison, exception.Message);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Shutting down: give it back at once for another instance.
            return new InboundDisposition.Abandon(TimeSpan.Zero);
        }
        catch (Exception exception)
        {
            activity?.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
            var delay = BackoffFor(inbound.DeliveryCount);
            MessagingTelemetry.Abandoned.Add(1, new KeyValuePair<string, object?>("event_type", context.EventType));
            // The exception's type only: a database error's text can quote the key values of the row it refused.
            logger.LogWarning(
                "Handling message {MessageId} ({EventType}) from {Source} failed on delivery {DeliveryCount} with {ExceptionType}; it is given back after {Delay}.",
                context.MessageId, context.EventType, inbound.Source.Key, inbound.DeliveryCount, exception.GetType().FullName, delay);
            return new InboundDisposition.Abandon(delay);
        }
    }

    /// <summary>The wait before a failed delivery is given back: 1s, 2s, 4s, … capped well inside the lock.</summary>
    public TimeSpan BackoffFor(int deliveryCount)
    {
        var exponent = Math.Clamp(deliveryCount - 1, 0, 16);
        var seconds = Math.Min(Math.Pow(2, exponent), options.Value.MaxHandlerBackoff.TotalSeconds);
        return TimeSpan.FromSeconds(seconds);
    }

    /// <summary>Runs the handler and records the inbox row in one transaction. False when it was a duplicate.</summary>
    private async Task<bool> HandleOnceAsync(MessageRoute route, object message, MessageContext context, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ServiceDbContext>();
        var handler = scope.ServiceProvider.GetRequiredService(route.HandlerType);

        try
        {
            var strategy = database.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                database.ChangeTracker.Clear();
                await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

                var seen = await database.InboxMessages
                    .AnyAsync(row => row.MessageId == context.MessageId && row.Handler == route.HandlerName, cancellationToken)
                    .ConfigureAwait(false);
                if (seen)
                {
                    await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                    return false;
                }

                await route.Invoke(handler, message, context, cancellationToken).ConfigureAwait(false);

                database.InboxMessages.Add(new InboxMessage
                {
                    MessageId = context.MessageId,
                    Handler = route.HandlerName,
                    EventType = context.EventType,
                    Source = context.Source,
                    HandledAt = clock.UtcNow,
                });

                await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                return true;
            }).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // The same message, delivered twice at once to two instances: the other one committed first, and the
            // inbox's primary key refused this one. Nothing of this attempt was kept. Anything else is rethrown.
            if (await AlreadyHandledAsync(route, context, cancellationToken).ConfigureAwait(false))
            {
                return false;
            }

            throw;
        }
    }

    private async Task<bool> AlreadyHandledAsync(MessageRoute route, MessageContext context, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ServiceDbContext>();
        return await database.InboxMessages
            .AnyAsync(row => row.MessageId == context.MessageId && row.Handler == route.HandlerName, cancellationToken)
            .ConfigureAwait(false);
    }

    private InboundDisposition.DeadLetter DeadLetter(InboundMessage inbound, string reason, string description)
    {
        var trimmed = description.Length > MaxDescriptionLength ? description[..MaxDescriptionLength] : description;
        MessagingTelemetry.DeadLettered.Add(1, new KeyValuePair<string, object?>("reason", reason));
        logger.LogError(
            "Message {BrokerMessageId} from {Source} was dead-lettered: {Reason}. {Description}",
            inbound.BrokerMessageId, inbound.Source.Key, reason, trimmed);
        return new InboundDisposition.DeadLetter(reason, trimmed);
    }

    private static bool TryReadEnvelope(InboundMessage inbound, out MessageContext context, out string problem)
    {
        context = null!;
        var properties = inbound.Properties;

        string? Text(string name) => properties.TryGetValue(name, out var value) ? value?.ToString() : null;

        var missing = new List<string>();

        if (!Guid.TryParse(Text(MessageEnvelope.MessageId), out var messageId))
        {
            missing.Add(MessageEnvelope.MessageId);
        }

        var eventType = Text(MessageEnvelope.EventType);
        if (string.IsNullOrWhiteSpace(eventType))
        {
            missing.Add(MessageEnvelope.EventType);
        }

        var occurredAt = properties.TryGetValue(MessageEnvelope.OccurredAt, out var occurred) ? ReadInstant(occurred) : null;
        if (occurredAt is null)
        {
            missing.Add(MessageEnvelope.OccurredAt);
        }

        var correlationId = Text(MessageEnvelope.CorrelationId);
        if (string.IsNullOrWhiteSpace(correlationId))
        {
            missing.Add(MessageEnvelope.CorrelationId);
        }

        var producer = Text(MessageEnvelope.Producer);
        if (string.IsNullOrWhiteSpace(producer))
        {
            missing.Add(MessageEnvelope.Producer);
        }

        Guid? causationId = null;
        if (Text(MessageEnvelope.CausationId) is { } causation)
        {
            if (Guid.TryParse(causation, out var parsed))
            {
                causationId = parsed;
            }
            else
            {
                missing.Add(MessageEnvelope.CausationId);
            }
        }

        Guid? householdId = null;
        if (Text(MessageEnvelope.HouseholdId) is { } household)
        {
            if (Guid.TryParse(household, out var parsed))
            {
                householdId = parsed;
            }
            else
            {
                missing.Add(MessageEnvelope.HouseholdId);
            }
        }

        if (missing.Count > 0)
        {
            problem = "The envelope's " + string.Join(", ", missing) + (missing.Count == 1 ? " is" : " are") + " missing or unreadable.";
            return false;
        }

        context = new MessageContext(
            messageId,
            eventType!,
            occurredAt!.Value,
            correlationId!,
            causationId,
            producer!,
            householdId,
            Text(MessageEnvelope.AccountId),
            inbound.DeliveryCount,
            inbound.Source.Key);
        problem = string.Empty;
        return true;
    }

    private static DateTimeOffset? ReadInstant(object? value) => value switch
    {
        DateTimeOffset instant => instant,
        DateTime time => new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Utc)),
        string text when DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed) => parsed,
        _ => null,
    };
}
