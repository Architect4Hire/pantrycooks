using Microsoft.AspNetCore.Mvc;

namespace PantryCooks.Search.Domain.Managers.Querying;

/// <summary>
/// One page of a recipe search (<c>GET /api/v1/search/recipes</c>, RP.1.13, SR-01): published recipes only, best match
/// first unless another order was asked for.
/// </summary>
/// <param name="Query">The words searched for, as the server read them: trimmed, inner spaces collapsed. Empty for every recipe.</param>
/// <param name="Sort">The order: one of <see cref="SearchSorts"/>.</param>
/// <param name="Include">
/// The ingredients every recipe has (RP.1.15), as the server read them: in matching form, each once, in the order asked.
/// A word that is one of Catalog's ingredients means that ingredient and all its other words.
/// </param>
/// <param name="Exclude">The ingredients no recipe has, read the same way; leaving one out leaves out its synonyms too.</param>
/// <param name="Total">
/// How many recipes match, as the index estimates it. Exact for a small answer, an estimate for a large one; a page
/// says "about" when <paramref name="TotalIsEstimate"/>.
/// </param>
/// <param name="TotalIsEstimate">Whether <paramref name="Total"/> is the index's estimate rather than a count.</param>
/// <param name="Results">This page's recipes, in order.</param>
/// <param name="NextCursor">What to send as <c>cursor</c> for the next page, or null on the last page that can be shown.</param>
/// <param name="Facets">
/// Every facet a search can be narrowed by, in the order the filters panel shows them (RP.1.16), each with every
/// value it offers, that value's count and whether it is chosen. Empty on a later page of one search, whose counts
/// the first page already said.
/// </param>
public sealed record RecipeSearchServiceModel(
    string Query,
    string Sort,
    IReadOnlyList<string> Include,
    IReadOnlyList<string> Exclude,
    int Total,
    bool TotalIsEstimate,
    IReadOnlyList<RecipeSearchResultServiceModel> Results,
    string? NextCursor,
    IReadOnlyList<SearchFacetServiceModel> Facets);

/// <summary>
/// One facet of a recipe search (RP.1.16, SR-03): what it is called in a request, the words a page puts above it, and
/// every value it offers with that value's count.
/// </summary>
/// <param name="Facet">Its request parameter, one of <see cref="SearchFacets.All"/>.</param>
/// <param name="Label">The words a page puts above it — "Leave out allergens".</param>
/// <param name="Multiple">
/// Whether a search may name several of its values, every one of which then holds: true for the diets and the
/// allergens, which stack, false for a facet that answers one question.
/// </param>
/// <param name="Values">Every value it offers, in its own order.</param>
public sealed record SearchFacetServiceModel(
    string Facet, string Label, bool Multiple, IReadOnlyList<SearchFacetValueServiceModel> Values);

/// <summary>
/// One value of a facet: what to send, the words to show, and how many recipes it would give.
/// </summary>
/// <param name="Value">What a request sends for it.</param>
/// <param name="Label">The words a page shows — "Under 30 min", "Gluten-free", "Italian".</param>
/// <param name="Count">
/// How many recipes this value would give, with every <b>other</b> filter in force and this facet's own choice set
/// aside — so the number beside a value a cook has not picked says what picking it would give, and the one beside
/// the value they did pick stays on the page. 0 is an answer, not a gap: it means this value and the rest of the
/// search have nothing in common.
/// </param>
/// <param name="Selected">Whether this search named it, as the server read it.</param>
public sealed record SearchFacetValueServiceModel(string Value, string Label, int Count, bool Selected);

/// <summary>One recipe in a search's results: what its card draws, and nothing a card does not.</summary>
/// <param name="Id">The recipe.</param>
/// <param name="Slug">Its slug: the page is <c>/recipes/{slug}</c>.</param>
/// <param name="Title">The author's title.</param>
/// <param name="Summary">The sentence or two under it, or null.</param>
/// <param name="Byline">Who it is from, as words: the source's label until bylines exist (RP.4.3, PC-181).</param>
/// <param name="Tested">Whether the test kitchen has marked it tested.</param>
/// <param name="TotalMinutes">Total time, or null when its author gave none.</param>
/// <param name="Difficulty"><c>easy</c>, <c>medium</c>, <c>hard</c>, or null.</param>
/// <param name="Picture">The card's picture, or null.</param>
/// <param name="Rating">
/// Its average rating as Community worked it out (CM-03, RP.3.7), or null for a recipe nobody has rated — never 0,
/// because nobody rated it nought, and a card draws no stars rather than five empty ones.
/// </param>
/// <param name="RatingCount">How many accounts have rated it; 0 when none has.</param>
public sealed record RecipeSearchResultServiceModel(
    Guid Id,
    string Slug,
    string Title,
    string? Summary,
    string Byline,
    bool Tested,
    int? TotalMinutes,
    string? Difficulty,
    SearchPictureServiceModel? Picture,
    decimal? Rating = null,
    int RatingCount = 0);

/// <summary>
/// The cards for a named set of recipes (ED-02, RP.4.4): what a page that already knows which recipes it is showing
/// asks for, rather than searching for them.
/// </summary>
/// <remarks>
/// <para>
/// Built for the **embedded recipe cards in an article** (`.claude/rules/community.md`, "Editorial"). An article
/// stores a recipe's id and nothing else — not its title, not its rating, not its picture — so the card a reader
/// sees is read when the page renders, and there is no column in the <c>editorial</c> schema a stale copy could
/// live in. It is the same card the home feed, the search page and every hub draw, so a recipe looks the same
/// wherever it appears.
/// </para>
/// <para>
/// <b>In the order they were asked for</b>, and a recipe Search's copy does not hold is simply not in the answer:
/// an article naming a recipe that has since left the public draws no card for it, which is what a public page has
/// to do.
/// </para>
/// </remarks>
/// <param name="Recipes">The cards, in the order the ids were given.</param>
public sealed record RecipeCardsServiceModel(IReadOnlyList<RecipeSearchResultServiceModel> Recipes);

/// <summary>A card's picture: its intrinsic size, its alt text and its renditions grouped by format.</summary>
/// <param name="AssetId">Media's asset id.</param>
/// <param name="Width">The intrinsic width a card lays out against.</param>
/// <param name="Height">The intrinsic height.</param>
/// <param name="AltText">What is visible in it, in the uploader's own words, or null.</param>
/// <param name="Sources">The renditions by format, widest browser support last, as a <c>&lt;picture&gt;</c> offers them.</param>
public sealed record SearchPictureServiceModel(
    Guid AssetId, int Width, int Height, string? AltText, IReadOnlyList<SearchPictureSourceServiceModel> Sources);

/// <summary>One format of a card's picture: the shape of Recipes' picture source, so a page draws both alike.</summary>
/// <param name="Format"><c>avif</c>, <c>webp</c> or <c>jpeg</c>.</param>
/// <param name="MediaType">The <c>type</c> of the <c>&lt;source&gt;</c>.</param>
/// <param name="Srcset">Each rendition's URL and its width descriptor, narrowest first.</param>
/// <param name="Renditions">The same set, structured, narrowest first.</param>
public sealed record SearchPictureSourceServiceModel(
    string Format, string MediaType, string Srcset, IReadOnlyList<SearchRenditionServiceModel> Renditions);

/// <summary>One rendition of a card's picture.</summary>
public sealed record SearchRenditionServiceModel(string Url, int Width, int Height);

/// <summary>The orders a search can be read in. Most made arrives with made-its (RP.3.8).</summary>
public static class SearchSorts
{
    /// <summary>Best match: the index's own ranking of the words.</summary>
    public const string Relevance = "relevance";

    /// <summary>Shortest total time first; a recipe with no times goes last.</summary>
    public const string Quickest = "quickest";

    /// <summary>Most recently published first.</summary>
    public const string Newest = "newest";

    /// <summary>
    /// Best rated first (CM-03, RP.3.7); a recipe nobody has rated goes last, because its average is no average at
    /// all rather than a nought.
    /// </summary>
    public const string TopRated = "top-rated";

    public static IReadOnlyList<string> All { get; } = [Relevance, Quickest, Newest, TopRated];
}

/// <summary>The bounds of a search request, which a request outside of is refused rather than quietly clamped.</summary>
public static class SearchLimits
{
    /// <summary>The longest query read, in characters. The engine reads ten words; this is generous for those.</summary>
    public const int QueryLength = 200;

    public const int DefaultPageSize = 24;

    public const int MaxPageSize = 48;

    /// <summary>
    /// How far into an answer a reader can page (PC-183): the engine's own ceiling, <c>maxTotalHits</c>. A search with
    /// more matches than this is narrowed by its words, its ingredients (RP.1.15) or its facets (RP.1.16).
    /// </summary>
    public const int MaxReachable = 1000;

    /// <summary>
    /// How many recipes one cards read may name (ED-02, RP.4.4). An article's roundup is a dozen or two; a request
    /// for more than this is a caller using the route for something it is not, and is refused rather than clamped.
    /// </summary>
    public const int MaxCards = 50;
}

/// <summary>What a request asks a recipe search for: the HTTP shape, bound from the query string.</summary>
/// <remarks>
/// A ViewModel, so the route's shape is in one place rather than fourteen parameters on a controller action
/// (<c>.claude/rules/backend.md</c>, "Contracts"). Every value is read by the server — what a word means, what a
/// facet offers — and a value outside what a search accepts is refused rather than quietly dropped.
/// </para>
/// <para>
/// Every parameter is named, in the lower case the route has answered since RP.1.13. Binding is case-insensitive, so
/// the names would work either way; the OpenAPI document is part of the contract, and the mobile apps cannot be
/// updated in step with the API (<c>.claude/rules/api-contract.md</c>), so the document keeps saying <c>q</c>.
/// </remarks>
public sealed record RecipeSearchViewModel
{
    /// <summary>The words to search for, typos and all.</summary>
    [FromQuery(Name = "q")]
    public string? Q { get; init; }

    /// <summary><c>relevance</c> (the default), <c>quickest</c>, <c>newest</c> or <c>top-rated</c>.</summary>
    [FromQuery(Name = "sort")]
    public string? Sort { get; init; }

    /// <summary>The previous page's <c>nextCursor</c>, or nothing for the first page.</summary>
    [FromQuery(Name = "cursor")]
    public string? Cursor { get; init; }

    /// <summary>How many recipes a page holds: 1 to 48, 24 by default.</summary>
    [FromQuery(Name = "limit")]
    public int? Limit { get; init; }

    /// <summary>An ingredient every recipe has, repeated for each (RP.1.15).</summary>
    [FromQuery(Name = "include")]
    public string[]? Include { get; init; }

    /// <summary>An ingredient no recipe has, repeated for each.</summary>
    [FromQuery(Name = "exclude")]
    public string[]? Exclude { get; init; }

    /// <summary>Total time at most this many minutes: <c>15</c>, <c>30</c>, <c>45</c> or <c>60</c> (RP.1.16).</summary>
    [FromQuery(Name = "time")]
    public string? Time { get; init; }

    /// <summary>A rating of at least this many stars: <c>4</c>, <c>3</c> or <c>2</c> (CM-03, RP.3.7).</summary>
    [FromQuery(Name = "rating")]
    public string? Rating { get; init; }

    /// <summary>A diet the recipe suits, repeated for each; every one must hold.</summary>
    [FromQuery(Name = "diet")]
    public string[]? Diet { get; init; }

    /// <summary>An allergen to leave out, repeated for each; a recipe not confirmed free of it is left out too.</summary>
    [FromQuery(Name = "without")]
    public string[]? Without { get; init; }

    /// <summary>One of Catalog's cuisine terms, by key.</summary>
    [FromQuery(Name = "cuisine")]
    public string? Cuisine { get; init; }

    /// <summary>One of Catalog's course terms, by key.</summary>
    [FromQuery(Name = "course")]
    public string? Course { get; init; }

    /// <summary>
    /// One of Catalog's main-ingredient terms, by key (RP.1.18): what the recipe is mostly made of, as a label. The
    /// ingredients it really has are <c>include</c> and <c>exclude</c>.
    /// </summary>
    [FromQuery(Name = "mainIngredient")]
    public string? MainIngredient { get; init; }

    /// <summary>One of Catalog's occasion terms, by key (RP.1.18).</summary>
    [FromQuery(Name = "occasion")]
    public string? Occasion { get; init; }

    /// <summary>One of Catalog's equipment terms, by key.</summary>
    [FromQuery(Name = "equipment")]
    public string? Equipment { get; init; }

    /// <summary><c>easy</c>, <c>medium</c> or <c>hard</c>.</summary>
    [FromQuery(Name = "difficulty")]
    public string? Difficulty { get; init; }

    /// <summary>Each facet's raw values, as the request gave them, by facet name.</summary>
    internal IReadOnlyDictionary<string, IReadOnlyList<string?>> FacetValues()
    {
        var asked = new Dictionary<string, IReadOnlyList<string?>>(StringComparer.Ordinal);

        void One(string facet, string? value)
        {
            if (value is not null)
            {
                asked[facet] = [value];
            }
        }

        void Many(string facet, string[]? values)
        {
            if (values is not null)
            {
                asked[facet] = values;
            }
        }

        One(SearchFacets.Time, Time);
        One(SearchFacets.Rating, Rating);
        Many(SearchFacets.Diet, Diet);
        Many(SearchFacets.Without, Without);
        One(SearchFacets.Cuisine, Cuisine);
        One(SearchFacets.Course, Course);
        One(SearchFacets.MainIngredient, MainIngredient);
        One(SearchFacets.Occasion, Occasion);
        One(SearchFacets.Equipment, Equipment);
        One(SearchFacets.Difficulty, Difficulty);

        return asked;
    }
}

public static class SearchErrorCodes
{
    /// <summary>A query, sort, page size, ingredient or facet value outside what a search accepts; the field says which.</summary>
    public const string QueryInvalid = "search.query.invalid";

    /// <summary>A cursor this service did not write, or one past the last page that can be shown.</summary>
    public const string CursorInvalid = "search.cursor.invalid";

    /// <summary>
    /// No hub of that kind and key (RP.1.18): a kind that is not one of the three, or a term Catalog does not hold
    /// or has retired. A retired term's hub is gone, as its facet value is (PC-132).
    /// </summary>
    public const string HubNotFound = "search.hub.not_found";

    /// <summary>The index did not answer: a 503, advised <c>later</c>. Nothing is wrong with the request.</summary>
    public const string IndexUnavailable = "search.index.unavailable";
}
