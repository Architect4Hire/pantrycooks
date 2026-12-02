using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace PantryCooks.BuildingBlocks.Messaging.Consuming;

/// <summary>
/// One Service Bus processor per source the service reads, in peek-lock mode with completion by hand: the
/// <see cref="MessageProcessor"/> decides, and this applies the decision.
/// </summary>
/// <remarks>
/// A broker that cannot be reached is the processor's own error loop, retried with backoff by the SDK and logged
/// here; the service stays up and reports degraded (<c>.claude/rules/services.md</c>, "Operation").
/// </remarks>
internal sealed class ServiceBusConsumerHost(
    ServiceBusClient client,
    MessageRoutes routes,
    MessageProcessor processor,
    IOptions<MessagingOptions> options,
    ILogger<ServiceBusConsumerHost> logger) : IHostedService, IAsyncDisposable
{
    private readonly List<ServiceBusProcessor> processors = [];
    private readonly List<ServiceBusSessionProcessor> sessionProcessors = [];

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        foreach (var source in routes.Sources)
        {
            if (source.RequiresSession)
            {
                var sessionOptions = new ServiceBusSessionProcessorOptions
                {
                    AutoCompleteMessages = false,
                    MaxConcurrentSessions = options.Value.MaxConcurrentSessions,
                    MaxConcurrentCallsPerSession = 1,
                    PrefetchCount = 0,
                };

                var sessionProcessor = source.Subscription is null
                    ? client.CreateSessionProcessor(source.EntityPath, sessionOptions)
                    : client.CreateSessionProcessor(source.EntityPath, source.Subscription, sessionOptions);

                sessionProcessor.ProcessMessageAsync += args => HandleAsync(
                    source, args.Message, args.CancellationToken,
                    () => args.CompleteMessageAsync(args.Message, args.CancellationToken),
                    (reason, description) => args.DeadLetterMessageAsync(args.Message, reason, description, args.CancellationToken),
                    () => args.AbandonMessageAsync(args.Message, cancellationToken: args.CancellationToken));
                sessionProcessor.ProcessErrorAsync += args => OnErrorAsync(source, args);

                sessionProcessors.Add(sessionProcessor);
                await sessionProcessor.StartProcessingAsync(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                var processorOptions = new ServiceBusProcessorOptions
                {
                    AutoCompleteMessages = false,
                    MaxConcurrentCalls = options.Value.MaxConcurrentCalls,
                    PrefetchCount = 0,
                };

                var busProcessor = source.Subscription is null
                    ? client.CreateProcessor(source.EntityPath, processorOptions)
                    : client.CreateProcessor(source.EntityPath, source.Subscription, processorOptions);

                busProcessor.ProcessMessageAsync += args => HandleAsync(
                    source, args.Message, args.CancellationToken,
                    () => args.CompleteMessageAsync(args.Message, args.CancellationToken),
                    (reason, description) => args.DeadLetterMessageAsync(args.Message, reason, description, args.CancellationToken),
                    () => args.AbandonMessageAsync(args.Message, cancellationToken: args.CancellationToken));
                busProcessor.ProcessErrorAsync += args => OnErrorAsync(source, args);

                processors.Add(busProcessor);
                await busProcessor.StartProcessingAsync(cancellationToken).ConfigureAwait(false);
            }

            logger.LogInformation("Consuming {Source}.", source.Key);
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        foreach (var busProcessor in processors)
        {
            await busProcessor.StopProcessingAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (var sessionProcessor in sessionProcessors)
        {
            await sessionProcessor.StopProcessingAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var busProcessor in processors)
        {
            await busProcessor.DisposeAsync().ConfigureAwait(false);
        }

        foreach (var sessionProcessor in sessionProcessors)
        {
            await sessionProcessor.DisposeAsync().ConfigureAwait(false);
        }
    }

    private async Task HandleAsync(
        MessageSource source,
        ServiceBusReceivedMessage message,
        CancellationToken cancellationToken,
        Func<Task> complete,
        Func<string, string, Task> deadLetter,
        Func<Task> abandon)
    {
        var inbound = new InboundMessage(
            source, message.MessageId, message.ApplicationProperties, message.Body, message.DeliveryCount);

        var disposition = await processor.ProcessAsync(inbound, cancellationToken).ConfigureAwait(false);
        await SettleAsync(disposition, new Settlement(complete, deadLetter, abandon), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Applies the processor's decision to the message: the one place each disposition meets the broker.</summary>
    internal static async Task SettleAsync(InboundDisposition disposition, IMessageSettlement settlement, CancellationToken cancellationToken)
    {
        switch (disposition)
        {
            case InboundDisposition.Complete:
                await settlement.CompleteAsync().ConfigureAwait(false);
                break;

            case InboundDisposition.DeadLetter(var reason, var description):
                await settlement.DeadLetterAsync(reason, description).ConfigureAwait(false);
                break;

            case InboundDisposition.Abandon(var delay):
                // The backoff is held under the message's lock, which the processor renews, then the message is
                // given back. Service Bus has no native delayed abandon; the alternatives — a scheduled copy, or
                // deferral — each need a second message to keep in step with the first (PC-21).
                if (delay > TimeSpan.Zero)
                {
                    try
                    {
                        await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        // Shutting down: give it back now.
                    }
                }

                await settlement.AbandonAsync().ConfigureAwait(false);
                break;

            default:
                throw new InvalidOperationException($"Unknown disposition {disposition}.");
        }
    }

    private sealed record Settlement(Func<Task> Complete, Func<string, string, Task> DeadLetter, Func<Task> Abandon)
        : IMessageSettlement
    {
        public Task CompleteAsync() => Complete();

        public Task DeadLetterAsync(string reason, string description) => DeadLetter(reason, description);

        public Task AbandonAsync() => Abandon();
    }

    private Task OnErrorAsync(MessageSource source, ProcessErrorEventArgs args)
    {
        logger.LogWarning(args.Exception,
            "Service Bus reported an error on {Source} ({ErrorSource}); the processor keeps retrying.",
            source.Key, args.ErrorSource);
        return Task.CompletedTask;
    }
}

/// <summary>What can be done with a received message: the broker's three verbs, behind a seam tests can fake.</summary>
internal interface IMessageSettlement
{
    Task CompleteAsync();

    Task DeadLetterAsync(string reason, string description);

    Task AbandonAsync();
}
