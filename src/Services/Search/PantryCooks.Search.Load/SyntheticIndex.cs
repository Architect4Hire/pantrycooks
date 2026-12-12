using System.Diagnostics;
using Meilisearch;
using Microsoft.Extensions.Logging.Abstractions;
using PantryCooks.Search.Domain.Gateways;
using PantryCooks.Search.Domain.Managers.Documents;

namespace PantryCooks.Search.Load;

/// <summary>
/// Puts the synthetic library in the engine (RP.1.14): the index created and configured by Search's own gateway, the
/// synonyms set by it, then the documents in batches, as fast as the engine will take them.
/// </summary>
/// <remarks>
/// Building deletes the engine's <c>recipes</c> index first, so the caller makes sure the engine is a throwaway one
/// (Program.cs). Reusing what is there is only ever asked for (<c>--reuse</c>), never assumed from a document count, and
/// even then the settings and the synonyms are applied again.
/// </remarks>
internal sealed class SyntheticIndex(MeilisearchClient client, SyntheticCorpus corpus, TextWriter log)
{
    private const int Batch = 10_000;

    /// <summary>
    /// How long the engine has to index the library: within the CI job's own 150 minutes, so a slow index ends in a
    /// report that says so rather than in a cancelled job.
    /// </summary>
    public static readonly TimeSpan IndexingTimeout = TimeSpan.FromMinutes(100);

    public async Task<TimeSpan> EnsureAsync(int recipes, bool reuse, CancellationToken cancellationToken)
    {
        var gateway = new MeilisearchIndexGateway(client, NullLogger<MeilisearchIndexGateway>.Instance);
        var started = Stopwatch.GetTimestamp();

        if (reuse)
        {
            var held = await gateway.DocumentCountAsync(cancellationToken);
            if (held != recipes)
            {
                throw new InvalidOperationException($"--reuse was asked for, but the engine holds {held:N0} recipes, not {recipes:N0}.");
            }

            // A library built by an older version has documents of an older shape, which settings cannot change.
            var sample = await client.Index(SearchIndexSchema.RecipesIndex)
                .GetDocumentsAsync<System.Text.Json.JsonElement>(new Meilisearch.QueryParameters.DocumentsQuery { Limit = 1 }, cancellationToken);
            if (sample.Results.FirstOrDefault() is var first && !first.TryGetProperty("ingredientPhrases", out _))
            {
                throw new InvalidOperationException(
                    $"--reuse was asked for, but the engine's library was built before version {SyntheticCorpus.Version}: build it again.");
            }

            await log.WriteLineAsync($"Reusing the {recipes:N0}-recipe library the engine holds; its settings and synonyms applied again.");
            await gateway.EnsureIndexAsync(cancellationToken);
            await gateway.ReplaceSynonymsAsync(corpus.Synonyms(), cancellationToken);
            return TimeSpan.Zero;
        }

        await log.WriteLineAsync($"Building the {recipes:N0}-recipe library from seed {SyntheticCorpus.Seed}.");
        var deleted = await client.DeleteIndexAsync(SearchIndexSchema.RecipesIndex, cancellationToken);
        await client.WaitForTaskAsync(deleted.TaskUid, cancellationToken: cancellationToken);

        // Settings and synonyms first, as the Worker's bootstrap does, so the documents are indexed once.
        await gateway.EnsureIndexAsync(cancellationToken);
        await gateway.ReplaceSynonymsAsync(corpus.Synonyms(), cancellationToken);

        var index = client.Index(SearchIndexSchema.RecipesIndex);
        var tasks = new List<int>();
        for (var from = 0; from < recipes; from += Batch)
        {
            var documents = corpus.Recipes(from, Math.Min(Batch, recipes - from)).ToList();
            tasks.Add((await index.AddDocumentsAsync(documents, SearchIndexSchema.PrimaryKey, cancellationToken)).TaskUid);
            if (tasks.Count % 10 == 0)
            {
                await log.WriteLineAsync($"  sent {from + documents.Count:N0}");
            }
        }

        // The engine applies them in order; the last one done is all of them done, and each is checked.
        await log.WriteLineAsync("  waiting for the engine to index them");
        foreach (var task in tasks)
        {
            var left = IndexingTimeout - Stopwatch.GetElapsedTime(started);
            var done = await client.WaitForTaskAsync(task, Math.Max(left.TotalMilliseconds, 1), 500, cancellationToken);
            if (done.Status != TaskInfoStatus.Succeeded)
            {
                throw new InvalidOperationException($"The engine did not index a batch: {done.Error?.GetValueOrDefault("code") ?? done.Status.ToString()}.");
            }
        }

        var count = await gateway.DocumentCountAsync(cancellationToken);
        if (count != recipes)
        {
            throw new InvalidOperationException($"The engine holds {count:N0} recipes, not {recipes:N0}.");
        }

        return Stopwatch.GetElapsedTime(started);
    }
}
