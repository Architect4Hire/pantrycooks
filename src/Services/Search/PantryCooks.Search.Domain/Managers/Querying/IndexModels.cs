namespace PantryCooks.Search.Domain.Managers.Querying;

/// <summary>
/// A query as the index is asked it: the words, the order, the slice of the answer, and the ingredients each recipe
/// must have or must not (RP.1.15). Engine-neutral.
/// </summary>
internal sealed record IndexQuery(string Words, string Sort, int Offset, int Limit)
{
    /// <summary>Every include and exclude, all of which a recipe must satisfy.</summary>
    public IReadOnlyList<IngredientFilter> Ingredients { get; init; } = [];
}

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
    SearchPictureServiceModel? Picture);

/// <summary>The index's answer: the slice asked for and its estimate of the whole.</summary>
internal sealed record IndexAnswer(IReadOnlyList<IndexResult> Hits, int EstimatedTotal);
