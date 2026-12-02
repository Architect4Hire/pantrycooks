using System.Diagnostics.CodeAnalysis;
using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.BuildingBlocks.Messaging.Consuming;

/// <summary>Where messages arrive from: a topic's subscription, or a queue.</summary>
/// <param name="EntityPath">The topic or queue name.</param>
/// <param name="Subscription">The subscription, named for the consuming service; null for a queue.</param>
/// <param name="RequiresSession">Whether it is read in per-session order (it carries ordered messages).</param>
internal sealed record MessageSource(string EntityPath, string? Subscription, bool RequiresSession)
{
    /// <summary><c>topic/subscriptions/name</c> or the queue name: how a source is named in logs and the inbox.</summary>
    public string Key => Subscription is null ? EntityPath : $"{EntityPath}/subscriptions/{Subscription}";
}

/// <summary>One handled message type on one source.</summary>
internal sealed record MessageRoute(
    MessageSource Source,
    string EventType,
    Type MessageType,
    Type HandlerType,
    Func<object, object, MessageContext, CancellationToken, Task> Invoke)
{
    /// <summary>The handler's stable name in the inbox.</summary>
    public string HandlerName => HandlerType.FullName ?? HandlerType.Name;
}

/// <summary>The sources a service reads and what it handles on each, as <see cref="MessagingBuilder"/> declared them.</summary>
internal sealed class MessageRoutes
{
    private readonly Dictionary<(string Source, string EventType), MessageRoute> routes = [];
    private readonly Dictionary<string, MessageSource> sources = new(StringComparer.Ordinal);

    public IReadOnlyCollection<MessageSource> Sources => sources.Values;

    public IReadOnlyCollection<MessageRoute> All => routes.Values;

    public void Add(MessageRoute route)
    {
        if (sources.TryGetValue(route.Source.Key, out var existing) && existing != route.Source)
        {
            throw new InvalidOperationException(
                $"{route.Source.Key} is declared both with and without sessions. Every ordered message on one source must agree.");
        }

        if (!routes.TryAdd((route.Source.Key, route.EventType), route))
        {
            throw new InvalidOperationException(
                $"{route.EventType} on {route.Source.Key} already has a handler. One handler per message type per source.");
        }

        sources[route.Source.Key] = route.Source;
    }

    public bool TryGet(MessageSource source, string eventType, [NotNullWhen(true)] out MessageRoute? route) =>
        routes.TryGetValue((source.Key, eventType), out route);

    internal static MessageRoute RouteFor<TMessage, THandler>(MessageSource source)
        where TMessage : class, IIntegrationMessage
        where THandler : class, IIntegrationMessageHandler<TMessage> =>
        new(
            source,
            MessageType.Of<TMessage>().EventType,
            typeof(TMessage),
            typeof(THandler),
            (handler, message, context, cancellationToken) =>
                ((THandler)handler).HandleAsync((TMessage)message, context, cancellationToken));
}
