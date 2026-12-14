using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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

    public static async Task<CommunityHost> CreateAsync()
    {
        var caller = new TestCaller();

        return new(
            await ServiceTestHost<CommunityDbContext>.CreateAsync(
                CommunityDomain.ServiceName,
                services =>
                {
                    CommunityDomain.AddCommunity(services);
                    services.Replace(ServiceDescriptor.Singleton<ICurrentCaller>(caller));
                    services.AddScoped<RecipeSubmittedConsumer>();
                    services.AddScoped<AccountDeletionRequestedConsumer>();
                },
                messaging => messaging
                    .Subscribe<RecipeSubmittedV1, RecipeSubmittedConsumer>()
                    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>()),
            caller);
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

        var queue = await Moderation(moderation => moderation.ListAsync(null, null, null, null, CancellationToken.None));
        Assert.True(queue.Succeeded, queue.Error?.Code);

        return Assert.Single(queue.Value!.Items, item => item.SubjectId == id && item.SubjectVersion == version);
    }

    /// <summary>Decides one item, as the moderators' route does.</summary>
    public Task<OperationResult<ModerationItemDetailServiceModel>> DecideAsync(
        Guid itemId, int version, string decision, string? reason = null) =>
        Moderation(moderation => moderation.DecideAsync(
            itemId, new DecideModerationItemViewModel(version, decision, reason), CancellationToken.None));

    /// <summary>Delivers one <c>Identity.AccountDeletionRequested.v1</c> through the consumer host.</summary>
    public Task<DeliveryResult> DeliverDeletionAsync(string accountId, Action<Envelope>? envelope = null) =>
        Host.DeliverAsync(new AccountDeletionRequestedV1(accountId, Host.Clock.UtcNow), envelope);

    public ValueTask DisposeAsync() => Host.DisposeAsync();
}
