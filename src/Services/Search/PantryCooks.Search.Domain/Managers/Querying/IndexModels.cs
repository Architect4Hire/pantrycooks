namespace PantryCooks.Search.Domain.Managers.Querying;

/// <summary>A query as the index is asked it: the words, the order, and the slice of the answer. Engine-neutral.</summary>
internal sealed record IndexQuery(string Words, string Sort, int Offset, int Limit);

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
