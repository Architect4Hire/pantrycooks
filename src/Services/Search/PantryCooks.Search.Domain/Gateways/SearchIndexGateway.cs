using System.Text.Json.Serialization;
using Meilisearch;
using Microsoft.Extensions.Logging;
using PantryCooks.Search.Domain.Managers.Documents;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Domain.Gateways;

/// <summary>
/// One recipe as the engine answers it: the retrieved fields only (<see cref="SearchIndexSchema.Retrieved"/>), in its
/// JSON names. Mapped to <see cref="IndexResult"/> here and never seen beyond this file (<c>.claude/rules/external.md</c>).
/// </summary>
internal sealed record IndexHit(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("slug")] string Slug,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("summary")] string? Summary,
    [property: JsonPropertyName("byline")] string? Byline,
    [property: JsonPropertyName("tested")] bool Tested,
    [property: JsonPropertyName("totalMinutes")] int? TotalMinutes,
    [property: JsonPropertyName("difficulty")] string? Difficulty,
    [property: JsonPropertyName("picture")] IndexedPicture? Picture)
{
    public IndexResult ToResult() => new(
        Id,
        Slug,
        Title,
        Summary,
        Byline,
        Tested,
        TotalMinutes,
        Difficulty,
        Picture is { } picture
            ? new SearchPictureServiceModel(
                picture.AssetId,
                picture.Width,
                picture.Height,
                picture.AltText,
                [.. (picture.Sources ?? []).Select(source => new SearchPictureSourceServiceModel(
                    source.Format,
                    source.MediaType,
                    source.Srcset,
                    [.. (source.Renditions ?? []).Select(rendition => new SearchRenditionServiceModel(rendition.Url, rendition.Width, rendition.Height))]))])
            : null);
}

/// <summary>
/// The search engine (RP.1.13, PC-176): Meilisearch, behind an interface PantryCooks owns, so no engine type leaves
/// this file (<c>.claude/rules/external.md</c>) and a change of engine is a change here and in the Worker's settings.
/// </summary>
internal interface ISearchIndexGateway
{
    /// <summary>Creates the index if it is missing and applies its settings. Idempotent.</summary>
    Task EnsureIndexAsync(CancellationToken cancellationToken);

    /// <summary>Writes the documents, replacing any with the same id, and waits until the engine has applied them.</summary>
    Task UpsertAsync(IReadOnlyList<IndexedRecipe> documents, CancellationToken cancellationToken);

    /// <summary>Replaces every synonym the index holds, and waits until the engine has applied them.</summary>
    Task ReplaceSynonymsAsync(Dictionary<string, IEnumerable<string>> synonyms, CancellationToken cancellationToken);

    /// <summary>How many documents the index holds, or 0 when it does not exist yet.</summary>
    Task<int> DocumentCountAsync(CancellationToken cancellationToken);

    /// <summary>The index's answer, or null when it did not answer within the query's budget.</summary>
    Task<IndexAnswer?> SearchAsync(IndexQuery query, CancellationToken cancellationToken);
}

internal sealed partial class MeilisearchIndexGateway(MeilisearchClient client, ILogger<MeilisearchIndexGateway> logger)
    : ISearchIndexGateway
{
    /// <summary>
    /// The longest a query waits for the engine. The budget is 300 ms at p95 (NF-03, RP.1.14); this is the ceiling past
    /// which a page says the search could not be done rather than keep a visitor waiting.
    /// </summary>
    private static readonly TimeSpan QueryCeiling = TimeSpan.FromSeconds(2);

    /// <summary>How long a write waits for the engine to apply it before the command is retried.</summary>
    private const double TaskTimeoutMs = 60_000;

    private const int TaskPollMs = 50;

    private Meilisearch.Index Recipes => client.Index(SearchIndexSchema.RecipesIndex);

    public async Task EnsureIndexAsync(CancellationToken cancellationToken)
    {
        var created = await client.CreateIndexAsync(SearchIndexSchema.RecipesIndex, SearchIndexSchema.PrimaryKey, cancellationToken)
            .ConfigureAwait(false);

        // Already there is the ordinary case on every start after the first; the task fails with that and nothing else.
        var outcome = await client.WaitForTaskAsync(created.TaskUid, TaskTimeoutMs, TaskPollMs, cancellationToken).ConfigureAwait(false);
        if (outcome.Status == TaskInfoStatus.Failed
            && outcome.Error?.GetValueOrDefault("code") is not "index_already_exists")
        {
            throw new InvalidOperationException($"The search index could not be created: {outcome.Error?.GetValueOrDefault("code")}.");
        }

        // One setting at a time rather than the whole Settings document, which would reset the synonyms it leaves null.
        await WaitAsync(Recipes.UpdateSearchableAttributesAsync(SearchIndexSchema.Searchable, cancellationToken), cancellationToken).ConfigureAwait(false);
        await WaitAsync(Recipes.UpdateSortableAttributesAsync(SearchIndexSchema.Sortable, cancellationToken), cancellationToken).ConfigureAwait(false);
        await WaitAsync(Recipes.UpdateFilterableAttributesAsync(SearchIndexSchema.Filterable, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    public Task UpsertAsync(IReadOnlyList<IndexedRecipe> documents, CancellationToken cancellationToken) =>
        documents.Count == 0
            ? Task.CompletedTask
            : WaitAsync(Recipes.AddDocumentsAsync(documents, SearchIndexSchema.PrimaryKey, cancellationToken), cancellationToken);

    public Task ReplaceSynonymsAsync(Dictionary<string, IEnumerable<string>> synonyms, CancellationToken cancellationToken) =>
        WaitAsync(Recipes.UpdateSynonymsAsync(synonyms, cancellationToken), cancellationToken);

    public async Task<int> DocumentCountAsync(CancellationToken cancellationToken)
    {
        try
        {
            return (await Recipes.GetStatsAsync(cancellationToken).ConfigureAwait(false)).NumberOfDocuments;
        }
        catch (MeilisearchApiError error) when (error.Code == "index_not_found")
        {
            return 0;
        }
    }

    public async Task<IndexAnswer?> SearchAsync(IndexQuery query, CancellationToken cancellationToken)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(QueryCeiling);

        try
        {
            var answer = await Recipes.SearchAsync<IndexHit>(
                query.Words,
                new SearchQuery
                {
                    Offset = query.Offset,
                    Limit = query.Limit,
                    Sort = SortFor(query.Sort),
                    Filter = FilterFor(query.Ingredients),
                    AttributesToRetrieve = SearchIndexSchema.Retrieved,
                },
                budget.Token).ConfigureAwait(false);

            var total = answer is SearchResult<IndexHit> estimated ? estimated.EstimatedTotalHits : answer.Hits.Count;
            return new IndexAnswer([.. answer.Hits.Select(hit => hit.ToResult())], total);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogUnanswered(logger, "timed out");
            return null;
        }
#pragma warning disable CA1031 // Any failure of the engine is the same answer to a visitor: the search could not be done.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogUnanswered(logger, exception.GetType().Name);
            return null;
        }
    }

    /// <summary>The engine's sort for one of <see cref="SearchSorts"/>; the load test asks the engine the same way.</summary>
    internal static IEnumerable<string>? SortFor(string sort) => sort switch
    {
        SearchSorts.Quickest => ["totalMinutes:asc"],
        SearchSorts.Newest => ["publishedAt:desc"],
        _ => null,
    };

    /// <summary>
    /// The engine's filter for a search's ingredients (RP.1.15), or null for none: each include a recipe must satisfy,
    /// each exclude one it must not, all together. A recipe satisfies one when a line's trusted parse names one of its
    /// ids or a line says one of its phrases. Only documents that carry the phrases are read (see the end).
    /// </summary>
    internal static string? FilterFor(IReadOnlyList<IngredientFilter> ingredients)
    {
        var clauses = ingredients
            .Select(filter =>
            {
                var sides = new List<string>(2);
                if (filter.IngredientIds.Count > 0)
                {
                    sides.Add($"ingredientIds IN [{Quoted(filter.IngredientIds)}]");
                }

                if (filter.Phrases.Count > 0)
                {
                    sides.Add($"ingredientPhrases IN [{Quoted(filter.Phrases)}]");
                }

                var either = string.Join(" OR ", sides);
                return sides.Count == 0 ? null : filter.Exclude ? $"NOT ({either})" : $"({either})";
            })
            .OfType<string>()
            .ToList();

        // A document written before the phrases existed (DocumentVersion 1) has neither field and so satisfies every
        // exclude: while the Worker rebuilds the index, a mushroom recipe would answer "no mushrooms". A search that names
        // ingredients therefore reads only documents of this shape — fewer answers during a rebuild, never a wrong one.
        return clauses.Count == 0 ? null : string.Join(" AND ", ["ingredientPhrases EXISTS", .. clauses]);
    }

    /// <summary>
    /// Each value in double quotes, its own quotes and backslashes escaped: the engine's filter grammar. A phrase is in
    /// matching form and an id a GUID, so neither carries one; escaped all the same, since the grammar is the engine's.
    /// </summary>
    private static string Quoted(IEnumerable<string> values) =>
        string.Join(", ", values.Select(value => "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal) + "\""));

    private async Task WaitAsync(Task<TaskInfo> enqueued, CancellationToken cancellationToken)
    {
        var task = await enqueued.ConfigureAwait(false);
        var outcome = await client.WaitForTaskAsync(task.TaskUid, TaskTimeoutMs, TaskPollMs, cancellationToken).ConfigureAwait(false);
        if (outcome.Status != TaskInfoStatus.Succeeded)
        {
            // Thrown so the command is retried; the engine's error code says why, its message never leaves the log.
            throw new InvalidOperationException(
                $"The search engine did not apply a {outcome.Type} task: {outcome.Error?.GetValueOrDefault("code") ?? outcome.Status.ToString()}.");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The search index did not answer a query ({Reason}).")]
    private static partial void LogUnanswered(ILogger logger, string reason);
}
