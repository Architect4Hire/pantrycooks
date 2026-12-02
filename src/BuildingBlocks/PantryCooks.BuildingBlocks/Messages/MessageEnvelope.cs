using System.Text.Json;
using System.Text.Json.Serialization;

namespace PantryCooks.BuildingBlocks.Messages;

/// <summary>
/// The application properties every PantryCooks message carries (<c>.claude/rules/messaging.md</c>, "Envelope").
/// The body is the JSON contract; everything a broker filter, a consumer's inbox or a trace needs is here.
/// </summary>
public static class MessageEnvelope
{
    /// <summary>A GUID, stable across retries: the outbox row's id. Also the Service Bus <c>MessageId</c>.</summary>
    public const string MessageId = "MessageId";

    /// <summary><c>&lt;Service&gt;.&lt;Name&gt;.v&lt;N&gt;</c>. Subscription filters match on it.</summary>
    public const string EventType = "EventType";

    /// <summary>When the state change happened, UTC.</summary>
    public const string OccurredAt = "OccurredAt";

    /// <summary>The request's correlation id, carried through every message it causes.</summary>
    public const string CorrelationId = "CorrelationId";

    /// <summary>The id of the message whose handling caused this one, when there was one.</summary>
    public const string CausationId = "CausationId";

    /// <summary>The service that wrote it to its outbox.</summary>
    public const string Producer = "Producer";

    public const string HouseholdId = "HouseholdId";

    public const string AccountId = "AccountId";

    /// <summary>W3C trace context of the request that wrote the message, so one trace spans producer and consumer.</summary>
    public const string TraceParent = "traceparent";

    /// <summary>The body's serialization: web defaults, and a reader that skips fields it does not know.</summary>
    public static JsonSerializerOptions JsonOptions { get; } = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
    };
}
