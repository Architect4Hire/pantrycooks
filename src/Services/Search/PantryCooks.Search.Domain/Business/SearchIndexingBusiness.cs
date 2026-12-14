using PantryCooks.Search.Domain.Data;
using PantryCooks.Search.Domain.Managers.Documents;

namespace PantryCooks.Search.Domain.Business;

/// <summary>
/// The Worker's half (RP.1.13): writing Search's copies into the engine. Every operation is idempotent — the same copy
/// builds the same document and the same synonyms — so a redelivered command, or a rebuild, is harmless.
/// </summary>
internal interface ISearchIndexingBusiness
{
    /// <summary>
    /// Writes the index for the recipes as Search's copy now holds them: a document for each the copy holds, and a
    /// deletion for each it does not, which is how a recipe that has left the public leaves the index (RP.3.2).
    /// Answers how many documents were written.
    /// </summary>
    Task<int> IndexRecipesAsync(IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken);

    /// <summary>Replaces the index's synonyms with the copy's; answers how many words have synonyms.</summary>
    Task<int> SyncSynonymsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Creates the index and applies its settings, writes the synonyms, and rebuilds the documents from the copy when
    /// the index holds none while the copy holds some — an engine whose data was lost — or when the document's shape
    /// has moved since the last rebuild finished (<see cref="SearchIndexSchema.DocumentVersion"/>, RP.1.15). Answers how
    /// many were rebuilt.
    /// </summary>
    Task<int> BootstrapAsync(CancellationToken cancellationToken);
}

internal sealed class SearchIndexingBusiness(ISearchDataLayer search) : ISearchIndexingBusiness
{
    /// <summary>How many documents one rebuild write carries.</summary>
    public const int RebuildBatch = 500;

    public async Task<int> IndexRecipesAsync(IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken)
    {
        if (recipeIds.Count == 0)
        {
            return 0;
        }

        var sources = await search.DocumentSourcesAsync(recipeIds, cancellationToken).ConfigureAwait(false);
        var documents = sources.Select(SearchDocuments.Build).ToList();

        // A recipe the copy no longer holds has left the public (RP.3.2): its document is deleted rather than
        // written, so a hidden recipe leaves the search, the hubs and the home feed. The command says only which
        // recipes to write; what the copy holds decides which way each goes, which is what makes a redelivery
        // harmless either way.
        var gone = recipeIds
            .Where(id => !sources.Any(source => source.Recipe.RecipeId == id))
            .ToList();

        await search.DeleteFromIndexAsync(gone, cancellationToken).ConfigureAwait(false);
        await search.IndexAsync(documents, cancellationToken).ConfigureAwait(false);
        return documents.Count;
    }

    public async Task<int> SyncSynonymsAsync(CancellationToken cancellationToken)
    {
        var synonyms = SynonymSets.Build(await search.IngredientWordsAsync(cancellationToken).ConfigureAwait(false));
        await search.ReplaceSynonymsAsync(synonyms, cancellationToken).ConfigureAwait(false);
        return synonyms.Count;
    }

    public async Task<int> BootstrapAsync(CancellationToken cancellationToken)
    {
        await search.EnsureIndexAsync(cancellationToken).ConfigureAwait(false);
        await SyncSynonymsAsync(cancellationToken).ConfigureAwait(false);

        const int version = SearchIndexSchema.DocumentVersion;
        Guid? after;
        if (await search.IndexDocumentCountAsync(cancellationToken).ConfigureAwait(false) == 0)
        {
            // An empty engine: everything, from the start, whatever a rebuild recorded before the data was lost.
            after = null;
        }
        else if (await search.IndexRebuildAsync(version, cancellationToken).ConfigureAwait(false) is { } progress)
        {
            if (progress.CompletedAt is not null)
            {
                return 0;
            }

            // A rebuild that stopped part-way resumes after the last batch it recorded.
            after = progress.ResumeAfter;
        }
        else
        {
            after = null;
        }

        var rebuilt = 0;
        while (true)
        {
            var ids = await search.RecipeIdsAfterAsync(after, RebuildBatch, cancellationToken).ConfigureAwait(false);
            if (ids.Count == 0)
            {
                // Recorded only now: a document written while this ran was built by this version's builder too, so
                // every document is this version's once the last batch is in.
                await search.RecordIndexRebuildAsync(version, after, completed: true, cancellationToken).ConfigureAwait(false);
                return rebuilt;
            }

            rebuilt += await IndexRecipesAsync(ids, cancellationToken).ConfigureAwait(false);
            after = ids[^1];
            await search.RecordIndexRebuildAsync(version, after, completed: false, cancellationToken).ConfigureAwait(false);
        }
    }
}
