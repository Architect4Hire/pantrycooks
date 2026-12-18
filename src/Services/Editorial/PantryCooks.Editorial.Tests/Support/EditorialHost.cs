using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Editorial.Api.Consumers;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain;
using PantryCooks.Editorial.Domain.Facade;
using PantryCooks.Editorial.Domain.Gateways.Recipes;
using PantryCooks.Editorial.Domain.Managers.Articles;
using PantryCooks.Editorial.Domain.Managers.Contributors;
using PantryCooks.Editorial.Domain.Managers.TestKitchen;
using PantryCooks.Editorial.Domain.Managers.Workflow;
using PantryCooks.Identity.Contracts;

namespace PantryCooks.Editorial.Tests.Support;

/// <summary>
/// The Editorial domain on in-memory SQLite (<see cref="ServiceTestHost{TContext}"/>). Each call runs in a fresh
/// scope, as one request or one handler would. The desk starts empty; a test that wants a piece writes one the way a
/// writer does.
/// </summary>
public sealed class EditorialHost : IAsyncDisposable
{
    private EditorialHost(ServiceTestHost<EditorialDbContext> host, TestCaller caller, TestRecipes recipes)
    {
        Host = host;
        Caller = caller;
        Recipes = recipes;

        // The desk's default voice: somebody who writes and edits, which is most of what a test does before it gets
        // to the part it is about. A test that cares which role acted says so with AsWriter/AsEditor/AsPublisher.
        caller.SignedIn(EditorAccountId, EditorialRoles.Editor);
    }

    public ServiceTestHost<EditorialDbContext> Host { get; }

    /// <summary>Who is asking, as the gateway's token would say it.</summary>
    public TestCaller Caller { get; }

    /// <summary>The recipe library, as the test kitchen's desk reads it (ED-01, RP.4.2).</summary>
    internal TestRecipes Recipes { get; }

    /// <summary>The editor the host's requests come from unless a test says otherwise.</summary>
    public Guid EditorAccountId { get; } = Guid.CreateVersion7();

    /// <summary>A writer.</summary>
    public Guid WriterAccountId { get; } = Guid.CreateVersion7();

    /// <summary>A second writer, for the test that one writer cannot touch another's piece.</summary>
    public Guid OtherWriterAccountId { get; } = Guid.CreateVersion7();

    /// <summary>A publisher.</summary>
    public Guid PublisherAccountId { get; } = Guid.CreateVersion7();

    /// <summary>A test-kitchen cook.</summary>
    public Guid TesterAccountId { get; } = Guid.CreateVersion7();

    /// <summary>A second test-kitchen cook, for the test that two cannot both write one reading.</summary>
    public Guid OtherTesterAccountId { get; } = Guid.CreateVersion7();

    /// <param name="schedule">
    /// What this deployment decides about scheduled publishing. Left alone it is what the service ships.
    /// </param>
    public static async Task<EditorialHost> CreateAsync(Action<EditorialScheduleOptions>? schedule = null)
    {
        var caller = new TestCaller();
        var recipes = new TestRecipes();

        return new(
            await ServiceTestHost<EditorialDbContext>.CreateAsync(
                EditorialDomain.ServiceName,
                services =>
                {
                    EditorialDomain.AddEditorial(services);
                    services.Replace(ServiceDescriptor.Singleton<ICurrentCaller>(caller));
                    services.Replace(ServiceDescriptor.Singleton<IRecipeSubjectGateway>(recipes));
                    services.Configure<EditorialScheduleOptions>(options => schedule?.Invoke(options));
                    services.AddScoped<AccountDeletionRequestedConsumer>();
                },
                messaging => messaging
                    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>()),
            caller,
            recipes);
    }

    /// <summary>Signs in as the writer, with the writer role and nothing else.</summary>
    public EditorialHost AsWriter(Guid? accountId = null)
    {
        Caller.SignedIn(accountId ?? WriterAccountId, EditorialRoles.Writer);
        return this;
    }

    /// <summary>Signs in as the editor.</summary>
    public EditorialHost AsEditor()
    {
        Caller.SignedIn(EditorAccountId, EditorialRoles.Editor);
        return this;
    }

    /// <summary>Signs in as the publisher.</summary>
    public EditorialHost AsPublisher()
    {
        Caller.SignedIn(PublisherAccountId, EditorialRoles.Publisher);
        return this;
    }

    /// <summary>Signs in as a test-kitchen cook.</summary>
    public EditorialHost AsTester(Guid? accountId = null)
    {
        Caller.SignedIn(accountId ?? TesterAccountId, EditorialRoles.TestKitchen);
        return this;
    }

    /// <summary>Signs in as somebody holding <paramref name="roles"/>.</summary>
    public EditorialHost As(Guid accountId, params string[] roles)
    {
        Caller.SignedIn(accountId, roles);
        return this;
    }

    /// <summary>One call to the test kitchen's verdicts (ED-01, RP.4.2).</summary>
    public Task<T> Kitchen<T>(Func<IRecipeTestFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IRecipeTestFacade>()));

    /// <summary>Records a verdict, which must succeed, and answers it as it stands afterwards.</summary>
    public async Task<RecipeTestServiceModel> RecordedAsync(
        Guid recipeId, int version = 0, string? notes = null)
    {
        var recorded = await Kitchen(kitchen => kitchen.RecordAsync(
            recipeId, new RecordRecipeTestViewModel(version, notes), CancellationToken.None));

        Assert.True(recorded.Succeeded, recorded.Error?.Code);
        return recorded.Value!;
    }

    /// <summary>One verdict straight from the database, for a test about what was written.</summary>
    public Task<(DateTimeOffset? TestedAt, string? Notes, Guid? Tester, string Title, string Slug, int Version)>
        TestRowAsync(Guid recipeId) =>
        Host.QueryAsync(async context =>
        {
            var test = await context.Set<RecipeTest>().AsNoTracking().SingleAsync(row => row.RecipeId == recipeId);
            return (test.TestedAt, test.Notes, test.TesterAccountId, test.RecipeTitle, test.RecipeSlug, test.Version);
        });

    /// <summary>One call to the desk's articles (ED-02, RP.4.4).</summary>
    public Task<T> Articles<T>(Func<IArticleDeskFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IArticleDeskFacade>()));

    /// <summary>One call to an article's public page, as a visitor makes it.</summary>
    public Task<OperationResult<ArticlePageServiceModel>> PublicArticleAsync(string? slug) =>
        Host.InScopeAsync(provider =>
            provider.GetRequiredService<IArticlePageFacade>().ReadAsync(slug, CancellationToken.None));

    /// <summary>Every published article, as the sitemap reads them.</summary>
    public Task<ArticleSitemapServiceModel> ArticleSitemapAsync() =>
        Host.InScopeAsync(provider =>
            provider.GetRequiredService<IArticlePageFacade>().SitemapAsync(CancellationToken.None));

    /// <summary>One article as the desk reads it, which must be there.</summary>
    public async Task<ArticleDeskServiceModel> ReadArticleAsync(Guid itemId)
    {
        var read = await Articles(desk => desk.GetAsync(itemId, CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);
        return read.Value!;
    }

    /// <summary>Saves an article's head and body, which must succeed.</summary>
    public async Task<ArticleDeskServiceModel> SavedArticleAsync(
        Guid itemId,
        int version,
        string title,
        string? slug = null,
        string? summary = null,
        IReadOnlyList<ArticleBlockViewModel>? blocks = null)
    {
        var saved = await Articles(desk => desk.SaveAsync(
            itemId, new SaveArticleViewModel(version, title, slug, summary, blocks), CancellationToken.None));

        Assert.True(saved.Succeeded, saved.Error?.Code);
        return saved.Value!;
    }

    /// <summary>
    /// An article the desk has published, with the body given: drafted by a writer, passed by an editor and
    /// published by a publisher, which is the only way a page becomes public.
    /// </summary>
    public async Task<ArticleDeskServiceModel> ArticlePublishedAsync(
        string slug = "braising-explained",
        string title = "Braising, explained",
        string? summary = "Low, slow and covered.",
        IReadOnlyList<ArticleBlockViewModel>? blocks = null)
    {
        var draft = await AsWriter().DraftedAsync(title: title, slug: slug, summary: summary);
        var written = await SavedArticleAsync(draft.Id, draft.Version, title, slug, summary, blocks);
        var submitted = await MovedAsync(written.Item.Id, written.Item.Version, EditorialTransitions.Submit);
        var approved = await AsEditor().MovedAsync(submitted.Id, submitted.Version, EditorialTransitions.Approve);
        await AsPublisher().MovedAsync(approved.Id, approved.Version, EditorialTransitions.Publish);

        return await ReadArticleAsync(draft.Id);
    }

    /// <summary>One article's block rows straight from the database, in reading order.</summary>
    public Task<List<(string Kind, int Position, string? Text, bool? Ordered, Guid? RecipeId)>> BlockRowsAsync(
        Guid itemId) =>
        Host.QueryAsync(async context => await context.Set<ArticleBlock>()
            .AsNoTracking()
            .Where(row => row.ItemId == itemId)
            .OrderBy(row => row.Position)
            .Select(row => new ValueTuple<string, int, string?, bool?, Guid?>(
                row.Kind, row.Position, row.Text, row.Ordered, row.RecipeId))
            .ToListAsync());

    /// <summary>One call to the desk's contributors (ED-09, RP.4.3).</summary>
    public Task<T> Contributors<T>(Func<IContributorDeskFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IContributorDeskFacade>()));

    /// <summary>One call to a contributor's public page, as a visitor makes it.</summary>
    public Task<OperationResult<ContributorPageServiceModel>> PublicContributorAsync(string? slug) =>
        Host.InScopeAsync(provider =>
            provider.GetRequiredService<IContributorPageFacade>().ReadAsync(slug, CancellationToken.None));

    /// <summary>Creates a contributor's page as a draft, which must succeed.</summary>
    public async Task<ContributorServiceModel> ContributorDraftedAsync(
        string name = "Ana Reyes",
        string slug = "ana-reyes",
        string? bio = "Ana writes about bread.",
        string origin = ContributorOrigins.Staff,
        string? externalUrl = null,
        bool? mine = null)
    {
        var created = await Contributors(desk => desk.CreateAsync(
            new CreateContributorViewModel(name, slug, bio, origin, externalUrl, mine), CancellationToken.None));

        Assert.True(created.Succeeded, created.Error?.Code);
        return created.Value!;
    }

    /// <summary>
    /// A contributor's page the desk has published: drafted by a writer, passed by an editor and published by a
    /// publisher, which is the only way a name becomes public (the prompt's restriction).
    /// </summary>
    public async Task<ContributorServiceModel> ContributorPublishedAsync(
        string name = "Ana Reyes", string slug = "ana-reyes", string origin = ContributorOrigins.Staff)
    {
        var draft = await AsWriter().ContributorDraftedAsync(name, slug, origin: origin);
        var submitted = await MovedAsync(draft.Item.Id, draft.Item.Version, EditorialTransitions.Submit);
        var approved = await AsEditor().MovedAsync(submitted.Id, submitted.Version, EditorialTransitions.Approve);
        var published = await AsPublisher().MovedAsync(approved.Id, approved.Version, EditorialTransitions.Publish);

        return await ReadContributorAsync(published.Id);
    }

    /// <summary>One contributor as the desk reads them, which must be there.</summary>
    public async Task<ContributorServiceModel> ReadContributorAsync(Guid itemId)
    {
        var read = await Contributors(desk => desk.GetAsync(itemId, CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);
        return read.Value!;
    }

    /// <summary>One contributor's body straight from the database, for a test about what was written.</summary>
    public Task<(Guid? Account, string Origin, string? ExternalUrl)> ContributorRowAsync(Guid itemId) =>
        Host.QueryAsync(async context =>
        {
            var body = await context.Set<EditorialContributor>()
                .AsNoTracking()
                .SingleAsync(row => row.ItemId == itemId);

            return (body.AccountId, body.Origin, body.ExternalUrl);
        });

    /// <summary>One piece's byline rows straight from the database, in reading order.</summary>
    public Task<List<(Guid ContributorItemId, int Position)>> BylineRowsAsync(Guid itemId) =>
        Host.QueryAsync(async context => await context.Set<EditorialByline>()
            .AsNoTracking()
            .Where(row => row.ItemId == itemId)
            .OrderBy(row => row.Position)
            .Select(row => new ValueTuple<Guid, int>(row.ContributorItemId, row.Position))
            .ToListAsync());

    /// <summary>One call to the desk.</summary>
    public Task<T> Desk<T>(Func<IEditorialDeskFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IEditorialDeskFacade>()));

    /// <summary>Creates a draft, which must succeed.</summary>
    public async Task<EditorialItemServiceModel> DraftedAsync(
        string kind = EditorialKinds.Article,
        string title = "How to roast a chicken",
        string? slug = null,
        string? summary = null)
    {
        var created = await Desk(desk => desk.CreateAsync(
            new CreateEditorialItemViewModel(kind, title, slug ?? "how-to-roast-a-chicken", summary),
            CancellationToken.None));

        Assert.True(created.Succeeded, created.Error?.Code);
        return created.Value!.Item;
    }

    /// <summary>
    /// Takes one move, whatever the answer. The clock moves a second first, so the audit log's rows and the desk's
    /// page are in the order the moves were made rather than tied on one instant.
    /// </summary>
    public Task<OperationResult<EditorialItemDetailServiceModel>> MoveAsync(
        Guid id, int version, string verb, string? note = null, DateTimeOffset? publishAt = null)
    {
        Host.Clock.Advance(TimeSpan.FromSeconds(1));

        return Desk(desk => desk.TransitionAsync(
            id, new TakeEditorialTransitionViewModel(version, verb, note, publishAt), CancellationToken.None));
    }

    /// <summary>Takes one move that must succeed, and answers the piece as it stands afterwards.</summary>
    public async Task<EditorialItemServiceModel> MovedAsync(
        Guid id, int version, string verb, string? note = null, DateTimeOffset? publishAt = null)
    {
        var moved = await MoveAsync(id, version, verb, note, publishAt);
        Assert.True(moved.Succeeded, moved.Error?.Code);
        return moved.Value!.Item;
    }

    /// <summary>
    /// Drafts a piece, sends it for review and has an editor approve it: the state every test about scheduling and
    /// publishing starts from.
    /// </summary>
    public async Task<EditorialItemServiceModel> ApprovedAsync(string slug = "how-to-roast-a-chicken")
    {
        var draft = await AsWriter().DraftedAsync(slug: slug);
        var submitted = await MovedAsync(draft.Id, draft.Version, EditorialTransitions.Submit);
        return await AsEditor().MovedAsync(submitted.Id, submitted.Version, EditorialTransitions.Approve);
    }

    /// <summary>One piece as the desk reads it, which must be there.</summary>
    public async Task<EditorialItemDetailServiceModel> ReadAsync(Guid id)
    {
        var read = await Desk(desk => desk.GetAsync(id, CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);
        return read.Value!;
    }

    /// <summary>One pass of the scheduled-publishing sweep, as the Worker runs it.</summary>
    public Task<ScheduledPublishPass> SweepAsync(int batch = 50) =>
        Host.InScopeAsync(provider =>
            provider.GetRequiredService<IEditorialScheduleFacade>().PublishDueAsync(batch, CancellationToken.None));

    /// <summary>Everything Editorial has published to its own topic, oldest first.</summary>
    public async Task<List<OutboxRow>> EventsAsync() =>
        [.. (await Host.OutboxAsync()).Where(row => row.Destination == "editorial-events")];

    /// <summary>Delivers one <c>Identity.AccountDeletionRequested.v1</c> through the consumer host.</summary>
    public Task<DeliveryResult> DeliverDeletionAsync(Guid accountId, Action<Envelope>? envelope = null) =>
        Host.DeliverAsync(new AccountDeletionRequestedV1(accountId.ToString(), Host.Clock.UtcNow), envelope);

    /// <summary>One piece straight from the database, for a test about what was written rather than what was said.</summary>
    public Task<(string State, DateTimeOffset? ScheduledFor, DateTimeOffset? PublishedAt, Guid? Writer, string? Note)> RowAsync(Guid id) =>
        Host.QueryAsync(async context =>
        {
            var item = await context.Set<EditorialItem>().AsNoTracking().SingleAsync(row => row.Id == id);
            return (item.State, item.ScheduledFor, item.PublishedAt, item.WriterAccountId, item.ReviewNote);
        });

    public ValueTask DisposeAsync() => Host.DisposeAsync();
}
