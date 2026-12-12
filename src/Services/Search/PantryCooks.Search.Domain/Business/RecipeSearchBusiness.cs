using System.Globalization;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Search.Domain.Data;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Domain.Business;

/// <summary>
/// A recipe search (RP.1.13, SR-01): which words, in which order, which slice, which ingredients in and out (RP.1.15,
/// SR-02) — and the answer in the shape a card is drawn from. The matching itself, typos and synonyms included, is
/// the index's; what an ingredient's name means is Catalog's words (<see cref="IngredientTokens"/>).
/// </summary>
internal interface IRecipeSearchBusiness
{
    Task<OperationResult<RecipeSearchServiceModel>> SearchAsync(
        string? query,
        string? sort,
        string? cursor,
        int? limit,
        IReadOnlyList<string?>? include,
        IReadOnlyList<string?>? exclude,
        CancellationToken cancellationToken);
}

internal sealed class RecipeSearchBusiness(ISearchDataLayer search) : IRecipeSearchBusiness
{
    public async Task<OperationResult<RecipeSearchServiceModel>> SearchAsync(
        string? query,
        string? sort,
        string? cursor,
        int? limit,
        IReadOnlyList<string?>? include,
        IReadOnlyList<string?>? exclude,
        CancellationToken cancellationToken)
    {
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

        var answer = await search.SearchAsync(
            new IndexQuery(words, order, offset, take) { Ingredients = IngredientTokens.Resolve(tokens, matches) },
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
            nextCursor);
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
                hit.Picture)
            : null;

    private static OperationError Invalid(string field, string advice) =>
        OperationError.ForField(SearchErrorCodes.QueryInvalid, "That is not a search this page can run.", field, advice);
}
