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
public sealed record RecipeSearchServiceModel(
    string Query,
    string Sort,
    IReadOnlyList<string> Include,
    IReadOnlyList<string> Exclude,
    int Total,
    bool TotalIsEstimate,
    IReadOnlyList<RecipeSearchResultServiceModel> Results,
    string? NextCursor);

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
public sealed record RecipeSearchResultServiceModel(
    Guid Id,
    string Slug,
    string Title,
    string? Summary,
    string Byline,
    bool Tested,
    int? TotalMinutes,
    string? Difficulty,
    SearchPictureServiceModel? Picture);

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

/// <summary>The orders a search can be read in. Top rated and most made arrive with ratings (RP.3.7) and made-its (RP.3.8).</summary>
public static class SearchSorts
{
    /// <summary>Best match: the index's own ranking of the words.</summary>
    public const string Relevance = "relevance";

    /// <summary>Shortest total time first; a recipe with no times goes last.</summary>
    public const string Quickest = "quickest";

    /// <summary>Most recently published first.</summary>
    public const string Newest = "newest";

    public static IReadOnlyList<string> All { get; } = [Relevance, Quickest, Newest];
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
    /// more matches than this is narrowed by its words, its ingredients (RP.1.15) or, from RP.1.16, its facets.
    /// </summary>
    public const int MaxReachable = 1000;
}

public static class SearchErrorCodes
{
    /// <summary>A query, sort, page size or ingredient outside what a search accepts; the field says which.</summary>
    public const string QueryInvalid = "search.query.invalid";

    /// <summary>A cursor this service did not write, or one past the last page that can be shown.</summary>
    public const string CursorInvalid = "search.cursor.invalid";

    /// <summary>The index did not answer: a 503, advised <c>later</c>. Nothing is wrong with the request.</summary>
    public const string IndexUnavailable = "search.index.unavailable";
}
