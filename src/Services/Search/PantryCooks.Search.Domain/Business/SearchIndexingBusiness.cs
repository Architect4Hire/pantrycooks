using PantryCooks.Search.Domain.Data;
using PantryCooks.Search.Domain.Managers.Documents;

namespace PantryCooks.Search.Domain.Business;

/// <summary>
/// The Worker's half (RP.1.13): writing Search's copies into the engine. Every operation is idempotent — the same copy
/// builds the same document and the same synonyms — so a redelivered command, or a rebuild, is harmless.
/// </summary>
internal interface ISearchIndexingBusiness
{
    /// <summary>Indexes the recipes as Search's copy now holds them; answers how many documents were written.</summary>
    Task<int> IndexRecipesAsync(IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken);

    /// <summary>Replaces the index's synonyms with the copy's; answers how many words have synonyms.</summary>
    Task<int> SyncSynonymsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Creates the index and applies its settings, writes the synonyms, and rebuilds the documents from the copy when
    /// the index holds none while the copy holds some — an engine whose data was lost. Answers how many were rebuilt.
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

        // A recipe the copy does not hold is not indexed: there is nothing to say about it. Taking a recipe out of the
        // index arrives with RecipeHidden, when a recipe can leave the public (RP.3.2).
        var sources = await search.DocumentSourcesAsync(recipeIds, cancellationToken).ConfigureAwait(false);
        var documents = sources.Select(SearchDocuments.Build).ToList();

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

        if (await search.IndexDocumentCountAsync(cancellationToken).ConfigureAwait(false) > 0)
        {
            return 0;
        }

        var rebuilt = 0;
        Guid? after = null;
        while (true)
        {
            var ids = await search.RecipeIdsAfterAsync(after, RebuildBatch, cancellationToken).ConfigureAwait(false);
            if (ids.Count == 0)
            {
                return rebuilt;
            }

            rebuilt += await IndexRecipesAsync(ids, cancellationToken).ConfigureAwait(false);
            after = ids[^1];
        }
    }
}
