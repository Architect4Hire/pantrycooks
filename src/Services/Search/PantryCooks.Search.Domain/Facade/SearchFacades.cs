using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Community.Contracts;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Search.Domain.Business;
using PantryCooks.Search.Domain.Managers.Analytics;
using PantryCooks.Search.Domain.Managers.Home;
using PantryCooks.Search.Domain.Managers.Hubs;
using PantryCooks.Search.Domain.Managers.Projection;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Domain.Facade;

/// <summary>
/// Searching recipes (<c>/api/v1/search/recipes</c>, RP.1.13, SR-01). Public: the index holds published recipes only,
/// so there is nothing in an answer a visitor may not read, and no account or household is asked for.
/// </summary>
public interface IRecipeSearchFacade
{
    /// <summary>
    /// One page of recipes matching the words asked for, typos and synonyms included, that have every ingredient
    /// included and none excluded (RP.1.15) and carry every facet value chosen (RP.1.16) — with the facets' counts
    /// beside it on the first page.
    /// </summary>
    /// <summary>
    /// The cards for a named set of recipes, in the order they were given (ED-02, RP.4.4): read out of Search's own
    /// copy, which is the same card the home feed, the search page and every hub draw.
    /// </summary>
    Task<OperationResult<RecipeCardsServiceModel>> CardsAsync(string? ids, CancellationToken cancellationToken);

    Task<OperationResult<RecipeSearchServiceModel>> SearchAsync(
        RecipeSearchViewModel asked, CancellationToken cancellationToken);
}

/// <summary>
/// The public home feed (<c>GET /api/v1/search/home</c>, RP.1.17, BR-01). Public: every row is published recipes out
/// of Search's own copy, so there is nothing in an answer a visitor may not read.
/// </summary>
public interface IHomeFeedFacade
{
    /// <summary>
    /// The feed's rows, in the page's order.
    /// </summary>
    /// <param name="asked">Whether the first row is to be the visitor's own.</param>
    /// <param name="cancellationToken">The request's token.</param>
    Task<OperationResult<HomeFeedServiceModel>> GetAsync(HomeFeedViewModel asked, CancellationToken cancellationToken);
}

/// <summary>
/// The category hubs (<c>/api/v1/search/hubs</c>, RP.1.18, BR-02). Public: a hub lists published recipes carrying one
/// of Catalog's terms, so there is nothing in an answer a visitor may not read.
/// </summary>
public interface IRecipeHubFacade
{
    /// <summary>Every hub there is, by kind.</summary>
    Task<OperationResult<HubDirectoryServiceModel>> DirectoryAsync(CancellationToken cancellationToken);

    /// <summary>One hub: its copy, its figures, its first page of recipes and its siblings.</summary>
    /// <param name="kind">One of <see cref="HubKinds.All"/>, from the route.</param>
    /// <param name="key">Catalog's term key, from the route.</param>
    /// <param name="cancellationToken">The request's token.</param>
    Task<OperationResult<RecipeHubServiceModel>> GetAsync(string? kind, string? key, CancellationToken cancellationToken);
}

/// <summary>Working out the trending row, which Search's Worker does on a schedule (RP.1.17, PC-203).</summary>
public interface ITrendingFacade
{
    /// <summary>One pass. How many recipes the row now holds.</summary>
    Task<int> RankAsync(CancellationToken cancellationToken);
}

/// <summary>Search's copies, kept by the Api's consumers and its backfills when it starts.</summary>
public interface ISearchProjectionFacade
{
    Task<(ProjectionOutcome Outcome, string? Problem)> ApplyRecipeAsync(RecipeVersionPublishedV1 message, CancellationToken cancellationToken);

    /// <summary>
    /// Takes a recipe that has left the public out of Search's copy and out of the index (RP.3.2): moderation hid it,
    /// or an editor retired it.
    /// </summary>
    Task<(ProjectionOutcome Outcome, string? Problem)> ApplyRecipeRemovalAsync(RecipeHiddenV1 message, CancellationToken cancellationToken);

    Task<(ProjectionOutcome Outcome, string? Problem)> ApplyIngredientAsync(IngredientChangedV1 message, CancellationToken cancellationToken);

    Task<(ProjectionOutcome Outcome, string? Problem)> ApplyTermAsync(TaxonomyTermChangedV1 message, CancellationToken cancellationToken);

    Task<(ProjectionOutcome Outcome, string? Problem)> ApplyViewRankingAsync(RecipeViewsRankedV1 message, CancellationToken cancellationToken);

    /// <summary>
    /// Community says a recipe's rating has moved (CM-03, RP.3.7): the figures go into Search's copy, and the
    /// command to write that recipe's document again goes with them.
    /// </summary>
    Task<(ProjectionOutcome Outcome, string? Problem)> ApplyRatingAsync(
        RecipeRatingChangedV1 message, CancellationToken cancellationToken);

    Task<int> BackfillRecipesAsync(CancellationToken cancellationToken);

    Task<int> BackfillCatalogAsync(CancellationToken cancellationToken);
}

/// <summary>The index's own work, done by the Worker from the commands on <c>search-indexing</c>.</summary>
public interface ISearchIndexingFacade
{
    Task<int> IndexRecipesAsync(IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken);

    Task<int> SyncSynonymsAsync(CancellationToken cancellationToken);

    Task<int> BootstrapAsync(CancellationToken cancellationToken);
}

internal sealed class RecipeSearchFacade(IRecipeSearchBusiness search, IAnalyticsLog analytics) : IRecipeSearchFacade
{
    /// <summary>
    /// Nothing is recorded in the funnel: a page drawing the cards it was already going to draw is not a search
    /// somebody made, and a count of them would be a count of renders (`.claude/rules/analytics.md`).
    /// </summary>
    public Task<OperationResult<RecipeCardsServiceModel>> CardsAsync(string? ids, CancellationToken cancellationToken) =>
        search.CardsAsync(ids, cancellationToken);

    public async Task<OperationResult<RecipeSearchServiceModel>> SearchAsync(
        RecipeSearchViewModel asked, CancellationToken cancellationToken)
    {
        var result = await search.SearchAsync(asked, cancellationToken).ConfigureAwait(false);

        // An answered search is a search in the funnel (RP.0.11): how many words, how many filters, how many
        // recipes and in which order — never the words, never which filters, and never the asker, because Search
        // records anonymous counts only (PC-82).
        if (result.Succeeded)
        {
            analytics.Record(AnalyticsEventNames.SearchPerformed, fields =>
            {
                fields
                    .Choice("surface", SearchFunnel.Surface)
                    .Count("termCount", SearchFunnel.TermsIn(result.Value.Query))
                    .Count("filterCount", SearchFunnel.FiltersIn(result.Value))
                    .Count("resultCount", result.Value.Total);

                if (SearchFunnel.SortOf(result.Value.Sort) is { } sort)
                {
                    fields.Choice("sort", sort);
                }
            });
        }

        return result;
    }
}

internal sealed class HomeFeedFacade(IHomeFeedBusiness home, ICurrentCaller caller) : IHomeFeedFacade
{
    public Task<OperationResult<HomeFeedServiceModel>> GetAsync(
        HomeFeedViewModel asked, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(asked);

        // Who is asking comes from the gateway's token and from nowhere else: a request may say it wants its own
        // first row, and whether it gets one is decided here (.claude/rules/tenancy.md, "Resolution"). An anonymous
        // request asking for it gets the trending row rather than a refusal — there is nothing to refuse.
        var forVisitor = asked.ForYou == true && !string.IsNullOrEmpty(caller.AccountId);
        return home.GetAsync(forVisitor, cancellationToken);
    }
}

internal sealed class RecipeHubFacade(IRecipeHubBusiness hubs) : IRecipeHubFacade
{
    public Task<OperationResult<HubDirectoryServiceModel>> DirectoryAsync(CancellationToken cancellationToken) =>
        hubs.DirectoryAsync(cancellationToken);

    public Task<OperationResult<RecipeHubServiceModel>> GetAsync(
        string? kind, string? key, CancellationToken cancellationToken) =>
        hubs.GetAsync(kind, key, cancellationToken);
}

internal sealed class TrendingFacade(ITrendingBusiness trending) : ITrendingFacade
{
    public Task<int> RankAsync(CancellationToken cancellationToken) => trending.RankAsync(cancellationToken);
}

internal sealed class SearchProjectionFacade(ISearchProjectionBusiness projection) : ISearchProjectionFacade
{
    public Task<(ProjectionOutcome Outcome, string? Problem)> ApplyRecipeAsync(
        RecipeVersionPublishedV1 message, CancellationToken cancellationToken) =>
        projection.ApplyRecipeAsync(RecipeUpdate.From(message), cancellationToken);

    public Task<(ProjectionOutcome Outcome, string? Problem)> ApplyRecipeRemovalAsync(
        RecipeHiddenV1 message, CancellationToken cancellationToken) =>
        projection.ApplyRecipeRemovalAsync(RecipeRemoval.From(message), cancellationToken);

    public Task<(ProjectionOutcome Outcome, string? Problem)> ApplyIngredientAsync(
        IngredientChangedV1 message, CancellationToken cancellationToken) =>
        projection.ApplyIngredientAsync(
            IngredientUpdate.From(message.IngredientId, message.Key, message.State, message.MergedIntoId, message.Version, message.Words),
            cancellationToken);

    public Task<(ProjectionOutcome Outcome, string? Problem)> ApplyTermAsync(
        TaxonomyTermChangedV1 message, CancellationToken cancellationToken) =>
        projection.ApplyTermAsync(
            TermUpdate.From(message.TermId, message.Facet, message.Key, message.State, message.Version, message.Names,
                message.MergedIntoId, message.Landing),
            cancellationToken);

    public Task<(ProjectionOutcome Outcome, string? Problem)> ApplyRatingAsync(
        RecipeRatingChangedV1 message, CancellationToken cancellationToken) =>
        projection.ApplyRatingAsync(RatingUpdate.From(message), cancellationToken);

    public Task<(ProjectionOutcome Outcome, string? Problem)> ApplyViewRankingAsync(
        RecipeViewsRankedV1 message, CancellationToken cancellationToken) =>
        projection.ApplyViewRankingAsync(ViewRankingUpdate.From(message), cancellationToken);

    public Task<int> BackfillRecipesAsync(CancellationToken cancellationToken) => projection.BackfillRecipesAsync(cancellationToken);

    public Task<int> BackfillCatalogAsync(CancellationToken cancellationToken) => projection.BackfillCatalogAsync(cancellationToken);
}

internal sealed class SearchIndexingFacade(ISearchIndexingBusiness indexing) : ISearchIndexingFacade
{
    public Task<int> IndexRecipesAsync(IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken) =>
        indexing.IndexRecipesAsync(recipeIds, cancellationToken);

    public Task<int> SyncSynonymsAsync(CancellationToken cancellationToken) => indexing.SyncSynonymsAsync(cancellationToken);

    public Task<int> BootstrapAsync(CancellationToken cancellationToken) => indexing.BootstrapAsync(cancellationToken);
}
