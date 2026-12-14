using System.Security.Cryptography;
using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.BuildingBlocks.Messaging.Publishing;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.BuildingBlocks.Testing;

/// <summary>A clock a test sets and moves.</summary>
public sealed class TestClock(DateTimeOffset start) : IClock
{
    public TestClock()
        : this(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero))
    {
    }

    public DateTimeOffset UtcNow { get; private set; } = start;

    public void Advance(TimeSpan by) => UtcNow += by;

    public void Set(DateTimeOffset instant) => UtcNow = instant;
}

/// <summary>What a dispatch pass did.</summary>
public sealed record DispatchResult(int Claimed, int Sent, int Retrying, int Failed);

/// <summary>A message the outbox dispatcher handed to the broker, as the broker would have received it.</summary>
public sealed record PublishedMessage(
    string Destination, string EventType, string Body, string? SessionId, IReadOnlyDictionary<string, object> Properties);

/// <summary>One outbox row as a test reads it. The entity itself is internal to the building blocks.</summary>
public sealed record OutboxRow(
    Guid Id,
    string EventType,
    string Destination,
    string Body,
    string CorrelationId,
    Guid? CausationId,
    Guid? HouseholdId,
    string? AccountId,
    string? SessionId,
    DateTimeOffset OccurredAt,
    OutboxMessageStatus Status,
    int Attempts,
    DateTimeOffset AvailableAt,
    string? LastError)
{
    internal static OutboxRow From(OutboxMessage message) => new(
        message.Id, message.EventType, message.Destination, message.Body, message.CorrelationId, message.CausationId,
        message.HouseholdId, message.AccountId, message.SessionId, message.OccurredAt, message.Status, message.Attempts,
        message.AvailableAt, message.LastError);
}

/// <summary>One recorded funnel event as a test reads it. The row itself is internal to the building blocks.</summary>
public sealed record AnalyticsRow(
    Guid Id,
    string EventName,
    int Version,
    string Service,
    Guid? AccountId,
    string SpanId,
    DateTimeOffset OccurredAt,
    string Fields)
{
    internal static AnalyticsRow From(AnalyticsEventRow row) => new(
        row.Id, row.EventName, row.Version, row.Service, row.AccountId, row.SpanId, row.OccurredAt, row.Fields);
}

/// <summary>One recorded admin action as a test reads it. The row itself is internal to the building blocks.</summary>
public sealed record AdminAuditRow(
    Guid Id,
    string Action,
    string Service,
    string Subject,
    Guid? SubjectId,
    string? SubjectKey,
    Guid? ActorAccountId,
    string ActorRole,
    string? Reason,
    string? FromState,
    string? ToState,
    string CorrelationId,
    DateTimeOffset At)
{
    internal static AdminAuditRow From(AdminAuditEntryRow row) => new(
        row.Id, row.Action, row.Service, row.Subject, row.SubjectId, row.SubjectKey, row.ActorAccountId, row.ActorRole,
        row.Reason, row.FromState, row.ToState, row.CorrelationId, row.At);
}

/// <summary>What one analytics sweep did.</summary>
public sealed record AnalyticsSweepResult(int Anonymised, int Deleted);

/// <summary>What the consumer host decided about one delivery.</summary>
public sealed record DeliveryResult(DeliveryKind Kind, string? Outcome, string? Reason, string? Description, TimeSpan Delay);

public enum DeliveryKind
{
    Completed,
    DeadLettered,
    Abandoned,
}

/// <summary>
/// A service's persistence and messaging on in-memory SQLite, with no broker: the outbox dispatcher sends to a
/// recording publisher, and the consumer pipeline takes deliveries the test hands it. What runs is the building
/// blocks' own code — the outbox, the dispatcher's claim and backoff, the inbox and the dead-letter decisions —
/// over a real relational database with real transactions.
/// </summary>
/// <remarks>
/// SQLite has no schemas and ignores the service's; <c>SchemaOwnershipTests</c> checks those against the SQL
/// Server model. Nothing here is a hosted service: a test runs a dispatch pass or a delivery when it chooses.
/// </remarks>
public sealed class ServiceTestHost<TContext> : IAsyncDisposable where TContext : ServiceDbContext
{
    private readonly SqliteConnection connection;
    private readonly RecordingPublisher publisher;

    private ServiceTestHost(SqliteConnection connection, ServiceProvider services, RecordingPublisher publisher, TestClock clock)
    {
        this.connection = connection;
        Services = services;
        this.publisher = publisher;
        Clock = clock;
    }

    public ServiceProvider Services { get; }

    public TestClock Clock { get; }

    /// <summary>Every message the dispatcher has sent, in the order it sent them.</summary>
    public IReadOnlyList<PublishedMessage> Published => publisher.Published;

    /// <summary>Makes the broker refuse every send while <paramref name="refuse"/> says so.</summary>
    /// <param name="refuse">Which messages the broker refuses.</param>
    /// <param name="permanently">Whether the broker says the refusal will never change (no such topic, say).</param>
    public void RefusePublishingWhen(Func<OutboxRow, bool> refuse, bool permanently = false)
    {
        publisher.Refuse = refuse;
        publisher.Permanently = permanently;
    }

    /// <summary>The service's outbox, oldest first.</summary>
    public Task<List<OutboxRow>> OutboxAsync() =>
        QueryAsync(async context => (await context.OutboxMessages.AsNoTracking().OrderBy(row => row.OccurredAt).ToListAsync()
            .ConfigureAwait(false)).Select(OutboxRow.From).ToList());

    /// <summary>
    /// Deletes the outbox rows the dispatcher has not sent, as a host that stopped between two saves would have
    /// lost them. For a test about what a service does when work it asked for never left.
    /// </summary>
    /// <returns>How many rows were lost.</returns>
    public Task<int> LoseUnsentMessagesAsync() => InScopeAsync(async provider =>
    {
        var context = provider.GetRequiredService<TContext>();
        var unsent = await context.OutboxMessages
            .Where(row => row.Status != OutboxMessageStatus.Sent)
            .ToListAsync().ConfigureAwait(false);

        context.OutboxMessages.RemoveRange(unsent);
        await context.SaveChangesAsync().ConfigureAwait(false);
        return unsent.Count;
    });

    /// <summary>How many messages the service's handlers have recorded as handled.</summary>
    public Task<int> InboxCountAsync() => QueryAsync(context => context.InboxMessages.CountAsync());

    /// <summary>The funnel events this service has written, oldest first.</summary>
    public Task<List<AnalyticsRow>> AnalyticsAsync() =>
        QueryAsync(async context => (await context.AnalyticsEvents.AsNoTracking().OrderBy(row => row.OccurredAt).ToListAsync()
            .ConfigureAwait(false)).Select(AnalyticsRow.From).ToList());

    /// <summary>The admin actions this service has recorded, oldest first.</summary>
    public Task<List<AdminAuditRow>> AdminAuditAsync() =>
        QueryAsync(async context => (await context.AdminAuditEntries.AsNoTracking().OrderBy(row => row.At).ThenBy(row => row.Id)
            .ToListAsync().ConfigureAwait(false)).Select(AdminAuditRow.From).ToList());

    /// <summary>
    /// Runs <paramref name="statement"/> against the host's SQLite database, for a test that needs the database's own
    /// answer rather than EF's — that the audit log's trigger refuses an update or a delete, say.
    /// </summary>
    public Task ExecuteSqlAsync(string statement) =>
        QueryAsync(async context =>
        {
            await context.Database.ExecuteSqlRawAsync(statement).ConfigureAwait(false);
            return 0;
        });

    /// <summary>How many recorded events were dropped rather than written, since this host started.</summary>
    public long AnalyticsDropped => Services.GetRequiredService<AnalyticsBuffer>().Dropped;

    /// <summary>One write pass, as the background writer would run it. Returns how many rows it wrote.</summary>
    public async Task<int> WriteAnalyticsAsync()
    {
        var written = 0;
        while (await Services.GetRequiredService<AnalyticsWriter>().WritePendingAsync(CancellationToken.None)
            .ConfigureAwait(false) is { Written: > 0 } pass)
        {
            written += pass.Written;
        }

        return written;
    }

    /// <summary>One retention sweep, as the writer would run it: accounts dropped, then rows deleted.</summary>
    public async Task<AnalyticsSweepResult> SweepAnalyticsAsync()
    {
        var (anonymised, deleted) = await Services.GetRequiredService<AnalyticsWriter>()
            .SweepAsync(CancellationToken.None).ConfigureAwait(false);
        return new AnalyticsSweepResult(anonymised, deleted);
    }

    /// <param name="serviceName">The service's name, as its events' first segment, e.g. <c>SamplePublisher</c>.</param>
    /// <param name="configureServices">The service's own registrations: its layers and anything they need.</param>
    /// <param name="messaging">What the service consumes, as its <c>Program.cs</c> declares it.</param>
    public static async Task<ServiceTestHost<TContext>> CreateAsync(
        string serviceName,
        Action<IServiceCollection>? configureServices = null,
        Action<MessagingBuilder>? messaging = null)
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync().ConfigureAwait(false);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Idempotency:FingerprintKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            })
            .Build();

        var clock = new TestClock();
        var publisher = new RecordingPublisher();
        var services = new ServiceCollection();

        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Warning));
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton(clock);
        services.AddSingleton<IClock>(clock);
        services.AddSingleton(TimeProvider.System);

        var schema = ServicePersistence.SchemaOf<TContext>();
        ServicePersistence.AddServicePersistenceCore(services, configuration, serviceName, schema);
        services.AddDbContext<TContext>((provider, options) => options
            .UseSqlite(connection)
            .AddInterceptors(
                provider.GetRequiredService<OutboxSignalInterceptor>(),
                provider.GetRequiredService<AdminAuditAppendOnlyInterceptor>()));
        services.AddScoped<ServiceDbContext>(provider => provider.GetRequiredService<TContext>());

        services.AddOptions<MessagingOptions>();
        services.AddSingleton<IMessagePublisher>(publisher);
        ServiceMessaging.AddMessagingCore(services, serviceName, messaging);

        configureServices?.Invoke(services);

        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        await using (var scope = provider.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<TContext>();
            await context.Database.EnsureCreatedAsync().ConfigureAwait(false);

            // EnsureCreated runs no migration, so the audit log's append-only trigger would not exist: a test that
            // proves a recorded action cannot be changed must prove it against the database, as a deployment has it.
            await AdminAuditAppendOnly.CreateSqliteAsync(context).ConfigureAwait(false);
        }

        return new ServiceTestHost<TContext>(connection, provider, publisher, clock);
    }

    /// <summary>Runs <paramref name="work"/> in a fresh scope, as one request or one handler would.</summary>
    public async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        await using var scope = Services.CreateAsyncScope();
        return await work(scope.ServiceProvider).ConfigureAwait(false);
    }

    public Task InScopeAsync(Func<IServiceProvider, Task> work) =>
        InScopeAsync<object?>(async provider =>
        {
            await work(provider).ConfigureAwait(false);
            return null;
        });

    /// <summary>Reads the service's own tables in a fresh scope.</summary>
    public Task<T> QueryAsync<T>(Func<TContext, Task<T>> query) =>
        InScopeAsync(provider => query(provider.GetRequiredService<TContext>()));

    /// <summary>One dispatch pass, as the background dispatcher would run it.</summary>
    public async Task<DispatchResult> DispatchAsync()
    {
        var summary = await InScopeAsync(provider => provider.GetRequiredService<OutboxDispatcher>().DispatchDueAsync(CancellationToken.None))
            .ConfigureAwait(false);
        return new DispatchResult(summary.Claimed, summary.Sent, summary.Retrying, summary.Failed);
    }

    /// <summary>Deletes what is past its retention, as the dispatcher's hourly purge would.</summary>
    public Task<int> PurgeAsync() =>
        InScopeAsync(provider => provider.GetRequiredService<OutboxDispatcher>().PurgeAsync(CancellationToken.None));

    /// <summary>
    /// Delivers <paramref name="message"/> to the consumer host as the broker would, on the source the service
    /// declared for its type, with a complete envelope that <paramref name="envelope"/> may change.
    /// </summary>
    public Task<DeliveryResult> DeliverAsync<TMessage>(
        TMessage message, Action<Envelope>? envelope = null, int deliveryCount = 1)
        where TMessage : class, IIntegrationMessage
    {
        var type = MessageType.Of(message.GetType());
        var built = Envelope.For(type, Clock.UtcNow);
        envelope?.Invoke(built);

        return DeliverRawAsync(
            type.EventType,
            built.ToProperties(),
            new BinaryData(JsonSerializer.SerializeToUtf8Bytes(message, message.GetType(), MessageEnvelope.JsonOptions)),
            deliveryCount);
    }

    /// <summary>
    /// Delivers raw properties and body on the source that handles <paramref name="routedEventType"/>, or the
    /// service's only source when it handles nothing by that name.
    /// </summary>
    public async Task<DeliveryResult> DeliverRawAsync(
        string routedEventType, IDictionary<string, object> properties, BinaryData body, int deliveryCount = 1)
    {
        var routes = Services.GetRequiredService<MessageRoutes>();
        var source = routes.All.FirstOrDefault(route => route.EventType == routedEventType)?.Source
            ?? routes.Sources.FirstOrDefault()
            ?? throw new InvalidOperationException("The service consumes nothing.");

        var inbound = new InboundMessage(
            source, properties.TryGetValue(MessageEnvelope.MessageId, out var id) ? id?.ToString() : null,
            properties.ToDictionary(pair => pair.Key, pair => pair.Value), body, deliveryCount);

        var disposition = await Services.GetRequiredService<MessageProcessor>()
            .ProcessAsync(inbound, CancellationToken.None).ConfigureAwait(false);

        return disposition switch
        {
            InboundDisposition.Complete complete => new DeliveryResult(DeliveryKind.Completed, complete.Outcome, null, null, TimeSpan.Zero),
            InboundDisposition.DeadLetter dead => new DeliveryResult(DeliveryKind.DeadLettered, null, dead.Reason, dead.Description, TimeSpan.Zero),
            InboundDisposition.Abandon abandon => new DeliveryResult(DeliveryKind.Abandoned, null, null, null, abandon.Delay),
            _ => throw new InvalidOperationException($"Unknown disposition {disposition}."),
        };
    }

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync().ConfigureAwait(false);
        await connection.DisposeAsync().ConfigureAwait(false);
    }

    private sealed class RecordingPublisher : IMessagePublisher
    {
        private readonly List<PublishedMessage> published = [];

        public Func<OutboxRow, bool> Refuse { get; set; } = _ => false;

        public bool Permanently { get; set; }

        public IReadOnlyList<PublishedMessage> Published
        {
            get
            {
                lock (published)
                {
                    return [.. published];
                }
            }
        }

        public Task PublishAsync(OutboxMessage message, string producer, string? traceParent, CancellationToken cancellationToken)
        {
            if (Refuse(OutboxRow.From(message)))
            {
                throw Permanently
                    ? new ServiceBusException(isTransient: false, "The test broker has no such entity.")
                    : new ServiceBusException("The test broker refused the message.", ServiceBusFailureReason.ServiceBusy);
            }

            var busMessage = ServiceBusMessagePublisher.ToServiceBusMessage(message, producer, traceParent);
            lock (published)
            {
                published.Add(new PublishedMessage(
                    message.Destination,
                    message.EventType,
                    busMessage.Body.ToString(),
                    busMessage.SessionId,
                    new Dictionary<string, object>(busMessage.ApplicationProperties)));
            }

            return Task.CompletedTask;
        }
    }
}

/// <summary>The envelope of a delivery a test makes, complete unless the test changes it.</summary>
public sealed class Envelope
{
    public Guid? MessageId { get; set; }

    public string? EventType { get; set; }

    public DateTimeOffset? OccurredAt { get; set; }

    public string? CorrelationId { get; set; }

    public Guid? CausationId { get; set; }

    public string? Producer { get; set; }

    public Guid? HouseholdId { get; set; }

    public string? AccountId { get; set; }

    /// <summary>Extra application properties, as a newer producer might add.</summary>
    public Dictionary<string, object> Extra { get; } = [];

    internal static Envelope For(MessageType type, DateTimeOffset now) => new()
    {
        MessageId = Guid.NewGuid(),
        EventType = type.EventType,
        OccurredAt = now,
        CorrelationId = Guid.NewGuid().ToString("N"),
        Producer = type.Service,
    };

    public IDictionary<string, object> ToProperties()
    {
        var properties = new Dictionary<string, object>(StringComparer.Ordinal);

        void Set(string name, object? value)
        {
            if (value is not null)
            {
                properties[name] = value;
            }
        }

        Set(MessageEnvelope.MessageId, MessageId?.ToString());
        Set(MessageEnvelope.EventType, EventType);
        Set(MessageEnvelope.OccurredAt, OccurredAt?.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        Set(MessageEnvelope.CorrelationId, CorrelationId);
        Set(MessageEnvelope.CausationId, CausationId?.ToString());
        Set(MessageEnvelope.Producer, Producer);
        Set(MessageEnvelope.HouseholdId, HouseholdId?.ToString());
        Set(MessageEnvelope.AccountId, AccountId);

        foreach (var (name, value) in Extra)
        {
            properties[name] = value;
        }

        return properties;
    }
}
