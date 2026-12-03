using System.Security.Cryptography;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Aspire.Hosting.Dotnet;

namespace PantryCooks.AppHost;

/// <summary>What every service is given, declared once in <c>AppHost.cs</c>.</summary>
internal sealed record PantryPlatform(
    IResourceBuilder<SqlServerDatabaseResource> Database,
    IResourceBuilder<AzureServiceBusResource> Messaging,
    IResourceBuilder<DotnetProjectResource> Migrations,
    IResourceBuilder<ParameterResource> SigningKey,
    IResourceBuilder<ParameterResource> FingerprintKey,
    EndpointReference GatewayInternalEndpoint);

/// <summary>A service the AppHost declared, and the credential it presents at the gateway's token endpoint.</summary>
internal sealed record PantryService(
    string Name,
    IResourceBuilder<DotnetProjectResource> Api,
    IResourceBuilder<ParameterResource> Credential);

/// <summary>
/// How a service and its topology are declared, so every one of the eleven gets the same wiring
/// (<c>.claude/rules/aspire.md</c>, <c>messaging.md</c>, <c>auth.md</c>).
/// </summary>
internal static class PantryServices
{
    /// <summary>Deliveries before Service Bus dead-letters a message itself (<c>MaxDeliveryCountExceeded</c>).</summary>
    public const int MaxDeliveryCount = 10;

    /// <summary>A message lock: longer than the consumer host's longest backoff (30 s), renewed while handled.</summary>
    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(1);

    /// <summary>
    /// A service's Api: the shared database (its own schema), Service Bus, the gateway's public key, its own
    /// credential for service tokens, and the idempotency key. It waits for the migrations and for what it uses,
    /// never for another service (<c>.claude/rules/aspire.md</c>, "Dependency order").
    /// </summary>
    /// <param name="builder">The application.</param>
    /// <param name="platform">The shared resources.</param>
    /// <param name="name">The service's name, lower case: its schema, audience, topic prefix and resource prefix.</param>
    /// <param name="projectPath">The Api project's path, relative to the AppHost.</param>
    public static PantryService AddPantryService(
        this IDistributedApplicationBuilder builder, PantryPlatform platform, string name, string projectPath)
    {
        var credential = builder.AddParameter(
            $"service-credential-{name}", new GenerateParameterDefault { MinLength = 32, Special = false }, secret: true, persist: true);

        var api = builder.AddDotnetProject($"{name}-api", projectPath)
            .WithReference(platform.Database).WaitFor(platform.Database)
            .WithReference(platform.Messaging).WaitFor(platform.Messaging)
            .WaitForCompletion(platform.Migrations)
            .WithReference(platform.GatewayInternalEndpoint)
            .WithEnvironment(async context =>
            {
                var privateKeyPem = await platform.SigningKey.Resource.GetValueAsync(context.CancellationToken).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("internal-token-signing-key did not resolve to a value.");
                context.EnvironmentVariables["GatewayToken__PublicKeyPem"] = DerivePublicKeyPem(privateKeyPem);
            })
            .WithEnvironment("ServiceIdentity__Name", name)
            .WithEnvironment("ServiceIdentity__Secret", credential)
            .WithEnvironment("Idempotency__FingerprintKey", platform.FingerprintKey)
            .WithHttpHealthCheck("/health");

        return new PantryService(name, api, credential);
    }

    /// <summary>
    /// A service's Worker: the same database, Service Bus and identity as its Api, and no HTTP endpoint, because a
    /// worker serves no requests (<c>.claude/rules/services.md</c>). It shares the Api's credential, since it is the
    /// same service asking: a second identity for one service would be a second thing to grant and revoke.
    /// </summary>
    /// <param name="builder">The application.</param>
    /// <param name="platform">The shared resources.</param>
    /// <param name="service">The service the worker belongs to, as <see cref="AddPantryService"/> declared it.</param>
    /// <param name="projectPath">The Worker project's path, relative to the AppHost.</param>
    public static IResourceBuilder<DotnetProjectResource> AddPantryWorker(
        this IDistributedApplicationBuilder builder, PantryPlatform platform, PantryService service, string projectPath) =>
        builder.AddDotnetProject($"{service.Name}-worker", projectPath)
            .WithReference(platform.Database).WaitFor(platform.Database)
            .WithReference(platform.Messaging).WaitFor(platform.Messaging)
            .WaitForCompletion(platform.Migrations)
            .WithEnvironment("ServiceIdentity__Name", service.Name)
            .WithEnvironment("ServiceIdentity__Secret", service.Credential)
            .WithEnvironment("Idempotency__FingerprintKey", platform.FingerprintKey);

    /// <summary>
    /// A publisher's topic, declared together with its first subscription: the emulator refuses a topic without
    /// one (PC-18). Returns the topic so further subscribers are added with <see cref="AddSubscriber"/>.
    /// </summary>
    public static IResourceBuilder<AzureServiceBusTopicResource> AddEventTopic(
        this IResourceBuilder<AzureServiceBusResource> messaging,
        string publisherService,
        string firstSubscriber,
        bool ordered,
        params string[] eventTypes)
    {
        var topic = messaging.AddServiceBusTopic($"{publisherService}-events");
        topic.AddSubscriber(firstSubscriber, ordered, eventTypes);
        return topic;
    }

    /// <summary>
    /// A consuming service's own subscription to a topic, named for the consumer and filtered to the event types it
    /// handles: one correlation rule on <c>EventType</c> per type, which Service Bus ORs together
    /// (<c>.claude/rules/messaging.md</c>, "Topology").
    /// </summary>
    public static IResourceBuilder<AzureServiceBusSubscriptionResource> AddSubscriber(
        this IResourceBuilder<AzureServiceBusTopicResource> topic, string consumerService, bool ordered, params string[] eventTypes)
    {
        if (eventTypes.Length == 0)
        {
            throw new ArgumentException("A subscription is filtered to the event types its consumer handles.", nameof(eventTypes));
        }

        return topic
            .AddServiceBusSubscription($"{topic.Resource.Name}-{consumerService}", consumerService)
            .WithProperties(subscription =>
            {
                subscription.MaxDeliveryCount = MaxDeliveryCount;
                subscription.LockDuration = LockDuration;
                subscription.DeadLetteringOnMessageExpiration = true;
                subscription.RequiresSession = ordered;

                foreach (var eventType in eventTypes)
                {
                    var rule = new AzureServiceBusRule(RuleName(eventType))
                    {
                        FilterType = AzureServiceBusFilterType.CorrelationFilter,
                        CorrelationFilter = new AzureServiceBusCorrelationFilter(),
                    };
                    rule.CorrelationFilter.Properties["EventType"] = eventType;
                    subscription.Rules.Add(rule);
                }
            });
    }

    /// <summary>A command queue: dead-letters what it cannot deliver, and is read by exactly one service.</summary>
    public static IResourceBuilder<AzureServiceBusQueueResource> AddCommandQueue(
        this IResourceBuilder<AzureServiceBusResource> messaging, string name) =>
        messaging.AddServiceBusQueue(name).WithProperties(queue =>
        {
            queue.MaxDeliveryCount = MaxDeliveryCount;
            queue.LockDuration = LockDuration;
            queue.DeadLetteringOnMessageExpiration = true;
        });

    /// <summary>
    /// The SubjectPublicKeyInfo PEM for the signing key: derived here rather than generated as a second parameter,
    /// so the two halves cannot drift apart.
    /// </summary>
    public static string DerivePublicKeyPem(string privateKeyPem)
    {
        using var ecdsa = ECDsa.Create();
        ecdsa.ImportFromPem(privateKeyPem);
        return ecdsa.ExportSubjectPublicKeyInfoPem();
    }

    /// <summary>A rule name Service Bus accepts: at most 50 characters of letters, digits, periods, hyphens, underscores.</summary>
    private static string RuleName(string eventType)
    {
        var name = new string([.. eventType.Select(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_' ? character : '-')]);
        return name.Length <= 50 ? name : name[..50];
    }
}
