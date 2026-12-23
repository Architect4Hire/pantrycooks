using System.Globalization;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Search.Domain.Data;
using PantryCooks.Search.Domain.Managers.Documents;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Domain.Business;

/// <summary>
/// A recipe search (RP.1.13, SR-01): which words, in which order, which slice, which ingredients in and out (RP.1.15,
/// SR-02) — and the answer in the shape a card is drawn from. The matching itself, typos and synonyms included, is
/// the index's; what an ingredient's name means is Catalog's words (<see cref="IngredientTokens"/>), and what a facet
/// offers is <see cref="SearchFacets"/>'s and Catalog's terms (RP.1.16, SR-03).
/// </summary>
internal interface IRecipeSearchBusiness
{
    Task<OperationResult<RecipeSearchServiceModel>> SearchAsync(
        RecipeSearchViewModel asked, CancellationToken cancellationToken);

    /// <summary>
    /// The cards for a named set of recipes, in the order they were given (ED-02, RP.4.4): what a page that already
    /// knows which recipes it shows asks for.
    /// </summary>
    Task<OperationResult<RecipeCardsServiceModel>> CardsAsync(string? ids, CancellationToken cancellationToken);
}

internal sealed class RecipeSearchBusiness(ISearchDataLayer search) : IRecipeSearchBusiness
{
    public async Task<OperationResult<RecipeCardsServiceModel>> CardsAsync(
        string? ids, CancellationToken cancellationToken)
    {
        var asked = new List<Guid>();

        foreach (var part in (ids ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries
            | StringSplitOptions.TrimEntries))
        {
            // A value that is not an id is refused rather than skipped: a caller that mistyped one would otherwise
            // be shown a page with a card quietly missing from it.
            if (!Guid.TryParse(part, out var recipeId))
            {
                return OperationError.ForField(
                    SearchErrorCodes.QueryInvalid,
                    "That is not a recipe.",
                    "ids",
                    "Each value is a recipe's id, separated by commas.");
            }

            if (!asked.Contains(recipeId))
            {
                asked.Add(recipeId);
            }
        }

        if (asked.Count > SearchLimits.MaxCards)
        {
            return OperationError.ForField(
                SearchErrorCodes.QueryInvalid,
                "That is more recipes than one read answers for.",
                "ids",
                $"Ask for at most {SearchLimits.MaxCards}.");
        }

        if (asked.Count == 0)
        {
            // Nothing asked for is nothing to answer, not a refusal: a page whose article embeds no recipe reads
            // this and draws no cards.
            return new RecipeCardsServiceModel([]);
        }

        var sources = await search.DocumentSourcesAsync(asked, cancellationToken).ConfigureAwait(false);
        var cards = sources.ToDictionary(source => source.Recipe.RecipeId, SearchCards.From);

        // In the order they were asked for, and a recipe the copy does not hold — never published, or hidden since
        // — is left out rather than answered empty.
        return new RecipeCardsServiceModel([.. asked.Where(cards.ContainsKey).Select(recipeId => cards[recipeId])]);
    }

    public async Task<OperationResult<RecipeSearchServiceModel>> SearchAsync(
        RecipeSearchViewModel asked, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(asked);

        var (query, sort, cursor, limit, include, exclude) =
            (asked.Q, asked.Sort, asked.Cursor, asked.Limit, asked.Include, asked.Exclude);

        var words = Words(query);
        if (words.Length > SearchLimits.QueryLength)
        {
            return Invalid("q", $"Search for at most {SearchLimits.QueryLength} characters.");
        }

        var order = string.IsNullOrWhiteSpace(sort) ? SearchSorts.Relevance : sort.Trim().ToLowerInvariant();
        if (!SearchSorts.All.Contains(order, StringComparer.Ordinal))
        {
            return Invalid("sort", $"Sort by one of: {string.Join(", ", SearchSorts.All)}.");
        }

        var size = limit ?? SearchLimits.DefaultPageSize;
        if (size is < 1 or > SearchLimits.MaxPageSize)
        {
            return Invalid("limit", $"Ask for between 1 and {SearchLimits.MaxPageSize} recipes a page.");
        }

        var (tokens, tokenField, tokenAdvice) = IngredientTokens.Read(include, exclude);
        if (tokenField is not null)
        {
            return Invalid(tokenField, tokenAdvice!);
        }

        // The values every facet offers: fixed sets for time, diet, allergens and difficulty, and Catalog's active
        // terms for cuisine, course and equipment, read from Search's own projection (RP.1.16).
        var offered = await OfferedAsync(cancellationToken).ConfigureAwait(false);
        var (selections, facetField, facetAdvice) = FacetSelections.Read(asked.FacetValues(), offered);
        if (facetField is not null)
        {
            return Invalid(facetField, facetAdvice!);
        }

        var offset = 0;
        if (!string.IsNullOrEmpty(cursor))
        {
            if (SearchCursor.Read(cursor) is not { } read)
            {
                return OperationError.ForField(
                    SearchErrorCodes.CursorInvalid, "That is not a page of this search.", "cursor", "Start the search again.");
            }

            offset = read;
        }

        // Never past what the engine can reach (PC-183): the last page is short rather than refused.
        var take = Math.Min(size, SearchLimits.MaxReachable - offset);

        var matches = tokens.Count == 0
            ? []
            : await search.IngredientsNamedAsync([.. tokens.Select(token => token.Word)], cancellationToken).ConfigureAwait(false);

        // The counts are the filters panel's, and the panel is drawn with the first page: a later page of one search
        // asks for its recipes alone, and spends nothing on counts the page already has.
        var first = string.IsNullOrEmpty(cursor);

        var answer = await search.SearchAsync(
            new IndexQuery(words, order, offset, take)
            {
                Ingredients = IngredientTokens.Resolve(tokens, matches),
                Facets = FacetSelections.Resolve(selections),
                CountFacets = first ? SearchFacets.All : [],
            },
            cancellationToken).ConfigureAwait(false);
        if (answer is null)
        {
            return OperationError.Of(
                SearchErrorCodes.IndexUnavailable, "Search is not answering just now. Try again in a moment.");
        }

        var reachable = Math.Min(answer.EstimatedTotal, SearchLimits.MaxReachable);
        var next = offset + answer.Hits.Count;
        var nextCursor = answer.Hits.Count == take && next < reachable ? SearchCursor.Write(next) : null;

        // The engine's count is its estimate; past what a reader can reach it is only ever an estimate, and the page
        // says "about".
        return new RecipeSearchServiceModel(
            words,
            order,
            [.. tokens.Where(token => !token.Exclude).Select(token => token.Word)],
            [.. tokens.Where(token => token.Exclude).Select(token => token.Word)],
            Math.Max(answer.EstimatedTotal, offset + answer.Hits.Count),
            answer.EstimatedTotal >= SearchLimits.MaxReachable,
            [.. answer.Hits.Select(Result).OfType<RecipeSearchResultServiceModel>()],
            nextCursor,
            first ? Facets(offered, selections, answer.Counts) : []);
    }

    /// <summary>
    /// Every value each facet offers, in the order it offers them (RP.1.16): the fixed sets this service owns the
    /// words for, and Catalog's active terms for the three taxonomy facets, by their words.
    /// </summary>
    private async Task<IReadOnlyDictionary<string, IReadOnlyList<FacetValue>>> OfferedAsync(CancellationToken cancellationToken)
    {
        var terms = await search.ActiveTermsAsync(
            [.. SearchFacets.TaxonomyFacetOf.Values], cancellationToken).ConfigureAwait(false);

        var offered = new Dictionary<string, IReadOnlyList<FacetValue>>(StringComparer.Ordinal)
        {
            [SearchFacets.Time] =
                [.. SearchTimeFacet.Bands.Select(band => new FacetValue(
                    band.ToString(CultureInfo.InvariantCulture), SearchTimeFacet.Label(band)))],
            [SearchFacets.Rating] =
                [.. SearchRatingFacet.Bands.Select(band => new FacetValue(
                    band.ToString(CultureInfo.InvariantCulture), SearchRatingFacet.Label(band)))],
            [SearchFacets.Diet] = [.. SearchDietFacet.Values.Select(value => new FacetValue(value.Key, value.Label))],
            [SearchFacets.Without] = [.. SearchAllergenFacet.Values.Select(value => new FacetValue(value.Key, value.Label))],
            [SearchFacets.Difficulty] =
                [.. SearchDifficultyFacet.Values.Select(value => new FacetValue(value.Key, value.Label))],
        };

        foreach (var (facet, taxonomy) in SearchFacets.TaxonomyFacetOf)
        {
            // A term Catalog has not named yet is shown by its key rather than left out: a visitor sees a word, and
            // the facet is never short of a value the index may hold.
            offered[facet] =
                [.. terms.Where(term => term.Facet == taxonomy)
                    .Select(term => new FacetValue(term.Key, term.Name ?? term.Key) { FormerValues = term.FormerKeys })];
        }

        return offered;
    }

    /// <summary>
    /// The facets as the answer carries them: every value a facet offers, its count and whether this search named it.
    /// A value the engine did not see counts 0 — an answer, not a gap, so the page works nothing out.
    /// </summary>
    private static IReadOnlyList<SearchFacetServiceModel> Facets(
        IReadOnlyDictionary<string, IReadOnlyList<FacetValue>> offered,
        IReadOnlyList<FacetSelection> selections,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> counts)
    {
        var chosen = selections.ToDictionary(selection => selection.Facet, selection => selection.Values, StringComparer.Ordinal);

        return
        [
            .. SearchFacets.All.Select(facet =>
            {
                var found = counts.TryGetValue(facet, out var byValue)
                    ? byValue
                    : new Dictionary<string, int>(StringComparer.Ordinal);
                var selected = chosen.TryGetValue(facet, out var values) ? values : [];

                return new SearchFacetServiceModel(
                    facet,
                    FacetLabels.Of(facet),
                    SearchFacets.MaxValues(facet) > 1,
                    [.. offered[facet].Select(value => new SearchFacetValueServiceModel(
                        value.Value,
                        value.Label,
                        found.TryGetValue(value.Value, out var count) ? count : 0,
                        selected.Contains(value.Value, StringComparer.Ordinal)))]);
            }),
        ];
    }

    /// <summary>The words as the server reads them: trimmed, with every run of white space one space.</summary>
    private static string Words(string? query) =>
        string.Join(' ', (query ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>A hit as a card draws it, or null for one the index holds in a shape this code does not read.</summary>
    private static RecipeSearchResultServiceModel? Result(IndexResult hit) =>
        Guid.TryParse(hit.Id, CultureInfo.InvariantCulture, out var id) && !string.IsNullOrEmpty(hit.Slug)
            ? new RecipeSearchResultServiceModel(
                id,
                hit.Slug,
                hit.Title,
                hit.Summary,
                hit.Byline ?? "PantryCooks",
                hit.Tested,
                hit.TotalMinutes,
                hit.Difficulty,
                hit.Picture,
                hit.Rating,
                hit.RatingCount)
            : null;

    private static OperationError Invalid(string field, string advice) =>
        OperationError.ForField(SearchErrorCodes.QueryInvalid, "That is not a search this page can run.", field, advice);
}
