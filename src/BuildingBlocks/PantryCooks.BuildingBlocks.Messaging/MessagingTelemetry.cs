using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace PantryCooks.BuildingBlocks.Messaging;

/// <summary>
/// The messaging spans and counters. ServiceDefaults subscribes to every <c>PantryCooks.*</c> source and meter, so
/// a trace runs from the request that wrote a message, through its publish, to each consumer's handling.
/// </summary>
internal static class MessagingTelemetry
{
    public const string Name = "PantryCooks.Messaging";

    public static readonly ActivitySource Source = new(Name);

    private static readonly Meter Meter = new(Name);

    public static readonly Counter<long> Published = Meter.CreateCounter<long>(
        "pantrycooks.outbox.published", description: "Outbox messages the broker accepted.");

    public static readonly Counter<long> PublishFailures = Meter.CreateCounter<long>(
        "pantrycooks.outbox.publish_failures", description: "Outbox send attempts that failed and will be retried.");

    public static readonly Counter<long> Failed = Meter.CreateCounter<long>(
        "pantrycooks.outbox.failed", description: "Outbox messages given up on after every attempt; each needs a replay.");

    public static readonly Counter<long> Handled = Meter.CreateCounter<long>(
        "pantrycooks.inbox.handled", description: "Inbound messages a handler handled and committed.");

    public static readonly Counter<long> Duplicates = Meter.CreateCounter<long>(
        "pantrycooks.inbox.duplicates", description: "Inbound messages already in the inbox, completed without handling.");

    public static readonly Counter<long> Ignored = Meter.CreateCounter<long>(
        "pantrycooks.inbox.ignored", description: "Inbound messages of a type this service does not handle.");

    public static readonly Counter<long> DeadLettered = Meter.CreateCounter<long>(
        "pantrycooks.inbox.dead_lettered", description: "Inbound messages sent to the dead-letter queue, by reason.");

    public static readonly Counter<long> Abandoned = Meter.CreateCounter<long>(
        "pantrycooks.inbox.abandoned", description: "Inbound messages abandoned after a transient failure, for redelivery.");

    /// <summary>Starts a span whose parent is the W3C trace context a message carries, when it carries one.</summary>
    public static Activity? StartLinked(string name, ActivityKind kind, string? traceParent)
    {
        var parent = traceParent is not null && ActivityContext.TryParse(traceParent, null, out var context)
            ? context
            : default;

        return Source.StartActivity(name, kind, parent);
    }
}
