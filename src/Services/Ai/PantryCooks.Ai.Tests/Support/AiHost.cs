extern alias AiWorker;

using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PantryCooks.Ai.Api.Consumers;
using PantryCooks.Ai.Contracts;
using PantryCooks.Ai.Domain;
using PantryCooks.Ai.Domain.Facade;
using PantryCooks.Ai.Domain.Managers;
using PantryCooks.Ai.Domain.Gateways;
using PantryCooks.Ai.Domain.Managers.Metering;
using PantryCooks.Ai.Domain.Managers.Moderation;
using PantryCooks.Ai.Domain.Managers.Prompts;
using PantryCooks.Ai.Domain.Managers.RecipeAssist;
using PantryCooks.Ai.Domain.Managers.Tasks;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Identity.Contracts;

namespace PantryCooks.Ai.Tests.Support;

/// <summary>
/// The AI domain on in-memory SQLite (<see cref="ServiceTestHost{TContext}"/>), with a fake provider and whichever
/// capabilities the test registers. Each call runs in a fresh scope, as one request or one handler would.
/// </summary>
/// <remarks>
/// The host registers the real consumers and drives them the way the broker would, so a run is proved through the
/// consumer host with its inbox and its transaction rather than by calling a facade and hoping the wiring matches.
/// </remarks>
public sealed class AiHost : IAsyncDisposable
{
    private AiHost(ServiceTestHost<AiDbContext> host, TestCaller caller, FakeChatClient provider, bool withCapability)
    {
        Host = host;
        Caller = caller;
        Provider = provider;
        Capability = withCapability
            ? host.Services.GetServices<IAiTaskHandler>().OfType<TestTaskHandler>().Single()
            : null;
    }

    public ServiceTestHost<AiDbContext> Host { get; }

    /// <summary>Who is asking. The service itself by default, as a worker is.</summary>
    public TestCaller Caller { get; }

    /// <summary>What the model does next, and what it was sent.</summary>
    public FakeChatClient Provider { get; }

    /// <summary>
    /// The capability this host registered, or null when it registered none — which is the AI service's shipped state
    /// in RP.3.3.
    /// </summary>
    public TestTaskHandler? Capability { get; }

    /// <summary>
    /// Community's queue, where the moderation-scoring capability reads the item it was asked about; null on a host
    /// that does not run it.
    /// </summary>
    public FakeModerationQueue? Queue { get; private set; }

    /// <summary>
    /// Recipes' draft read, where the three submission-assist capabilities read the recipe they were asked to read
    /// over; null on a host that does not run them.
    /// </summary>
    public FakeRecipeDrafts? Drafts { get; private set; }

    /// <summary>The three kinds the submission assist offers (AI-04, RP.3.6).</summary>
    private static string[] AssistKinds =>
        [AiTaskKinds.RecipeTags, AiTaskKinds.RecipeLineParse, AiTaskKinds.RecipeNutrition];

    /// <summary>
    /// Builds a host.
    /// </summary>
    /// <param name="withCapability">
    /// Whether to register <see cref="TestTaskHandler"/> and its catalogue entry. False is the AI service's shipped
    /// state in RP.3.3: the foundation with no capability on it.
    /// </param>
    /// <param name="declaredWithoutHandler">
    /// Declares the catalogue entry without the handler, to prove a deployment assembled that way refuses rather than
    /// reaching a provider.
    /// </param>
    /// <param name="settings">Overrides for the allowance options.</param>
    public static async Task<AiHost> CreateAsync(
        bool withCapability = false,
        bool declaredWithoutHandler = false,
        Action<AiQuotaOptions>? settings = null)
    {
        var caller = new TestCaller();
        caller.AsService(AiService.Name);

        var provider = new FakeChatClient();

        return new AiHost(
            await ServiceTestHost<AiDbContext>.CreateAsync(
                AiDomain.ServiceName,
                services =>
                {
                    AiDomain.AddAi(services, catalog =>
                    {
                        if (withCapability || declaredWithoutHandler)
                        {
                            catalog.Add(TestTaskHandler.Descriptor);
                        }
                    });

                    services.Replace(ServiceDescriptor.Singleton<ICurrentCaller>(caller));
                    services.Replace(ServiceDescriptor.Singleton<IChatClient>(provider));

                    // The test assembly's templates stand in for a capability's, which the service itself ships none of.
                    services.Replace(ServiceDescriptor.Singleton<IPromptTemplateStore>(TestTemplates.Sound));

                    services.Configure<AiQuotaOptions>(options => settings?.Invoke(options));

                    if (withCapability)
                    {
                        services.AddSingleton<IAiTaskHandler, TestTaskHandler>();
                    }

                    services.AddScoped<AiWorker::PantryCooks.Ai.Worker.Consumers.RunAiTaskConsumer>();
                    services.AddScoped<AccountDeletionRequestedConsumer>();
                },
                messaging => messaging
                    .Receive<RunAiTaskV1, AiWorker::PantryCooks.Ai.Worker.Consumers.RunAiTaskConsumer>()
                    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>()),
            caller,
            provider,
            withCapability);
    }

    /// <summary>
    /// A host running the real moderation-scoring capability (AI-07, RP.3.4): its descriptor, its handler, the
    /// service's own prompt templates, and a queue a test fills.
    /// </summary>
    /// <remarks>
    /// The templates are the <b>Domain's</b>, not the test assembly's: a capability whose prompt is only loaded in a
    /// test would pass every test here and fail at startup in a deployment, which is what <c>AiCapabilityCheck</c>
    /// exists to catch and what this host must therefore not paper over.
    /// </remarks>
    public static async Task<AiHost> WithModerationScoringAsync(Action<AiQuotaOptions>? settings = null)
    {
        var caller = new TestCaller();
        caller.AsService(AiService.Name);

        var provider = new FakeChatClient();
        var queue = new FakeModerationQueue();

        var host = new AiHost(
            await ServiceTestHost<AiDbContext>.CreateAsync(
                AiDomain.ServiceName,
                services =>
                {
                    AiDomain.AddAi(services, AiDomain.Capabilities);

                    services.Replace(ServiceDescriptor.Singleton<ICurrentCaller>(caller));
                    services.Replace(ServiceDescriptor.Singleton<IChatClient>(provider));

                    // The figures the Worker actually ships, not figures a test chose: a per-call estimate and an
                    // output ceiling are configuration (.claude/rules/ai.md), so a test with its own would say
                    // nothing about what a deployment meters and bounds.
                    services.Configure<AiQuotaOptions>(options =>
                    {
                        options.TaskEstimates[AiTaskKinds.ModerationScore] =
                            ShippedAiSettings.EstimateFor(AiTaskKinds.ModerationScore);

                        settings?.Invoke(options);
                    });

                    services.Configure<AiGatewayOptions>(options =>
                        options.MaxOutputTokensByKind[AiTaskKinds.ModerationScore] =
                            ShippedAiSettings.CeilingFor(AiTaskKinds.ModerationScore));

                    services.AddScoped<IAiTaskHandler, ModerationScoreHandler>();
                    services.AddSingleton<IModerationQueueGateway>(queue);

                    services.AddScoped<AiWorker::PantryCooks.Ai.Worker.Consumers.RunAiTaskConsumer>();
                    services.AddScoped<AccountDeletionRequestedConsumer>();
                },
                messaging => messaging
                    .Receive<RunAiTaskV1, AiWorker::PantryCooks.Ai.Worker.Consumers.RunAiTaskConsumer>()
                    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>()),
            caller,
            provider,
            withCapability: false);

        host.Queue = queue;
        return host;
    }

    /// <summary>
    /// A host running the three real submission-assist capabilities (AI-04, RP.3.6): their descriptors, their
    /// handlers, the service's own prompt templates, and a draft read a test fills.
    /// </summary>
    /// <remarks>
    /// The templates are the <b>Domain's</b> and the figures are the <b>Worker's</b>, for the same reasons
    /// <see cref="WithModerationScoringAsync"/> uses them: a prompt loaded only in a test would fail
    /// <c>AiCapabilityCheck</c> in a deployment, and an estimate a test invented would say nothing about what a
    /// deployment meters.
    /// </remarks>
    public static async Task<AiHost> WithRecipeAssistAsync(Action<AiQuotaOptions>? settings = null)
    {
        var caller = new TestCaller();
        caller.AsService(AiService.Name);

        var provider = new FakeChatClient();
        var drafts = new FakeRecipeDrafts();

        var host = new AiHost(
            await ServiceTestHost<AiDbContext>.CreateAsync(
                AiDomain.ServiceName,
                services =>
                {
                    AiDomain.AddAi(services, AiDomain.Capabilities);

                    services.Replace(ServiceDescriptor.Singleton<ICurrentCaller>(caller));
                    services.Replace(ServiceDescriptor.Singleton<IChatClient>(provider));

                    services.Configure<AiQuotaOptions>(options =>
                    {
                        foreach (var kind in AssistKinds)
                        {
                            options.TaskEstimates[kind] = ShippedAiSettings.EstimateFor(kind);
                        }

                        settings?.Invoke(options);
                    });

                    services.Configure<AiGatewayOptions>(options =>
                    {
                        foreach (var kind in AssistKinds)
                        {
                            options.MaxOutputTokensByKind[kind] = ShippedAiSettings.CeilingFor(kind);
                        }
                    });

                    services.AddScoped<IAiTaskHandler, RecipeTagsHandler>();
                    services.AddScoped<IAiTaskHandler, RecipeLineParseHandler>();
                    services.AddScoped<IAiTaskHandler, RecipeNutritionHandler>();
                    services.AddSingleton<IRecipeDraftGateway>(drafts);

                    // Moderation pre-scoring is declared by AiDomain.Capabilities, so its handler is registered too:
                    // a host whose catalogue names a kind nothing can do is refused before it serves anything
                    // (PC-289), and this host declares all four.
                    services.AddScoped<IAiTaskHandler, ModerationScoreHandler>();
                    services.AddSingleton<IModerationQueueGateway>(new FakeModerationQueue());

                    services.AddScoped<AiWorker::PantryCooks.Ai.Worker.Consumers.RunAiTaskConsumer>();
                    services.AddScoped<AccountDeletionRequestedConsumer>();
                },
                messaging => messaging
                    .Receive<RunAiTaskV1, AiWorker::PantryCooks.Ai.Worker.Consumers.RunAiTaskConsumer>()
                    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>()),
            caller,
            provider,
            withCapability: false);

        host.Drafts = drafts;
        return host;
    }

    /// <summary>An account's own allowance, read as the <c>/api/v1/me/ai/allowance</c> route reads it.</summary>
    public Task<OperationResult<AiAllowanceServiceModel>> AllowanceAsync(Guid accountId)
    {
        Caller.SignedIn(accountId);

        return Host.InScopeAsync(provider =>
            provider.GetRequiredService<IAiAllowanceFacade>().GetAsync(CancellationToken.None));
    }

    /// <summary>Delivers one <c>Ai.RunAiTask.v1</c> through the consumer host, as the broker would.</summary>
    public Task<DeliveryResult> RunAsync(
        Guid taskId, string kind, Guid accountId, Guid? subjectId = null, string producer = "community") =>
        Host.DeliverAsync(
            new RunAiTaskV1(taskId, kind, accountId.ToString(), subjectId, Host.Clock.UtcNow),
            envelope =>
            {
                envelope.Producer = producer;
                envelope.AccountId = accountId.ToString();
            });

    /// <summary>Delivers one <c>Identity.AccountDeletionRequested.v1</c> through the consumer host.</summary>
    public Task<DeliveryResult> DeliverDeletionAsync(string accountId) =>
        Host.DeliverAsync(new AccountDeletionRequestedV1(accountId, Host.Clock.UtcNow));

    /// <summary>Releases lapsed holds, as the Worker's sweep does.</summary>
    public Task<int> SweepAsync()
    {
        Caller.AsService(AiService.Name);

        return Host.InScopeAsync(provider =>
            provider.GetRequiredService<IAiMaintenanceFacade>().ReleaseExpiredHoldsAsync(CancellationToken.None));
    }

    /// <summary>Reads one account's rows, acting for that account as a handler would.</summary>
    public Task<T> ForAccountAsync<T>(Guid accountId, Func<AiDbContext, Task<T>> read) =>
        Host.InScopeAsync(provider =>
        {
            using var acting = provider.GetRequiredService<IAiAccountContext>().ActFor(accountId);
            return read(provider.GetRequiredService<AiDbContext>());
        });

    public ValueTask DisposeAsync() => Host.DisposeAsync();
}
