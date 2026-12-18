extern alias SearchWorker;

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Search.Api.Consumers;
using PantryCooks.Search.Contracts;
using PantryCooks.Search.Domain;
using PantryCooks.Search.Domain.Facade;
using PantryCooks.Search.Domain.Gateways;
using PantryCooks.Search.Domain.Managers.Home;
using PantryCooks.Search.Domain.Managers.Hubs;
using PantryCooks.Search.Domain.Managers.Querying;
using IndexRecipesConsumer = SearchWorker::PantryCooks.Search.Worker.Consumers.IndexRecipesConsumer;
using SyncSynonymsConsumer = SearchWorker::PantryCooks.Search.Worker.Consumers.SyncSynonymsConsumer;

namespace PantryCooks.Search.Tests.Support;

/// <summary>
/// Search on in-memory SQLite with the Api's consumers and the Worker's, so a delivery runs the code that runs in
/// production — the inbox, the transaction, the handler, the outbox — and the index is a fake one, or a real engine.
/// </summary>
public sealed class SearchHost : IAsyncDisposable
{
    private SearchHost(
        ServiceTestHost<SearchDbContext> host,
        FakeSearchIndex index,
        FakeRecipesPublication recipes,
        FakeCatalogReference catalog,
        TestCaller caller,
        AnalyticsCapture funnel)
    {
        Host = host;
        Index = index;
        Recipes = recipes;
        Catalog = catalog;
        Caller = caller;
        Funnel = funnel;
    }

    public ServiceTestHost<SearchDbContext> Host { get; }

    public FakeSearchIndex Index { get; }

    public FakeRecipesPublication Recipes { get; }

    public FakeCatalogReference Catalog { get; }

    /// <summary>Who the request is from: anonymous unless a test signs in (RP.1.17, PC-204).</summary>
    public TestCaller Caller { get; }

    /// <summary>What Search recorded in the funnel, checked against the real catalogue (RP.0.11).</summary>
    public AnalyticsCapture Funnel { get; }

    /// <param name="engine">A real engine's gateway to use in place of the fake one (<c>RelevanceTests</c>).</param>
    public static async Task<SearchHost> CreateAsync(Func<IServiceProvider, object>? engine = null)
    {
        var index = new FakeSearchIndex();
        var recipes = new FakeRecipesPublication();
        var catalog = new FakeCatalogReference();
        var caller = new TestCaller();
        var funnel = new AnalyticsCapture();

        return new(
            await ServiceTestHost<SearchDbContext>.CreateAsync(
                SearchDomain.ServiceName,
                services =>
                {
                    SearchDomain.AddSearch(services);
                    services.Replace(engine is null
                        ? ServiceDescriptor.Singleton<ISearchIndexGateway>(index)
                        : ServiceDescriptor.Scoped(typeof(ISearchIndexGateway), engine));
                    services.Replace(ServiceDescriptor.Singleton<IRecipesPublicationGateway>(recipes));
                    services.Replace(ServiceDescriptor.Singleton<ICatalogReferenceGateway>(catalog));
                    services.Replace(ServiceDescriptor.Singleton<BuildingBlocks.Auth.ICurrentCaller>(caller));
                    services.Replace(ServiceDescriptor.Singleton<BuildingBlocks.Analytics.IAnalyticsLog>(funnel));

                    services.AddScoped<RecipeVersionPublishedConsumer>();
                    services.AddScoped<IngredientChangedConsumer>();
                    services.AddScoped<TaxonomyTermChangedConsumer>();
                    services.AddScoped<RecipeHiddenConsumer>();
                    services.AddScoped<RecipeViewsRankedConsumer>();
                    services.AddScoped<RecipeRatingChangedConsumer>();
                    services.AddScoped<IndexRecipesConsumer>();
                    services.AddScoped<SyncSynonymsConsumer>();
                },
                messaging => messaging
                    .Subscribe<RecipeVersionPublishedV1, RecipeVersionPublishedConsumer>()
                    .Subscribe<IngredientChangedV1, IngredientChangedConsumer>()
                    .Subscribe<TaxonomyTermChangedV1, TaxonomyTermChangedConsumer>()
                    .Subscribe<RecipeHiddenV1, RecipeHiddenConsumer>()
                    .Subscribe<RecipeViewsRankedV1, RecipeViewsRankedConsumer>()
                    .Subscribe<PantryCooks.Community.Contracts.RecipeRatingChangedV1, RecipeRatingChangedConsumer>()
                    .Receive<IndexRecipesV1, IndexRecipesConsumer>()
                    .Receive<SyncSynonymsV1, SyncSynonymsConsumer>()),
            index,
            recipes,
            catalog,
            caller,
            funnel);
    }

    public Task<DeliveryResult> DeliverAsync<TMessage>(TMessage message, Action<Envelope>? envelope = null)
        where TMessage : class, IIntegrationMessage => Host.DeliverAsync(message, envelope);

    /// <summary>The commands in Search's outbox not yet run, as the Worker would receive them.</summary>
    public async Task<List<OutboxRow>> CommandsAsync() =>
        [.. (await Host.OutboxAsync()).Where(row => row.Destination == SearchService.IndexingQueue)];

    /// <summary>
    /// Runs every indexing command written so far through the Worker's consumers, once each, in the order written —
    /// what the Worker does after the outbox dispatcher has sent them.
    /// </summary>
    public async Task<int> RunIndexingAsync()
    {
        var ran = 0;
        foreach (var row in await CommandsAsync())
        {
            if (ranCommands.Contains(row.Id))
            {
                continue;
            }

            ranCommands.Add(row.Id);
            var result = row.EventType switch
            {
                "Search.IndexRecipes.v1" => await Host.DeliverAsync(Read<IndexRecipesV1>(row)),
                "Search.SyncSynonyms.v1" => await Host.DeliverAsync(Read<SyncSynonymsV1>(row)),
                _ => throw new InvalidOperationException(row.EventType),
            };

            Assert.Equal(DeliveryKind.Completed, result.Kind);
            ran++;
        }

        return ran;
    }

    private readonly HashSet<Guid> ranCommands = [];

    public static T Read<T>(OutboxRow row) => JsonSerializer.Deserialize<T>(row.Body, MessageEnvelope.JsonOptions)!;

    public Task<OperationResult<RecipeSearchServiceModel>> SearchAsync(
        string? query,
        string? sort = null,
        string? cursor = null,
        int? limit = null,
        IReadOnlyList<string?>? include = null,
        IReadOnlyList<string?>? exclude = null,
        string? time = null,
        IReadOnlyList<string?>? diet = null,
        IReadOnlyList<string?>? without = null,
        string? cuisine = null,
        string? course = null,
        string? mainIngredient = null,
        string? occasion = null,
        string? equipment = null,
        string? difficulty = null,
        string? rating = null) =>
        AskAsync(new RecipeSearchViewModel
        {
            Q = query,
            Sort = sort,
            Cursor = cursor,
            Limit = limit,
            Include = Given(include),
            Exclude = Given(exclude),
            Time = time,
            Diet = Given(diet),
            Without = Given(without),
            Cuisine = cuisine,
            Course = course,
            MainIngredient = mainIngredient,
            Occasion = occasion,
            Equipment = equipment,
            Difficulty = difficulty,
            Rating = rating,
        });

    /// <summary>
    /// As the model binder gives them: a query string can carry a blank value, which the server reads as no value at
    /// all, but never a null one.
    /// </summary>
    private static string[]? Given(IReadOnlyList<string?>? values) =>
        values is null ? null : [.. values.Select(value => value ?? string.Empty)];

    public Task<OperationResult<RecipeSearchServiceModel>> AskAsync(RecipeSearchViewModel asked) =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeSearchFacade>()
            .SearchAsync(asked, CancellationToken.None));

    /// <summary>The cards for a named set of recipes, as the route answers them (ED-02, RP.4.4).</summary>
    public Task<OperationResult<RecipeCardsServiceModel>> CardsAsync(string? ids) =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeSearchFacade>()
            .CardsAsync(ids, CancellationToken.None));

    /// <summary>The home feed as the route answers it (RP.1.17).</summary>
    public Task<OperationResult<HomeFeedServiceModel>> HomeAsync(bool? forYou = null) =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IHomeFeedFacade>()
            .GetAsync(new HomeFeedViewModel { ForYou = forYou }, CancellationToken.None));

    /// <summary>Every category hub, as the browse page and the sitemap read them (RP.1.18).</summary>
    public Task<OperationResult<HubDirectoryServiceModel>> HubsAsync() =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeHubFacade>()
            .DirectoryAsync(CancellationToken.None));

    /// <summary>One hub as the route answers it.</summary>
    public Task<OperationResult<RecipeHubServiceModel>> HubAsync(string? kind, string? key) =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeHubFacade>()
            .GetAsync(kind, key, CancellationToken.None));

    /// <summary>One pass of the Worker's trending ranking. How many recipes the row holds.</summary>
    public Task<int> RankTrendingAsync() =>
        Host.InScopeAsync(provider => provider.GetRequiredService<ITrendingFacade>().RankAsync(CancellationToken.None));

    public Task<T> Projection<T>(Func<ISearchProjectionFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<ISearchProjectionFacade>()));

    public Task<T> Indexing<T>(Func<ISearchIndexingFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<ISearchIndexingFacade>()));

    public Task<int> DocumentCountAsync() => Host.QueryAsync(context => context.RecipeDocuments.CountAsync());

    public Task<string?> TitleOfAsync(Guid recipeId) =>
        Host.QueryAsync(context => context.RecipeDocuments.Where(document => document.RecipeId == recipeId)
            .Select(document => (string?)document.Title).SingleOrDefaultAsync());

    public ValueTask DisposeAsync() => Host.DisposeAsync();
}
