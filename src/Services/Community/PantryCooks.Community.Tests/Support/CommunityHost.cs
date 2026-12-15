using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PantryCooks.Ai.Contracts;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Community.Api.Consumers;
using PantryCooks.Community.Domain;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Identity.Contracts;
using PantryCooks.Recipes.Contracts;

namespace PantryCooks.Community.Tests.Support;

/// <summary>
/// The Community domain on in-memory SQLite (<see cref="ServiceTestHost{TContext}"/>). Each call runs in a fresh
/// scope, as one request or one handler would. The queue starts empty; a test that wants an item submits one the way
/// Recipes does, by delivering its event.
/// </summary>
public sealed class CommunityHost : IAsyncDisposable
{
    private CommunityHost(ServiceTestHost<CommunityDbContext> host, TestCaller caller)
    {
        Host = host;
        Caller = caller;

        // The queue's routes are the Moderator role's, and the audit log records who decided (RP.3.1).
        caller.SignedIn(ModeratorAccountId, PlatformRoleNames.Moderator);
    }

    public ServiceTestHost<CommunityDbContext> Host { get; }

    /// <summary>Who is asking: <see cref="ModeratorAccountId"/>, signed in as a moderator, unless a test says otherwise.</summary>
    public TestCaller Caller { get; }

    /// <summary>The account the host's requests come from by default.</summary>
    public Guid ModeratorAccountId { get; } = Guid.CreateVersion7();

    /// <param name="moderation">
    /// What this deployment decides about the queue, chiefly whether what it queues is sent to be scored. Left alone
    /// it is what the service ships: scoring on, metered against the platform account.
    /// </param>
    public static async Task<CommunityHost> CreateAsync(Action<CommunityModerationOptions>? moderation = null)
    {
        var caller = new TestCaller();

        return new(
            await ServiceTestHost<CommunityDbContext>.CreateAsync(
                CommunityDomain.ServiceName,
                services =>
                {
                    CommunityDomain.AddCommunity(services);
                    services.Replace(ServiceDescriptor.Singleton<ICurrentCaller>(caller));
                    services.Configure<CommunityModerationOptions>(options => moderation?.Invoke(options));
                    services.AddScoped<RecipeSubmittedConsumer>();
                    services.AddScoped<ModerationScoredConsumer>();
                    services.AddScoped<AiTaskFailedConsumer>();
                    services.AddScoped<AccountDeletionRequestedConsumer>();
                },
                messaging => messaging
                    .Subscribe<RecipeSubmittedV1, RecipeSubmittedConsumer>()
                    .Subscribe<ModerationScoredV1, ModerationScoredConsumer>()
                    .Subscribe<AiTaskFailedV1, AiTaskFailedConsumer>()
                    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>()),
            caller);
    }

    /// <summary>The task id Community asked a score under for one item, or null when it asked for none.</summary>
    public async Task<Guid?> ScoringTaskIdAsync(Guid itemId)
    {
        var asked = (await CommandsAsync())
            .Where(row => row.EventType == "Ai.RunAiTask.v1")
            .Select(row => System.Text.Json.JsonSerializer.Deserialize<RunAiTaskV1>(
                row.Body, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!)
            .LastOrDefault(command => command.SubjectId == itemId);

        return asked?.TaskId;
    }

    /// <summary>Delivers one <c>Ai.ModerationScored.v1</c> through the consumer host, as the AI service's answer.</summary>
    public Task<DeliveryResult> ScoreAsync(
        Guid itemId,
        Guid taskId,
        int spam = 0,
        int toxicity = 0,
        string[]? flags = null,
        string? note = null,
        Action<Envelope>? envelope = null) =>
        Host.DeliverAsync(
            new ModerationScoredV1(
                taskId, itemId, spam, toxicity, flags ?? [], note, "fake-model", "moderation.score", "1.0.0",
                Host.Clock.UtcNow),
            envelope);

    /// <summary>Delivers one <c>Ai.AiTaskFailed.v1</c> through the consumer host.</summary>
    public Task<DeliveryResult> ScoringFailedAsync(
        Guid taskId, string reason = "ai.provider.not_configured", string kind = AiTaskKinds.ModerationScore) =>
        Host.DeliverAsync(
            new AiTaskFailedV1(
                taskId, kind, ModerationScoringAccount.Default.ToString(), reason, IsRetryable: false,
                Host.Clock.UtcNow));

    /// <summary>One call to the author's own read of what was decided about their submissions (RP.3.5).</summary>
    public Task<T> Author<T>(Func<IAuthorModerationFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IAuthorModerationFacade>()));

    /// <summary>Signs in as <paramref name="accountId"/> and runs one call to that account's own read.</summary>
    public Task<T> AuthorAs<T>(Guid accountId, Func<IAuthorModerationFacade, Task<T>> call)
    {
        Caller.SignedIn(accountId);
        return Author(call);
    }

    public Task<T> Moderation<T>(Func<IModerationFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IModerationFacade>()));

    /// <summary>Delivers one <c>Recipes.RecipeSubmitted.v1</c> through the consumer host, as the broker would.</summary>
    public Task<DeliveryResult> SubmitAsync(
        Guid recipeId, int version = 1, string title = "A cook's soup", Guid? author = null, Action<Envelope>? envelope = null) =>
        Host.DeliverAsync(
            new RecipeSubmittedV1(recipeId, version, title, (author ?? Guid.CreateVersion7()).ToString(), Host.Clock.UtcNow),
            envelope);

    /// <summary>Submits a recipe that must reach the queue, and answers the item it became.</summary>
    public async Task<ModerationItemServiceModel> QueuedAsync(
        Guid? recipeId = null, int version = 1, string title = "A cook's soup", Guid? author = null)
    {
        var id = recipeId ?? Guid.CreateVersion7();
        var delivered = await SubmitAsync(id, version, title, author);
        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        var queue = await Moderation(moderation => moderation.ListAsync(null, null, null, null, null, CancellationToken.None));
        Assert.True(queue.Succeeded, queue.Error?.Code);

        return Assert.Single(queue.Value!.Items, item => item.SubjectId == id && item.SubjectVersion == version);
    }

    /// <summary>Decides one item, as the moderators' route does.</summary>
    public Task<OperationResult<ModerationItemDetailServiceModel>> DecideAsync(
        Guid itemId, int version, string decision, string? reason = null) =>
        Moderation(moderation => moderation.DecideAsync(
            itemId, new DecideModerationItemViewModel(version, decision, reason), CancellationToken.None));

    /// <summary>
    /// Only what Community publishes to its own topic, oldest first.
    /// </summary>
    /// <remarks>
    /// Separate from <see cref="CommandsAsync"/> because the two answer different questions. A test about what the
    /// rest of the platform is told is about Community's events; the <c>Ai.RunAiTask</c> command intake writes is
    /// Community asking for work, not Community announcing anything (RP.3.4).
    /// </remarks>
    public async Task<List<OutboxRow>> EventsAsync() =>
        [.. (await Host.OutboxAsync()).Where(row => row.Destination == "community-events")];

    /// <summary>Only the commands Community has asked another service for, oldest first.</summary>
    public async Task<List<OutboxRow>> CommandsAsync() =>
        [.. (await Host.OutboxAsync()).Where(row => row.Destination != "community-events")];

    /// <summary>Delivers one <c>Identity.AccountDeletionRequested.v1</c> through the consumer host.</summary>
    public Task<DeliveryResult> DeliverDeletionAsync(string accountId, Action<Envelope>? envelope = null) =>
        Host.DeliverAsync(new AccountDeletionRequestedV1(accountId, Host.Clock.UtcNow), envelope);

    public ValueTask DisposeAsync() => Host.DisposeAsync();
}
