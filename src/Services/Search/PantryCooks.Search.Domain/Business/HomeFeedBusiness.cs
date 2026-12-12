using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Search.Domain.Data;
using PantryCooks.Search.Domain.Managers.Documents;
using PantryCooks.Search.Domain.Managers.Home;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Domain.Business;

/// <summary>
/// The public home feed (RP.1.17, BR-01): a few rows of published recipes out of Search's own copy.
/// </summary>
internal interface IHomeFeedBusiness
{
    /// <summary>
    /// The rows, in the page's order, leaving out any that has nothing to show.
    /// </summary>
    /// <param name="forVisitor">
    /// Whether the first row is this visitor's own (PC-204): true only for a request the Api knows carries a user
    /// token. It changes the row's key and its words, never which recipes are in it, because Search has nothing
    /// personal it may rank by.
    /// </param>
    /// <param name="cancellationToken">The request's token.</param>
    Task<OperationResult<HomeFeedServiceModel>> GetAsync(bool forVisitor, CancellationToken cancellationToken);
}

internal sealed class HomeFeedBusiness(
    ISearchDataLayer search, IClock clock, IOptions<HomeFeedOptions> options) : IHomeFeedBusiness
{
    public async Task<OperationResult<HomeFeedServiceModel>> GetAsync(bool forVisitor, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var season = HomeSeasons.Of(now, options.Value.SouthernHemisphere);

        var (trendingIds, trendingAsOf) = await search.TrendingRowAsync(HomeFeedRows.RowSize, cancellationToken)
            .ConfigureAwait(false);
        var seasonalIds = await search.RecipesWithTermAsync(HomeSeasons.Facet, season, HomeFeedRows.RowSize, cancellationToken)
            .ConfigureAwait(false);
        var editorialIds = await search.EditorialRecipesAsync(HomeFeedRows.RowSize, cancellationToken).ConfigureAwait(false);

        // One read of the copy for every row: a recipe in two rows is read once, and each row keeps its own order.
        var cards = await CardsAsync(
            [.. trendingIds.Concat(seasonalIds).Concat(editorialIds).Distinct()], cancellationToken).ConfigureAwait(false);

        var rows = new List<HomeFeedRowServiceModel>(3);

        Add(rows, First(forVisitor, trendingAsOf), InOrder(trendingIds, cards));
        Add(rows, Seasonal(season), InOrder(seasonalIds, cards));
        Add(rows, Picks(), InOrder(editorialIds, cards));

        return OperationResult<HomeFeedServiceModel>.Success(new HomeFeedServiceModel(now, rows));
    }

    /// <summary>
    /// The first row. For a visitor the server knows is signed in it is "For you", standing in for trending until
    /// Search has a signal of its own to rank by — which is said in the lede and in <c>fallbackOf</c>, never
    /// implied (PC-204). For everyone else, and so in every server-rendered page, it is trending itself.
    /// </summary>
    private static HomeFeedRowServiceModel First(bool forVisitor, DateTimeOffset? asOf) => forVisitor
        ? new HomeFeedRowServiceModel(
            HomeFeedRows.ForYou,
            "For you",
            "Following what the whole kitchen is cooking this week. Save a few recipes and this row will follow your taste.",
            "sort=newest",
            HomeFeedRows.Trending,
            asOf,
            [])
        : new HomeFeedRowServiceModel(
            HomeFeedRows.Trending,
            "Popular this week",
            "What everyone has been cooking over the last seven days.",
            "sort=newest",
            null,
            asOf,
            []);

    private static HomeFeedRowServiceModel Seasonal(string season) => new(
        HomeFeedRows.Seasonal,
        HomeSeasons.Heading(season),
        "Recipes our editors have tagged for the time of year.",
        "season=" + season,
        null,
        null,
        []);

    private static HomeFeedRowServiceModel Picks() => new(
        HomeFeedRows.Picks,
        "From the test kitchen",
        "Tested in our kitchen, and the recipes our editors wrote themselves.",
        null,
        null,
        null,
        []);

    /// <summary>A row is sent only when it has recipes in it: a page draws the rows it is given.</summary>
    private static void Add(
        List<HomeFeedRowServiceModel> rows,
        HomeFeedRowServiceModel row,
        IReadOnlyList<RecipeSearchResultServiceModel> recipes)
    {
        if (recipes.Count > 0)
        {
            rows.Add(row with { Recipes = recipes });
        }
    }

    private static IReadOnlyList<RecipeSearchResultServiceModel> InOrder(
        IReadOnlyList<Guid> recipeIds, IReadOnlyDictionary<Guid, RecipeSearchResultServiceModel> cards) =>
        [.. recipeIds.Where(cards.ContainsKey).Select(recipeId => cards[recipeId])];

    private async Task<IReadOnlyDictionary<Guid, RecipeSearchResultServiceModel>> CardsAsync(
        IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken)
    {
        if (recipeIds.Count == 0)
        {
            return new Dictionary<Guid, RecipeSearchResultServiceModel>();
        }

        var sources = await search.DocumentSourcesAsync(recipeIds, cancellationToken).ConfigureAwait(false);
        return sources.ToDictionary(source => source.Recipe.RecipeId, SearchCards.From);
    }
}
