using System.Text.Json.Serialization;

namespace PantryCooks.Search.Domain.Managers.Documents;

/// <summary>
/// One recipe as the engine holds it (RP.1.13, PC-177): the words a search matches, in the order they weigh, and what a
/// card draws. Built from Search's copy and nothing else, so the index can always be built again from it.
/// </summary>
/// <remarks>
/// The fields a search matches are <see cref="SearchIndexSchema.Searchable"/>, title first. The ingredient ids and the
/// lines' phrases are what a search's ingredients filter on (RP.1.15, <see cref="SearchIndexSchema.Filterable"/>); the
/// term keys, the time bands, the diets, the allergens a recipe is free of and the difficulty are what its facets
/// filter and count on (RP.1.16).
/// </remarks>
internal sealed record IndexedRecipe(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("slug")] string Slug,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("summary")] string? Summary,
    [property: JsonPropertyName("ingredients")] IReadOnlyList<string> Ingredients,
    [property: JsonPropertyName("tags")] IReadOnlyList<string> Tags,
    [property: JsonPropertyName("byline")] string Byline,
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("ingredientIds")] IReadOnlyList<string> IngredientIds,
    [property: JsonPropertyName("ingredientPhrases")] IReadOnlyList<string> IngredientPhrases,
    [property: JsonPropertyName("termKeys")] IReadOnlyList<string> TermKeys,
    [property: JsonPropertyName("timeBands")] IReadOnlyList<string> TimeBands,
    [property: JsonPropertyName("diets")] IReadOnlyList<string> Diets,
    [property: JsonPropertyName("freeOf")] IReadOnlyList<string> FreeOf,
    [property: JsonPropertyName("totalMinutes")] int? TotalMinutes,
    [property: JsonPropertyName("difficulty")] string? Difficulty,
    [property: JsonPropertyName("tested")] bool Tested,
    [property: JsonPropertyName("publishedAt")] long PublishedAt,
    [property: JsonPropertyName("picture")] IndexedPicture? Picture,

    // The rating as Community worked it out (CM-03, RP.3.7): 0 for a recipe nobody has rated, which is what the
    // engine sorts last and what a card draws no stars for. The bands are what the rating facet filters and counts
    // on, as the time bands are.
    [property: JsonPropertyName("rating")] double Rating = 0,
    [property: JsonPropertyName("ratingCount")] int RatingCount = 0,
    [property: JsonPropertyName("ratingBands")] IReadOnlyList<string>? RatingBands = null);

/// <summary>A card's picture as the index holds it: already in the shape the search answer returns.</summary>
internal sealed record IndexedPicture(
    [property: JsonPropertyName("assetId")] Guid AssetId,
    [property: JsonPropertyName("width")] int Width,
    [property: JsonPropertyName("height")] int Height,
    [property: JsonPropertyName("altText")] string? AltText,
    [property: JsonPropertyName("sources")] IReadOnlyList<IndexedPictureSource> Sources);

internal sealed record IndexedPictureSource(
    [property: JsonPropertyName("format")] string Format,
    [property: JsonPropertyName("mediaType")] string MediaType,
    [property: JsonPropertyName("srcset")] string Srcset,
    [property: JsonPropertyName("renditions")] IReadOnlyList<IndexedRendition> Renditions);

internal sealed record IndexedRendition(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("width")] int Width,
    [property: JsonPropertyName("height")] int Height);

/// <summary>The index's name and settings (PC-177): applied by the Worker when it starts, idempotently.</summary>
internal static class SearchIndexSchema
{
    /// <summary>The engine's index of published recipes.</summary>
    public const string RecipesIndex = "recipes";

    public const string PrimaryKey = "id";

    /// <summary>
    /// What a search matches, heaviest first: a word in the title outranks one in an ingredient, which outranks a tag,
    /// the byline and the summary.
    /// </summary>
    public static IReadOnlyList<string> Searchable { get; } = ["title", "ingredients", "tags", "byline", "summary"];

    /// <summary>What a search can be ordered by: Quickest, Newest and Top rated.</summary>
    public static IReadOnlyList<string> Sortable { get; } = ["totalMinutes", "publishedAt", "rating", "ratingCount"];

    /// <summary>
    /// What a search filters on: the ingredients its lines' trusted parses name, and every run of up to four words in
    /// its lines (RP.1.15); and the facets' own fields (RP.1.16) — the taxonomy terms as <c>facet:key</c>, the time
    /// bands, the diets it suits, the allergens it is confirmed free of, and the difficulty. None is searchable: a
    /// word in the query still matches the lines' text and the terms' names the ordinary way.
    /// </summary>
    public static IReadOnlyList<string> Filterable { get; } =
        ["ingredientIds", "ingredientPhrases", "termKeys", "timeBands", "diets", "freeOf", "difficulty", "ratingBands"];

    /// <summary>
    /// How many values of one field the engine counts (RP.1.16). The engine's default is 100, and the starter taxonomy
    /// alone has 112 terms in one field, so a cuisine's count could be left out of the answer for want of room. The
    /// engine's own ceiling is 1,000; the counts are a few hundred integers, which costs nothing to carry.
    /// </summary>
    public const int MaxValuesPerFacet = 1000;

    /// <summary>
    /// The shape of the document, raised whenever a field the engine filters or sorts on is added or built another
    /// way. The Worker rebuilds every document from the copy once for a new one (<c>BackfillProgress.IndexRebuild</c>),
    /// because a document written before it lacks the field and no event would ever write it again.
    /// </summary>
    /// <remarks>
    /// 1: RP.1.13. 2: RP.1.15's ingredient phrases. 3: RP.1.16's facet fields. 4: RP.3.7's rating, its count and its
    /// bands — a document written before them carries none, and no rating message would ever write one for a recipe
    /// whose figures have not moved since, so every document is built again from the copy.
    /// </remarks>
    public const int DocumentVersion = 4;

    /// <summary>What a card is drawn from; the matching-only fields are left in the index and out of the answer.</summary>
    public static IReadOnlyList<string> Retrieved { get; } =
        ["id", "slug", "title", "summary", "byline", "tested", "totalMinutes", "difficulty", "picture", "rating", "ratingCount"];
}
