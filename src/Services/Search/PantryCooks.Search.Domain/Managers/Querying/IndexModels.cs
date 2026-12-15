namespace PantryCooks.Search.Domain.Managers.Querying;

/// <summary>
/// A query as the index is asked it: the words, the order, the slice of the answer, and the ingredients each recipe
/// must have or must not (RP.1.15). Engine-neutral.
/// </summary>
internal sealed record IndexQuery(string Words, string Sort, int Offset, int Limit)
{
    /// <summary>Every include and exclude, all of which a recipe must satisfy.</summary>
    public IReadOnlyList<IngredientFilter> Ingredients { get; init; } = [];

    /// <summary>Every facet a value was chosen in (RP.1.16); all of them hold at once.</summary>
    public IReadOnlyList<FacetFilter> Facets { get; init; } = [];

    /// <summary>
    /// The facets whose counts the answer carries, by name. Empty for a query asked only for its recipes — a later
    /// page of one search, whose counts the first page already said.
    /// </summary>
    public IReadOnlyList<string> CountFacets { get; init; } = [];
}

/// <summary>
/// One facet's chosen values, as the index holds them (RP.1.16): a recipe must carry one of them. Every facet filters
/// positively, so a facet is never satisfied by a document that lacks the field.
/// </summary>
/// <param name="Facet">The facet, one of <see cref="SearchFacets.All"/>.</param>
/// <param name="Field">The index field it filters on.</param>
/// <param name="Values">The values in the index's own form, each as the facet asks for it.</param>
/// <param name="All">
/// Whether a recipe must carry <b>every</b> value rather than one of them: a diet asked for and an allergen left out
/// stack, where a time band or a cuisine answers one question.
/// </param>
internal sealed record FacetFilter(string Facet, string Field, IReadOnlyList<string> Values, bool All);

/// <summary>One recipe in the index's answer, as the index gateway maps it from the engine's own shape.</summary>
internal sealed record IndexResult(
    string Id,
    string Slug,
    string Title,
    string? Summary,
    string? Byline,
    bool Tested,
    int? TotalMinutes,
    string? Difficulty,
    SearchPictureServiceModel? Picture,

    /// <summary>Its average rating, or null for a recipe nobody has rated (CM-03, RP.3.7).</summary>
    decimal? Rating = null,
    int RatingCount = 0);

/// <summary>The index's answer: the slice asked for, its estimate of the whole, and the facets' counts.</summary>
/// <param name="Hits">This page's recipes, in order.</param>
/// <param name="EstimatedTotal">How many match, as the engine counts or estimates it.</param>
/// <param name="Counts">
/// How many recipes each value of each facet would give, by facet and then by the value in the facet's own form
/// (RP.1.16): a facet with a value chosen is counted <b>without its own choice</b> and with every other filter in
/// force, so the number beside a value says what picking it would give. Empty for a query asked without counts. A
/// value the engine did not see is absent, which reads as none.
/// </param>
internal sealed record IndexAnswer(
    IReadOnlyList<IndexResult> Hits,
    int EstimatedTotal,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> Counts)
{
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> NoCounts { get; } =
        new Dictionary<string, IReadOnlyDictionary<string, int>>(StringComparer.Ordinal);
}
