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
    private SearchHost(ServiceTestHost<SearchDbContext> host, FakeSearchIndex index, FakeRecipesPublication recipes, FakeCatalogReference catalog)
    {
        Host = host;
        Index = index;
        Recipes = recipes;
        Catalog = catalog;
    }

    public ServiceTestHost<SearchDbContext> Host { get; }

    public FakeSearchIndex Index { get; }

    public FakeRecipesPublication Recipes { get; }

    public FakeCatalogReference Catalog { get; }

    /// <param name="engine">A real engine's gateway to use in place of the fake one (<c>RelevanceTests</c>).</param>
    public static async Task<SearchHost> CreateAsync(Func<IServiceProvider, object>? engine = null)
    {
        var index = new FakeSearchIndex();
        var recipes = new FakeRecipesPublication();
        var catalog = new FakeCatalogReference();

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

                    services.AddScoped<RecipeVersionPublishedConsumer>();
                    services.AddScoped<IngredientChangedConsumer>();
                    services.AddScoped<TaxonomyTermChangedConsumer>();
                    services.AddScoped<IndexRecipesConsumer>();
                    services.AddScoped<SyncSynonymsConsumer>();
                },
                messaging => messaging
                    .Subscribe<RecipeVersionPublishedV1, RecipeVersionPublishedConsumer>()
                    .Subscribe<IngredientChangedV1, IngredientChangedConsumer>()
                    .Subscribe<TaxonomyTermChangedV1, TaxonomyTermChangedConsumer>()
                    .Receive<IndexRecipesV1, IndexRecipesConsumer>()
                    .Receive<SyncSynonymsV1, SyncSynonymsConsumer>()),
            index,
            recipes,
            catalog);
    }

    public Task<DeliveryResult> DeliverAsync<TMessage>(TMessage message) where TMessage : class, IIntegrationMessage =>
        Host.DeliverAsync(message);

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
        string? equipment = null,
        string? difficulty = null) =>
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
            Equipment = equipment,
            Difficulty = difficulty,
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
