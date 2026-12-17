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
using Microsoft.EntityFrameworkCore;
using PantryCooks.Community.Domain.Business;
using PantryCooks.Community.Domain.Gateways;
using PantryCooks.Community.Domain.Managers.MadeIts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Profiles;
using PantryCooks.Community.Domain.Managers.Reports;
using PantryCooks.Community.Domain.Managers.Reviews;
using PantryCooks.Identity.Contracts;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Contracts;

namespace PantryCooks.Community.Tests.Support;

/// <summary>
/// The Community domain on in-memory SQLite (<see cref="ServiceTestHost{TContext}"/>). Each call runs in a fresh
/// scope, as one request or one handler would. The queue starts empty; a test that wants an item submits one the way
/// Recipes does, by delivering its event.
/// </summary>
public sealed class CommunityHost : IAsyncDisposable
{
    private CommunityHost(
        ServiceTestHost<CommunityDbContext> host, TestCaller caller, FakeRecipesPublication recipes)
    {
        Host = host;
        Caller = caller;
        Recipes = recipes;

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
    /// <param name="reviews">
    /// What this deployment decides about ratings and reviews (RP.3.7). Left alone it is what the service ships.
    /// </param>
    /// <param name="madeIts">
    /// What this deployment decides about check-ins (RP.3.8). Left alone it is what the service ships.
    /// </param>
    /// <param name="profiles">
    /// What this deployment decides about profiles (RP.3.9). Left alone it is what the service ships.
    /// </param>
    /// <param name="reports">
    /// What this deployment decides about reports (CM-13, RP.3.10): how many things one account may report in a day.
    /// </param>
    /// <param name="blocks">
    /// What this deployment decides about blocks (CM-13, RP.3.10): how many cooks one account may block.
    /// </param>
    public static async Task<CommunityHost> CreateAsync(
        Action<CommunityModerationOptions>? moderation = null,
        Action<CommunityReviewOptions>? reviews = null,
        Action<CommunityMadeItOptions>? madeIts = null,
        Action<CommunityProfileOptions>? profiles = null,
        Action<CommunityReportOptions>? reports = null,
        Action<CommunityBlockOptions>? blocks = null)
    {
        var caller = new TestCaller();
        var recipes = new FakeRecipesPublication();

        return new(
            await ServiceTestHost<CommunityDbContext>.CreateAsync(
                CommunityDomain.ServiceName,
                services =>
                {
                    CommunityDomain.AddCommunity(services);
                    services.Replace(ServiceDescriptor.Singleton<ICurrentCaller>(caller));
                    services.Configure<CommunityModerationOptions>(options => moderation?.Invoke(options));
                    services.Configure<CommunityReviewOptions>(options => reviews?.Invoke(options));
                    services.Configure<CommunityMadeItOptions>(options => madeIts?.Invoke(options));
                    services.Configure<CommunityProfileOptions>(options => profiles?.Invoke(options));
                    services.Configure<CommunityReportOptions>(options => reports?.Invoke(options));
                    services.Configure<CommunityBlockOptions>(options => blocks?.Invoke(options));
                    services.Replace(ServiceDescriptor.Scoped<IRecipesPublicationGateway>(_ => recipes));
                    services.AddScoped<RecipeSubmittedConsumer>();
                    services.AddScoped<RecipePublishedConsumer>();
                    services.AddScoped<RecipeHiddenFromReviewsConsumer>();
                    services.AddScoped<ModerationScoredConsumer>();
                    services.AddScoped<AiTaskFailedConsumer>();
                    services.AddScoped<MediaReadyConsumer>();
                    services.AddScoped<AccountDeletionRequestedConsumer>();
                },
                messaging => messaging
                    .Subscribe<RecipeSubmittedV1, RecipeSubmittedConsumer>()
                    .Subscribe<RecipeVersionPublishedV1, RecipePublishedConsumer>()
                    .Subscribe<RecipeHiddenV1, RecipeHiddenFromReviewsConsumer>()
                    .Subscribe<ModerationScoredV1, ModerationScoredConsumer>()
                    .Subscribe<AiTaskFailedV1, AiTaskFailedConsumer>()
                    .Subscribe<MediaReadyV1, MediaReadyConsumer>()
                    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>()),
            caller,
            recipes);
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

    /// <summary>
    /// Recipes' internal read of the published recipes, as the fill of Community's copy sees it (RP.3.7). Empty
    /// unless a test fills it: the copy is kept by the events, and the fill is the other way in.
    /// </summary>
    public FakeRecipesPublication Recipes { get; }

    /// <summary>One call to the public read of a recipe's ratings and reviews.</summary>
    public Task<T> Reviews<T>(Func<IRecipeReviewFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IRecipeReviewFacade>()));

    /// <summary>
    /// Signs in as <paramref name="accountId"/>, runs one call to that account's own rating, and signs back in as the
    /// moderator — so a test can rate as a cook and then decide as a moderator without saying so each time.
    /// </summary>
    public async Task<T> MyReviewAs<T>(Guid accountId, Func<IMyReviewFacade, Task<T>> call)
    {
        Caller.SignedIn(accountId);

        try
        {
            return await Host.InScopeAsync(provider => call(provider.GetRequiredService<IMyReviewFacade>()));
        }
        finally
        {
            Caller.SignedIn(ModeratorAccountId, PlatformRoleNames.Moderator);
        }
    }

    /// <summary>One call to the copy of the published recipes, as a consumer or the fill makes it.</summary>
    public Task<T> Projection<T>(Func<IReviewProjectionFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IReviewProjectionFacade>()));

    /// <summary>One pass of the nightly reconciliation.</summary>
    public Task<ReconcilePass> ReconcileAsync() =>
        Host.InScopeAsync(provider =>
            provider.GetRequiredService<IReviewReconcileFacade>().ReconcileAsync(CancellationToken.None));

    /// <summary>
    /// Delivers one <c>Recipes.RecipeVersionPublished.v1</c> through the consumer host, so Community's copy holds the
    /// recipe as public — which is what a rating is allowed against.
    /// </summary>
    public Task<DeliveryResult> PublishRecipeAsync(
        Guid recipeId,
        long revision = 1,
        string title = "A cook's soup",
        string? slug = null,
        Action<Envelope>? envelope = null,
        Guid? authorAccountId = null) =>
        Host.DeliverAsync(
            new RecipeVersionPublishedV1(
                recipeId, revision, slug ?? "a-cooks-soup", title, null, "community", [], [], null, null, false, null,
                Host.Clock.UtcNow, Host.Clock.UtcNow, null, null, authorAccountId),
            envelope);

    /// <summary>Delivers one <c>Recipes.RecipeHidden.v1</c>, so the copy knows the recipe has left the public.</summary>
    public Task<DeliveryResult> HideRecipeAsync(Guid recipeId, long revision = 2) =>
        Host.DeliverAsync(new RecipeHiddenV1(recipeId, revision, "a-cooks-soup", "hidden", Host.Clock.UtcNow));

    /// <summary>Publishes a recipe and rates it as <paramref name="accountId"/>, which must succeed.</summary>
    public async Task<MyReviewServiceModel> RatedAsync(
        Guid recipeId, Guid accountId, int stars, string? body = null, bool publishRecipe = true)
    {
        if (publishRecipe)
        {
            var published = await PublishRecipeAsync(recipeId);
            Assert.Equal(DeliveryKind.Completed, published.Kind);
        }

        var written = await MyReviewAs(accountId, reviews => reviews.WriteAsync(
            recipeId, new WriteReviewViewModel(stars, body), CancellationToken.None));

        Assert.True(written.Succeeded, written.Error?.Code);
        return written.Value!;
    }

    /// <summary>The item in the queue for one review's words, or null when there is none.</summary>
    public async Task<ModerationItemServiceModel?> QueuedReviewAsync(Guid recipeId, Guid accountId)
    {
        var mine = await MyReviewAs(accountId, reviews => reviews.ReadAsync(recipeId, CancellationToken.None));
        Assert.True(mine.Succeeded, mine.Error?.Code);

        var queue = await Moderation(moderation =>
            moderation.ListAsync(ModerationBusiness.AnyState, null, null, null, null, CancellationToken.None));

        Assert.True(queue.Succeeded, queue.Error?.Code);

        // The newest reading of this account's words: the queue orders by when an item was queued, and two readings
        // written at the same instant of a test's clock tie there, so the version is what says which is newer.
        return queue.Value!.Items
            .Where(item => item.Kind == Contracts.ModerationKinds.Review && item.AuthorAccountId == accountId)
            .OrderByDescending(item => item.SubjectVersion)
            .FirstOrDefault();
    }

    /// <summary>Community's own id for one account's review of one recipe.</summary>
    public Task<Guid> ReviewIdAsync(Guid recipeId, Guid accountId) =>
        Host.QueryAsync(async context => (await context.Set<RecipeReview>().AsNoTracking()
            .SingleAsync(review => review.RecipeId == recipeId && review.AuthorAccountId == accountId)).Id);

    /// <summary>One call to the public read of a recipe's made-it figures and its gallery (CM-04, RP.3.8).</summary>
    public Task<T> MadeIts<T>(Func<IRecipeMadeItFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IRecipeMadeItFacade>()));

    /// <summary>
    /// Signs in as <paramref name="accountId"/>, runs one call to that account's own check-in, and signs back in as
    /// the moderator — so a test can check in as a cook and then decide as a moderator without saying so each time.
    /// </summary>
    public async Task<T> MyMadeItAs<T>(Guid accountId, Func<IMyMadeItFacade, Task<T>> call)
    {
        Caller.SignedIn(accountId);

        try
        {
            return await Host.InScopeAsync(provider => call(provider.GetRequiredService<IMyMadeItFacade>()));
        }
        finally
        {
            Caller.SignedIn(ModeratorAccountId, PlatformRoleNames.Moderator);
        }
    }

    /// <summary>
    /// Delivers one <c>Media.MediaReady.v1</c> through the consumer host, so Community's projection holds the
    /// picture — which is what a check-in's photograph is checked against.
    /// </summary>
    public Task<DeliveryResult> ReadyPictureAsync(
        Guid assetId,
        Guid ownerAccountId,
        string purpose = MediaPurposes.ReviewPhoto,
        string? altText = "A bowl of soup",
        IReadOnlyList<MediaRenditionV1>? renditions = null,
        Action<Envelope>? envelope = null) =>
        Host.DeliverAsync(
            new MediaReadyV1(
                assetId,
                Guid.CreateVersion7(),
                ownerAccountId.ToString(),
                purpose,
                1600,
                1200,
                altText,
                null,
                null,
                Host.Clock.UtcNow,
                renditions ??
                [
                    new(Guid.CreateVersion7(), "avif", "image/avif", 640, 480, 40_000),
                    new(Guid.CreateVersion7(), "webp", "image/webp", 640, 480, 60_000),
                    new(Guid.CreateVersion7(), "jpeg", "image/jpeg", 640, 480, 90_000),
                ]),
            envelope);

    /// <summary>A ready review photograph of <paramref name="ownerAccountId"/>'s, and its asset id.</summary>
    public async Task<Guid> PictureAsync(Guid ownerAccountId, string purpose = MediaPurposes.ReviewPhoto)
    {
        var assetId = Guid.CreateVersion7();
        var delivered = await ReadyPictureAsync(assetId, ownerAccountId, purpose);
        Assert.Equal(DeliveryKind.Completed, delivered.Kind);
        return assetId;
    }

    /// <summary>Publishes a recipe and checks in on it as <paramref name="accountId"/>, which must succeed.</summary>
    public async Task<MyMadeItServiceModel> CheckedInAsync(
        Guid recipeId,
        Guid accountId,
        string? note = null,
        IReadOnlyList<Guid>? photoAssetIds = null,
        bool publishRecipe = true)
    {
        if (publishRecipe)
        {
            var published = await PublishRecipeAsync(recipeId);
            Assert.Equal(DeliveryKind.Completed, published.Kind);
        }

        var written = await MyMadeItAs(accountId, madeIts => madeIts.WriteAsync(
            recipeId, new WriteMadeItViewModel(note, photoAssetIds), CancellationToken.None));

        Assert.True(written.Succeeded, written.Error?.Code);
        return written.Value!;
    }

    /// <summary>The item in the queue for one account's check-in content, or null when there is none.</summary>
    public async Task<ModerationItemServiceModel?> QueuedMadeItAsync(Guid accountId)
    {
        var queue = await Moderation(moderation =>
            moderation.ListAsync(ModerationBusiness.AnyState, null, null, null, null, CancellationToken.None));

        Assert.True(queue.Succeeded, queue.Error?.Code);

        // The newest reading of this account's content: the queue orders by when an item was queued, and two
        // readings written at the same instant of a test's clock tie there, so the version says which is newer.
        return queue.Value!.Items
            .Where(item => item.Kind == Contracts.ModerationKinds.MadeIt && item.AuthorAccountId == accountId)
            .OrderByDescending(item => item.SubjectVersion)
            .FirstOrDefault();
    }

    /// <summary>A recipe's made-it figures and the gallery as a visitor reads them.</summary>
    public async Task<RecipeMadeItsServiceModel> GalleryAsync(Guid recipeId, string? cursor = null, int? limit = null)
    {
        var read = await MadeIts(madeIts => madeIts.ReadAsync(recipeId, cursor, limit, CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);
        return read.Value!;
    }

    /// <summary>One call to the public read of a cook's profile (CM-08, RP.3.9).</summary>
    public Task<T> Profiles<T>(Func<IPublicProfileFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IPublicProfileFacade>()));

    /// <summary>
    /// Signs in as <paramref name="accountId"/>, runs one call to that account's own profile, and signs back in as
    /// the moderator.
    /// </summary>
    public async Task<T> MyProfileAs<T>(Guid accountId, Func<IMyProfileFacade, Task<T>> call)
    {
        Caller.SignedIn(accountId);

        try
        {
            return await Host.InScopeAsync(provider => call(provider.GetRequiredService<IMyProfileFacade>()));
        }
        finally
        {
            Caller.SignedIn(ModeratorAccountId, PlatformRoleNames.Moderator);
        }
    }

    /// <summary>Writes <paramref name="accountId"/>'s profile, which must succeed.</summary>
    public async Task<MyProfileServiceModel> WroteProfileAsync(
        Guid accountId,
        string handle = "sam-cooks",
        string displayName = "Sam",
        string? bio = null,
        Guid? pictureAssetId = null,
        string? visibility = null)
    {
        var written = await MyProfileAs(accountId, profiles => profiles.WriteAsync(
            new WriteProfileViewModel(handle, displayName, bio, pictureAssetId, visibility), CancellationToken.None));

        Assert.True(written.Succeeded, written.Error?.Code);
        return written.Value!;
    }

    /// <summary>The item in the queue for one account's profile card, or null when there is none.</summary>
    public async Task<ModerationItemServiceModel?> QueuedProfileAsync(Guid accountId)
    {
        var queue = await Moderation(moderation =>
            moderation.ListAsync(ModerationBusiness.AnyState, null, null, null, null, CancellationToken.None));

        Assert.True(queue.Succeeded, queue.Error?.Code);

        return queue.Value!.Items
            .Where(item => item.Kind == Contracts.ModerationKinds.Profile && item.AuthorAccountId == accountId)
            .OrderByDescending(item => item.SubjectVersion)
            .FirstOrDefault();
    }

    /// <summary>
    /// Writes <paramref name="accountId"/>'s profile and passes it, so it has a public page: the state every test
    /// about a published profile starts from.
    /// </summary>
    public async Task<MyProfileServiceModel> PublishedProfileAsync(
        Guid accountId,
        string handle = "sam-cooks",
        string displayName = "Sam",
        string? bio = null,
        Guid? pictureAssetId = null)
    {
        await WroteProfileAsync(accountId, handle, displayName, bio, pictureAssetId);

        var item = await QueuedProfileAsync(accountId);
        Assert.NotNull(item);
        await DecideAsync(item.Id, item.Version, Contracts.ModerationDecisions.Approved);

        var mine = await MyProfileAs(accountId, profiles => profiles.ReadAsync(CancellationToken.None));
        Assert.True(mine.Succeeded, mine.Error?.Code);
        return mine.Value!;
    }

    /// <summary>A cook's profile as a visitor reads it, which must be there.</summary>
    public async Task<PublicProfileServiceModel> ProfileAsync(string handle)
    {
        var read = await Profiles(profiles => profiles.ReadAsync(handle, CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);
        return read.Value!;
    }

    /// <summary>One call to this account's own reports (CM-13, RP.3.10).</summary>
    public async Task<T> MyReportAs<T>(Guid accountId, Func<IMyReportFacade, Task<T>> call)
    {
        Caller.SignedIn(accountId);

        try
        {
            return await Host.InScopeAsync(provider => call(provider.GetRequiredService<IMyReportFacade>()));
        }
        finally
        {
            Caller.SignedIn(ModeratorAccountId, PlatformRoleNames.Moderator);
        }
    }

    /// <summary>One call to this account's own blocks (CM-13, RP.3.10).</summary>
    public async Task<T> MyBlockAs<T>(Guid accountId, Func<IMyBlockFacade, Task<T>> call)
    {
        Caller.SignedIn(accountId);

        try
        {
            return await Host.InScopeAsync(provider => call(provider.GetRequiredService<IMyBlockFacade>()));
        }
        finally
        {
            Caller.SignedIn(ModeratorAccountId, PlatformRoleNames.Moderator);
        }
    }

    /// <summary>Reports one thing as <paramref name="accountId"/>, which must succeed.</summary>
    public async Task<MyReportServiceModel> ReportedAsync(
        Guid accountId,
        string kind,
        Guid? subjectId = null,
        string? handle = null,
        string category = ReportCategories.Abuse,
        string? note = null)
    {
        var written = await MyReportAs(accountId, reports => reports.WriteAsync(
            new WriteReportViewModel(kind, subjectId, handle, category, note), CancellationToken.None));

        Assert.True(written.Succeeded, written.Error?.Code);
        return written.Value!;
    }

    /// <summary>Blocks one cook as <paramref name="accountId"/>, which must succeed.</summary>
    public async Task BlockedAsync(Guid accountId, string handle)
    {
        var written = await MyBlockAs(accountId, blocks => blocks.BlockAsync(handle, CancellationToken.None));
        Assert.True(written.Succeeded, written.Error?.Code);
    }

    /// <summary>
    /// Runs one public read as <paramref name="accountId"/>, or anonymously when it is null — which is how the SSR
    /// host reads every public page (CM-13, RP.3.10).
    /// </summary>
    public async Task<T> ReadingAs<T>(Guid? accountId, Func<IServiceProvider, Task<T>> call)
    {
        if (accountId is { } reader)
        {
            Caller.SignedIn(reader);
        }
        else
        {
            Caller.Anonymous();
        }

        try
        {
            return await Host.InScopeAsync(call);
        }
        finally
        {
            Caller.SignedIn(ModeratorAccountId, PlatformRoleNames.Moderator);
        }
    }

    /// <summary>A recipe's ratings and published reviews as <paramref name="reader"/> reads them.</summary>
    public async Task<RecipeReviewsServiceModel> ReviewsAs(Guid? reader, Guid recipeId)
    {
        var read = await ReadingAs(reader, provider => provider
            .GetRequiredService<IRecipeReviewFacade>()
            .ReadAsync(recipeId, null, null, CancellationToken.None));

        Assert.True(read.Succeeded, read.Error?.Code);
        return read.Value!;
    }

    /// <summary>A recipe's made-it figures and gallery as <paramref name="reader"/> reads them.</summary>
    public async Task<RecipeMadeItsServiceModel> GalleryAs(Guid? reader, Guid recipeId)
    {
        var read = await ReadingAs(reader, provider => provider
            .GetRequiredService<IRecipeMadeItFacade>()
            .ReadAsync(recipeId, null, null, CancellationToken.None));

        Assert.True(read.Succeeded, read.Error?.Code);
        return read.Value!;
    }

    /// <summary>A cook's profile as <paramref name="reader"/> reads it, answer and all.</summary>
    public Task<OperationResult<PublicProfileServiceModel>> ProfileAs(Guid? reader, string handle) =>
        ReadingAs(reader, provider => provider
            .GetRequiredService<IPublicProfileFacade>()
            .ReadAsync(handle, CancellationToken.None));

    public ValueTask DisposeAsync() => Host.DisposeAsync();
}
