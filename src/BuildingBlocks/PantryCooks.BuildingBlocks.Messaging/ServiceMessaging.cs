using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.BuildingBlocks.Messaging.Publishing;
using PantryCooks.BuildingBlocks.Persistence;

namespace PantryCooks.BuildingBlocks.Messaging;

/// <summary>Timing and concurrency of a service's messaging (section <c>Messaging</c>).</summary>
public sealed class MessagingOptions
{
    public const string SectionName = "Messaging";

    /// <summary>How often the dispatcher looks for due outbox rows when no commit has woken it.</summary>
    public TimeSpan OutboxPollInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>How often sent outbox rows, old inbox rows and expired idempotency keys are deleted.</summary>
    public TimeSpan PurgeInterval { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Messages handled at once per non-session source.</summary>
    public int MaxConcurrentCalls { get; set; } = 8;

    /// <summary>Sessions handled at once per session source, one message at a time each.</summary>
    public int MaxConcurrentSessions { get; set; } = 8;

    /// <summary>The longest wait before a failed delivery is given back; well inside a minute's message lock.</summary>
    public TimeSpan MaxHandlerBackoff { get; set; } = TimeSpan.FromSeconds(30);
}

/// <summary>Declares what a service consumes. Its topology — the subscriptions and queues — is declared in the AppHost.</summary>
public sealed class MessagingBuilder
{
    internal MessagingBuilder(IServiceCollection services, string serviceName)
    {
        Services = services;
        ServiceName = serviceName;
    }

    public IServiceCollection Services { get; }

    /// <summary>This service's name, which names its subscriptions.</summary>
    public string ServiceName { get; }

    internal MessageRoutes Routes { get; } = new();

    /// <summary>
    /// Handles an event from another service, on this service's own subscription to that service's topic:
    /// <c>&lt;producer&gt;-events/&lt;this service&gt;</c>.
    /// </summary>
    public MessagingBuilder Subscribe<TEvent, THandler>()
        where TEvent : class, IIntegrationEvent
        where THandler : class, IIntegrationMessageHandler<TEvent>
    {
        var type = MessageType.Of<TEvent>();
        var source = new MessageSource(type.Destination, ServiceName.ToLowerInvariant(), typeof(IOrderedMessage).IsAssignableFrom(typeof(TEvent)));
        return Add<TEvent, THandler>(source);
    }

    /// <summary>Handles a command sent to this service's own queue.</summary>
    public MessagingBuilder Receive<TCommand, THandler>()
        where TCommand : class, IIntegrationCommand
        where THandler : class, IIntegrationMessageHandler<TCommand>
    {
        var type = MessageType.Of<TCommand>();
        var source = new MessageSource(type.Destination, Subscription: null, typeof(IOrderedMessage).IsAssignableFrom(typeof(TCommand)));
        return Add<TCommand, THandler>(source);
    }

    private MessagingBuilder Add<TMessage, THandler>(MessageSource source)
        where TMessage : class, IIntegrationMessage
        where THandler : class, IIntegrationMessageHandler<TMessage>
    {
        Routes.Add(MessageRoutes.RouteFor<TMessage, THandler>(source));
        Services.TryAddScoped<THandler>();
        return this;
    }
}

public static class ServiceMessaging
{
    /// <summary>The Service Bus resource every service references (<c>.claude/rules/aspire.md</c>).</summary>
    public const string ConnectionName = "messaging";

    /// <summary>
    /// Adds Service Bus to a service: the outbox dispatcher for what it publishes and, when
    /// <paramref name="configure"/> declares any, the consumer host for what it handles. Requires the service's
    /// context to have been added with <c>AddServiceDbContext</c> first.
    /// </summary>
    public static TBuilder AddServiceMessaging<TBuilder>(this TBuilder builder, Action<MessagingBuilder>? configure = null)
        where TBuilder : IHostApplicationBuilder
    {
        var serviceName = ServiceNameOf(builder.Services);

        // The client, its health check and its tracing, from the connection string the AppHost hands over.
        builder.AddAzureServiceBusClient(ConnectionName);

        builder.Services.AddOptions<MessagingOptions>()
            .Bind(builder.Configuration.GetSection(MessagingOptions.SectionName))
            .Validate(options => options.MaxHandlerBackoff > TimeSpan.Zero && options.MaxHandlerBackoff < TimeSpan.FromMinutes(1),
                "Messaging:MaxHandlerBackoff must be positive and shorter than a message lock.")
            .Validate(options => options.OutboxPollInterval > TimeSpan.Zero, "Messaging:OutboxPollInterval must be positive.")
            .ValidateOnStart();

        builder.Services.AddSingleton<IMessagePublisher, ServiceBusMessagePublisher>();
        AddMessagingCore(builder.Services, serviceName, configure);

        return builder;
    }

    /// <summary>Everything but the transport, so tests can run the dispatcher and processor without a broker.</summary>
    internal static MessagingBuilder AddMessagingCore(
        IServiceCollection services, string serviceName, Action<MessagingBuilder>? configure)
    {
        services.TryAddScoped<OutboxDispatcher>();
        services.AddHostedService<OutboxDispatcherService>();

        var messaging = new MessagingBuilder(services, serviceName);
        configure?.Invoke(messaging);

        services.AddSingleton(messaging.Routes);
        services.TryAddSingleton<MessageProcessor>();

        if (messaging.Routes.Sources.Count > 0)
        {
            services.AddHostedService<ServiceBusConsumerHost>();
        }

        return messaging;
    }

    private static string ServiceNameOf(IServiceCollection services) =>
        services
            .Select(descriptor => descriptor.ImplementationInstance)
            .OfType<ServiceRegistration>()
            .LastOrDefault()?.ServiceName
        ?? throw new InvalidOperationException(
            "AddServiceMessaging needs the service's context: call AddServiceDbContext<TContext>() first.");
}
