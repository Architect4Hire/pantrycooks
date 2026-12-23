using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Search.Domain.Data;
using PantryCooks.Search.Domain.Managers.Documents;
using PantryCooks.Search.Domain.Managers.Hubs;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Domain.Business;

/// <summary>
/// The category hubs (RP.1.18, BR-02): a crawlable page for each of Catalog's cuisine, main-ingredient and occasion
/// terms, with its own landing copy, its own figures and the first page of its recipes.
/// </summary>
/// <remarks>
/// Every read is of Search's own copy and none asks the engine, so a hub still draws when the index is down — which
/// matters more here than anywhere, because these are the pages crawlers come back to (PC-210, following PC-205).
/// </remarks>
internal interface IRecipeHubBusiness
{
    /// <summary>Every hub there is, by kind: what the browse page lists and the sitemap is written from.</summary>
    Task<OperationResult<HubDirectoryServiceModel>> DirectoryAsync(CancellationToken cancellationToken);

    /// <summary>
    /// One hub, or <see cref="SearchErrorCodes.HubNotFound"/> for a kind that is not one of the three and for a term
    /// Catalog does not hold or has retired. A term an editor has <b>merged</b> answers the survivor's hub with
    /// <c>RedirectedFromKey</c> set, which the page turns into a 301 (AD-04, RP.4.5).
    /// </summary>
    Task<OperationResult<RecipeHubServiceModel>> GetAsync(string? kind, string? key, CancellationToken cancellationToken);
}

internal sealed class RecipeHubBusiness(
    ISearchDataLayer search, IClock clock, IOptions<HubOptions> options) : IRecipeHubBusiness
{
    public async Task<OperationResult<HubDirectoryServiceModel>> DirectoryAsync(CancellationToken cancellationToken)
    {
        var counts = await search.HubCountsAsync(cancellationToken).ConfigureAwait(false);

        return OperationResult<HubDirectoryServiceModel>.Success(new HubDirectoryServiceModel(
            clock.UtcNow,
            [
                .. HubKinds.All.Select(kind => new HubGroupServiceModel(
                    kind,
                    HubKinds.Heading(kind),
                    HubKinds.Lede(kind),

                    // By their words, which is how a directory is read; a hub's own page orders its siblings by size.
                    [.. OfKind(counts, kind).OrderBy(Words, StringComparer.OrdinalIgnoreCase).Select(count => Summary(kind, count))])),
            ]));
    }

    public async Task<OperationResult<RecipeHubServiceModel>> GetAsync(
        string? kind, string? key, CancellationToken cancellationToken)
    {
        // The kind and the key are route segments, so they are matched exactly: one address per hub, and the SSR host
        // sends a capitalised one to it with a 301 (RP.1.12, PC-173).
        if (!HubKinds.Known(kind) || string.IsNullOrWhiteSpace(key))
        {
            return NotFound();
        }

        var facet = HubKinds.FacetOf[kind!];
        var counts = await search.HubCountsAsync(cancellationToken).ConfigureAwait(false);
        var count = Of(counts, facet, key!);

        // No active term of that key. An editor may have merged it into another, and a hub's address is built from
        // the key, so the address has to go on working: the survivor's hub answers, with the key it was asked by, and
        // the page turns that into a 301 (AD-04, RP.4.5). A *retired* term is not a move and stays a 404 (PC-132):
        // the category is gone, and there is nowhere to send anyone.
        string? redirectedFrom = null;
        if (count is null)
        {
            if (await SurvivorKeyAsync(facet, key!, cancellationToken).ConfigureAwait(false) is not { } survivor)
            {
                return NotFound();
            }

            count = Of(counts, facet, survivor);
            if (count is null)
            {
                // The survivor has been retired, or the figures have not caught up with a term created a moment ago.
                return NotFound();
            }

            redirectedFrom = key;
        }

        var name = Words(count);

        // The cards are read on every request; the figures beside them are a held reading and may be a few minutes
        // behind it (PC-212). Where the two disagree the cards win, so a hub whose first recipe was published a
        // moment ago never reads "No Italian recipes yet" over a card of one (the review).
        var recipes = await CardsAsync(facet, count.Key, cancellationToken).ConfigureAwait(false);
        var facts = new HubFactsServiceModel(
            Math.Max(count.Recipes, recipes.Count), count.Tested, count.Quick, options.Value.QuickMinutes);

        // An editor's own copy first (AD-04, RP.4.5), then the copy written for the starter terms, then the hub's own
        // figures in words, so no hub is ever a heading over a bare list (PC-213, PC-214).
        var words = count.Words ?? HubCopy.Written(facet, count.Key) ?? HubFactWords.Compose(kind!, name, facts);

        return OperationResult<RecipeHubServiceModel>.Success(new RecipeHubServiceModel(
            kind!,
            count.Key,
            name,
            HubKinds.HubHeading(name),
            words.Lede,
            words.Paragraphs,
            facts,
            $"{HubKinds.SearchFacetOf[kind!]}={Uri.EscapeDataString(count.Key)}",

            // A hub with no recipes is its copy and nothing else: a page worth answering and not worth indexing
            // (PC-215). The sitemap leaves it out for the same reason.
            Indexable: facts.Recipes > 0,
            recipes,

            // What the link below the grid leads to: more recipes, or the same ones with the filters beside them.
            // Never below zero — the figures are read a moment apart, and a count that has not caught up with a
            // newly published recipe must not make this negative (PC-212).
            facts.Recipes - recipes.Count,
            Siblings(counts, kind!, count.Key),
            redirectedFrom));
    }

    /// <summary>The hub's first page of recipes, most-read then most recently published, as a search's cards.</summary>
    private async Task<IReadOnlyList<RecipeSearchResultServiceModel>> CardsAsync(
        string facet, string key, CancellationToken cancellationToken)
    {
        var recipeIds = await search.RecipesWithTermAsync(facet, key, HubKinds.PageSize, cancellationToken).ConfigureAwait(false);
        if (recipeIds.Count == 0)
        {
            return [];
        }

        var sources = await search.DocumentSourcesAsync(recipeIds, cancellationToken).ConfigureAwait(false);
        var cards = sources.ToDictionary(source => source.Recipe.RecipeId, SearchCards.From);
        return [.. recipeIds.Where(cards.ContainsKey).Select(recipeId => cards[recipeId])];
    }

    /// <summary>
    /// The other hubs of the same kind, the biggest first: a cook browsing sideways, and a crawler finding every hub
    /// from any one of them. A hub with no recipes is not linked — it is a page we have asked crawlers to leave.
    /// </summary>
    private static IReadOnlyList<HubSummaryServiceModel> Siblings(
        IReadOnlyList<HubCount> counts, string kind, string key) =>
        [
            .. OfKind(counts, kind)
                .Where(count => count.Recipes > 0 && !string.Equals(count.Key, key, StringComparison.Ordinal))
                .OrderByDescending(count => count.Recipes)
                .ThenBy(Words, StringComparer.OrdinalIgnoreCase)
                .Take(HubKinds.Siblings)
                .Select(count => Summary(kind, count)),
        ];

    private static HubCount? Of(IReadOnlyList<HubCount> counts, string facet, string key) =>
        counts.FirstOrDefault(row =>
            string.Equals(row.Facet, facet, StringComparison.Ordinal) && string.Equals(row.Key, key, StringComparison.Ordinal));

    /// <summary>
    /// The key of the term that answers for a merged one, or null when no term of that key was merged. A survivor
    /// that has itself been merged since is followed, because an editor may tidy up twice; the walk is bounded, so a
    /// cycle a producer's defect wrote cannot become a loop in a request.
    /// </summary>
    private async Task<string?> SurvivorKeyAsync(string facet, string key, CancellationToken cancellationToken)
    {
        var at = key;
        for (var hop = 0; hop < MaxMergeHops; hop++)
        {
            if (await search.MergedTermAsync(facet, at, cancellationToken).ConfigureAwait(false) is not { } survivor)
            {
                return hop == 0 ? null : at;
            }

            at = survivor.Key;
            if (survivor.State != TaxonomyTermStates.Merged)
            {
                return at;
            }
        }

        return null;
    }

    /// <summary>How far a chain of merges is followed before the address is simply not a hub's.</summary>
    private const int MaxMergeHops = 5;

    private static IEnumerable<HubCount> OfKind(IReadOnlyList<HubCount> counts, string kind) =>
        counts.Where(count => string.Equals(count.Facet, HubKinds.FacetOf[kind], StringComparison.Ordinal));

    private static HubSummaryServiceModel Summary(string kind, HubCount count) => new(
        kind, count.Key, Words(count), HubKinds.HubHeading(Words(count)), count.Recipes, count.LastModified);

    /// <summary>
    /// A term's words, or its key where Catalog has named it in no locale Search holds — the same answer the facets
    /// give, so a visitor always sees a word.
    /// </summary>
    private static string Words(HubCount count) =>
        string.IsNullOrWhiteSpace(count.Name) ? count.Key : count.Name;

    private static OperationError NotFound() =>
        OperationError.Of(SearchErrorCodes.HubNotFound, "There is no such category.");
}
