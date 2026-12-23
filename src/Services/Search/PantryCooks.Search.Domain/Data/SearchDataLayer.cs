using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Search.Contracts;
using PantryCooks.Search.Domain.Gateways;
using PantryCooks.Search.Domain.Managers.Documents;
using PantryCooks.Search.Domain.Managers.Home;
using PantryCooks.Search.Domain.Managers.Hubs;
using PantryCooks.Search.Domain.Managers.Projection;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Domain.Data;

internal interface ISearchDataLayer
{
    /// <summary>
    /// Writes each newer copy and, in the same transaction, the command to index the recipes that changed (PC-177).
    /// Answers how many changed.
    /// </summary>
    Task<int> ApplyRecipesAsync(IReadOnlyList<RecipeUpdate> updates, CancellationToken cancellationToken);

    /// <summary>
    /// One page of the recipe backfill (PC-179): its copies, their indexing command and how far the fill has read, in one
    /// transaction, so a fill that stops part-way resumes after the last page it committed.
    /// </summary>
    Task<int> ApplyBackfillPageAsync(
        IReadOnlyList<RecipeUpdate> updates, Guid? resumeAfter, bool completed, CancellationToken cancellationToken);

    Task<BackfillProgress?> RecipesBackfillAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the recipe's copy, writes the tombstone that keeps it out, and, in the same transaction, the command
    /// to write the index again — which is what takes the document out of the engine (RP.3.2). Answers whether it
    /// wrote.
    /// </summary>
    Task<bool> RemoveRecipeAsync(RecipeRemoval removal, CancellationToken cancellationToken);

    /// <summary>
    /// Writes one recipe's rating figures and, in the same transaction, the command to write its document again
    /// (CM-03, RP.3.7) — a card draws the stars, so a rating that moved and a document that did not would disagree.
    /// </summary>
    Task<bool> ApplyRatingAsync(RatingUpdate update, CancellationToken cancellationToken);

    /// <summary>Writes each newer ingredient and, when any word changed, the command to replace the synonyms (PC-180).</summary>
    Task<int> ApplyIngredientsAsync(IReadOnlyList<IngredientUpdate> updates, CancellationToken cancellationToken);

    /// <summary>Writes each newer term and, for one whose name or state changed, the command to index again every recipe naming it.</summary>
    Task<int> ApplyTermsAsync(IReadOnlyList<TermUpdate> updates, CancellationToken cancellationToken);

    Task<int> RecipeCountAsync(CancellationToken cancellationToken);

    Task<List<Guid>> RecipeIdsAfterAsync(Guid? after, int take, CancellationToken cancellationToken);

    Task<List<DocumentSource>> DocumentSourcesAsync(IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken);

    Task<List<IngredientWords>> IngredientWordsAsync(CancellationToken cancellationToken);

    Task<(IReadOnlyList<RecipeUpdate> Recipes, Guid? NextAfter)> PublishedRecipesPageAsync(Guid? after, CancellationToken cancellationToken);

    Task<(IReadOnlyList<IngredientUpdate> Ingredients, string? NextAfter)> CatalogIngredientsPageAsync(string? afterKey, CancellationToken cancellationToken);

    Task<IReadOnlyList<TermUpdate>> CatalogTermsAsync(CancellationToken cancellationToken);

    Task EnsureIndexAsync(CancellationToken cancellationToken);

    Task<int> IndexDocumentCountAsync(CancellationToken cancellationToken);

    Task IndexAsync(IReadOnlyList<IndexedRecipe> documents, CancellationToken cancellationToken);

    /// <summary>Takes the recipes' documents out of the index. Idempotent: deleting one that is not there is no error.</summary>
    Task DeleteFromIndexAsync(IReadOnlyList<Guid> recipeIds, CancellationToken cancellationToken);

    Task ReplaceSynonymsAsync(Dictionary<string, IEnumerable<string>> synonyms, CancellationToken cancellationToken);

    Task<IndexAnswer?> SearchAsync(IndexQuery query, CancellationToken cancellationToken);

    /// <summary>The active ingredients holding any of <paramref name="words"/> (RP.1.15).</summary>
    Task<List<IngredientMatch>> IngredientsNamedAsync(IReadOnlyCollection<string> words, CancellationToken cancellationToken);

    /// <summary>How far the index's rebuild for one document version has gone (RP.1.15), or null before it starts.</summary>
    Task<BackfillProgress?> IndexRebuildAsync(int documentVersion, CancellationToken cancellationToken);

    /// <summary>Records how far that rebuild has gone, after the documents up to <paramref name="resumeAfter"/> were written.</summary>
    Task RecordIndexRebuildAsync(int documentVersion, Guid? resumeAfter, bool completed, CancellationToken cancellationToken);

    /// <summary>
    /// The active terms of each facet, which are the values the taxonomy facets offer (RP.1.16): from the hold when it
    /// is fresh, and from the copy when it is not (PC-199).
    /// </summary>
    Task<IReadOnlyList<TaxonomyFacetValue>> ActiveTermsAsync(
        IReadOnlyCollection<string> facets, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces Search's copy of the view leaderboard with a snapshot of Recipes' (RP.1.17, PC-202), in one
    /// transaction; answers whether it was newer than what the copy held.
    /// </summary>
    Task<bool> ApplyViewRankingAsync(ViewRankingUpdate update, CancellationToken cancellationToken);

    /// <summary>
    /// One pass of the trending row (RP.1.17, PC-203): the leaderboard's recipes that Search's copy holds, scored and
    /// written in their order, in one transaction. How many recipes the row holds.
    /// </summary>
    Task<int> RankTrendingAsync(int take, CancellationToken cancellationToken);

    /// <summary>The trending row in its order, and when its pass ran.</summary>
    Task<(List<Guid> RecipeIds, DateTimeOffset? AsOf)> TrendingRowAsync(int take, CancellationToken cancellationToken);

    /// <summary>The published recipes carrying one of Catalog's active terms, in the seasonal row's order.</summary>
    Task<List<Guid>> RecipesWithTermAsync(string facet, string key, int take, CancellationToken cancellationToken);

    /// <summary>The tested recipes, then the editors' own, most recently published first.</summary>
    Task<List<Guid>> EditorialRecipesAsync(int take, CancellationToken cancellationToken);

    /// <summary>
    /// Every hub's figures (RP.1.18): from the hold when it is fresh, and from one grouped read of the copy when it
    /// is not (PC-212).
    /// </summary>
    Task<IReadOnlyList<HubCount>> HubCountsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Where the hub of a merged term's key now is, or null when no term of that key was merged (AD-04, RP.4.5). Not
    /// held, unlike the figures: it is read only for an address that answered no hub, which is rare and must be
    /// right the moment an editor has merged.
    /// </summary>
    Task<MergedTermRecord?> MergedTermAsync(string facet, string key, CancellationToken cancellationToken);
}

internal sealed class SearchDataLayer(
    ISearchProjectionRepository projection,
    ISearchIndexGateway index,
    IRecipesPublicationGateway recipes,
    ICatalogReferenceGateway catalog,
    SearchDbContext context,
    IOutbox outbox,
    IClock clock,
    TaxonomyFacetValues taxonomyValues,
    HubCounts hubCounts,
    IOptions<HubOptions> hubs) : ISearchDataLayer
{
    /// <summary>How many recipes one index command names: enough to batch, small enough to retry cheaply.</summary>
    public const int RecipesPerCommand = 200;

    public Task<int> ApplyRecipesAsync(IReadOnlyList<RecipeUpdate> updates, CancellationToken cancellationToken) =>
        InTransactionAsync(async ct =>
        {
            var changed = new List<Guid>();
            foreach (var update in updates)
            {
                if (await projection.UpsertRecipeAsync(update, clock.UtcNow, ct).ConfigureAwait(false))
                {
                    changed.Add(update.RecipeId);
                }
            }

            await EnqueueIndexingAsync(changed, ct).ConfigureAwait(false);
            return changed.Count;
        }, cancellationToken);

    public Task<int> ApplyBackfillPageAsync(
        IReadOnlyList<RecipeUpdate> updates, Guid? resumeAfter, bool completed, CancellationToken cancellationToken) =>
        InTransactionAsync(async ct =>
        {
            var written = await ApplyRecipesAsync(updates, ct).ConfigureAwait(false);
            await projection.RecordBackfillAsync(
                    BackfillProgress.RecipesFill(ProjectionShape.CopyVersion), resumeAfter, completed, clock.UtcNow, ct)
                .ConfigureAwait(false);
            return written;
        }, cancellationToken);

    public Task<BackfillProgress?> RecipesBackfillAsync(CancellationToken cancellationToken) =>
        projection.BackfillProgressAsync(BackfillProgress.RecipesFill(ProjectionShape.CopyVersion), cancellationToken);

    public async Task<bool> RemoveRecipeAsync(RecipeRemoval removal, CancellationToken cancellationToken) =>
        await InTransactionAsync(async ct =>
        {
            if (!await projection.RemoveRecipeAsync(removal, ct).ConfigureAwait(false))
            {
                return 0;
            }

            // The same command as an indexing: the Worker writes the index from Search's copy, and a recipe the copy
            // no longer holds is deleted from the engine rather than written to it.
            await EnqueueIndexingAsync([removal.RecipeId], ct).ConfigureAwait(false);
            return 1;
        }, cancellationToken).ConfigureAwait(false) > 0;

    public Task<int> ApplyIngredientsAsync(IReadOnlyList<IngredientUpdate> updates, CancellationToken cancellationToken) =>
        InTransactionAsync(async ct =>
        {
            var changed = 0;
            foreach (var update in updates)
            {
                if (await projection.UpsertIngredientAsync(update, ct).ConfigureAwait(false))
                {
                    changed++;
                }
            }

            if (changed > 0)
            {
                outbox.Enqueue(new SyncSynonymsV1(clock.UtcNow));
                await context.SaveChangesAsync(ct).ConfigureAwait(false);
            }

            return changed;
        }, cancellationToken);

    public Task<int> ApplyTermsAsync(IReadOnlyList<TermUpdate> updates, CancellationToken cancellationToken) =>
        InTransactionAsync(async ct =>
        {
            var changed = 0;
            var recipesToIndex = new HashSet<Guid>();
            foreach (var update in updates)
            {
                var outcome = await projection.UpsertTermAsync(update, ct).ConfigureAwait(false);
                if (!outcome.Changed)
                {
                    continue;
                }

                changed++;
                if (!outcome.Reindex)
                {
                    // An editor's landing copy: the hub reads it from this row on its next request, and no document
                    // holds it, so nothing is written to the index (AD-04, RP.4.5).
                    continue;
                }

                // Read before the rewrite, because after it these copies name the survivor and this term names none:
                // they are the documents whose tags have to be written again either way.
                recipesToIndex.UnionWith(await projection.RecipesNamingTermAsync(update.TermId, ct).ConfigureAwait(false));

                if (update.MergedIntoId is { } survivor)
                {
                    await projection.RewriteDocumentTermsAsync(update.TermId, survivor, ct).ConfigureAwait(false);
                }
            }

            await EnqueueIndexingAsync([.. recipesToIndex], ct).ConfigureAwait(false);
            return changed;
        }, cancellationToken);

    public Task<int> RecipeCountAsync(CancellationToken cancellationToken) => projection.RecipeCountAsync(cancellationToken);

    public Task<List<Guid>> RecipeIdsAfterAsync(Guid? after, int take, CancellationToken cancellationToken) =>
        projection.RecipeIdsAfterAsync(after, take, cancellationToken);

    public Task<List<DocumentSource>> DocumentSourcesAsync(IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken) =>
        projection.DocumentSourcesAsync(recipeIds, cancellationToken);

    public Task<List<IngredientWords>> IngredientWordsAsync(CancellationToken cancellationToken) =>
        projection.IngredientWordsAsync(cancellationToken);

    public Task<(IReadOnlyList<RecipeUpdate> Recipes, Guid? NextAfter)> PublishedRecipesPageAsync(
        Guid? after, CancellationToken cancellationToken) => recipes.ListPageAsync(after, cancellationToken);

    public Task<(IReadOnlyList<IngredientUpdate> Ingredients, string? NextAfter)> CatalogIngredientsPageAsync(
        string? afterKey, CancellationToken cancellationToken) => catalog.ListIngredientsAsync(afterKey, cancellationToken);

    public Task<IReadOnlyList<TermUpdate>> CatalogTermsAsync(CancellationToken cancellationToken) => catalog.ListTermsAsync(cancellationToken);

    public Task EnsureIndexAsync(CancellationToken cancellationToken) => index.EnsureIndexAsync(cancellationToken);

    public Task<int> IndexDocumentCountAsync(CancellationToken cancellationToken) => index.DocumentCountAsync(cancellationToken);

    public Task IndexAsync(IReadOnlyList<IndexedRecipe> documents, CancellationToken cancellationToken) =>
        index.UpsertAsync(documents, cancellationToken);

    public Task DeleteFromIndexAsync(IReadOnlyList<Guid> recipeIds, CancellationToken cancellationToken) =>
        index.DeleteAsync(recipeIds, cancellationToken);

    public Task ReplaceSynonymsAsync(Dictionary<string, IEnumerable<string>> synonyms, CancellationToken cancellationToken) =>
        index.ReplaceSynonymsAsync(synonyms, cancellationToken);

    public Task<IndexAnswer?> SearchAsync(IndexQuery query, CancellationToken cancellationToken) =>
        index.SearchAsync(query, cancellationToken);

    public Task<List<IngredientMatch>> IngredientsNamedAsync(IReadOnlyCollection<string> words, CancellationToken cancellationToken) =>
        projection.IngredientsNamedAsync(words, cancellationToken);

    public Task<IReadOnlyList<TaxonomyFacetValue>> ActiveTermsAsync(
        IReadOnlyCollection<string> facets, CancellationToken cancellationToken) =>
        taxonomyValues.GetAsync(ct => projection.ActiveTermsAsync(facets, ct), cancellationToken);

    public Task<BackfillProgress?> IndexRebuildAsync(int documentVersion, CancellationToken cancellationToken) =>
        projection.BackfillProgressAsync(BackfillProgress.IndexRebuild(documentVersion), cancellationToken);

    public Task RecordIndexRebuildAsync(int documentVersion, Guid? resumeAfter, bool completed, CancellationToken cancellationToken) =>
        projection.RecordBackfillAsync(BackfillProgress.IndexRebuild(documentVersion), resumeAfter, completed, clock.UtcNow, cancellationToken);

    public async Task<bool> ApplyRatingAsync(RatingUpdate update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);

        var written = await InTransactionAsync(async ct =>
        {
            if (!await projection.UpsertRatingAsync(update, clock.UtcNow, ct).ConfigureAwait(false))
            {
                return 0;
            }

            await context.SaveChangesAsync(ct).ConfigureAwait(false);

            // Only when there is a document to write: a rating for a recipe the copy does not hold is kept and
            // indexed with the recipe when its publication arrives, rather than asking the Worker to write a
            // document that cannot be built.
            if (await projection.HoldsRecipeAsync(update.RecipeId, ct).ConfigureAwait(false))
            {
                await EnqueueIndexingAsync([update.RecipeId], ct).ConfigureAwait(false);
            }

            return 1;
        }, cancellationToken).ConfigureAwait(false);

        return written > 0;
    }

    public async Task<bool> ApplyViewRankingAsync(ViewRankingUpdate update, CancellationToken cancellationToken)
    {
        // Nothing is indexed: the leaderboard is Search's own ordering of recipes already in the index, and the
        // documents it names do not change because a count did.
        var written = await InTransactionAsync(
            async ct => await projection.ReplaceViewCountsAsync(update, ct).ConfigureAwait(false) ? 1 : 0,
            cancellationToken).ConfigureAwait(false);

        return written > 0;
    }

    public async Task<int> RankTrendingAsync(int take, CancellationToken cancellationToken)
    {
        var placed = 0;

        await InTransactionAsync(async ct =>
        {
            var now = clock.UtcNow;
            var candidates = await projection.TrendingCandidatesAsync(take, ct).ConfigureAwait(false);

            // Scored in code, not in the database: the weighting is domain arithmetic, and one pass and the next put
            // the same recipes in the same order (RP.1.17, PC-203).
            var ranked = candidates
                .Select(candidate => (candidate, Score: TrendingScore.Of(candidate.Views, candidate.PublishedAt, now)))
                .OrderByDescending(entry => entry.Score)
                .ThenByDescending(entry => entry.candidate.PublishedAt)
                .ThenBy(entry => entry.candidate.RecipeId)
                .Select((entry, index) => new TrendingPlace(entry.candidate.RecipeId, index + 1, entry.Score))
                .ToList();

            await projection.ReplaceTrendingAsync(ranked, now, ct).ConfigureAwait(false);
            placed = ranked.Count;
            return placed;
        }, cancellationToken).ConfigureAwait(false);

        return placed;
    }

    public Task<(List<Guid> RecipeIds, DateTimeOffset? AsOf)> TrendingRowAsync(int take, CancellationToken cancellationToken) =>
        projection.TrendingRowAsync(take, cancellationToken);

    public Task<List<Guid>> RecipesWithTermAsync(string facet, string key, int take, CancellationToken cancellationToken) =>
        projection.RecipesWithTermAsync(facet, key, take, cancellationToken);

    public Task<List<Guid>> EditorialRecipesAsync(int take, CancellationToken cancellationToken) =>
        projection.EditorialRecipesAsync(take, cancellationToken);

    public Task<MergedTermRecord?> MergedTermAsync(string facet, string key, CancellationToken cancellationToken) =>
        projection.MergedTermAsync(facet, key, cancellationToken);

    public Task<IReadOnlyList<HubCount>> HubCountsAsync(CancellationToken cancellationToken) =>
        hubCounts.GetAsync(
            ct => projection.HubCountsAsync(HubKinds.Facets, hubs.Value.QuickMinutes, ct), cancellationToken);

    /// <summary>The command to index <paramref name="recipeIds"/>, in batches, into the outbox and saved with the change.</summary>
    private async Task EnqueueIndexingAsync(IReadOnlyList<Guid> recipeIds, CancellationToken cancellationToken)
    {
        if (recipeIds.Count == 0)
        {
            return;
        }

        foreach (var batch in recipeIds.Chunk(RecipesPerCommand))
        {
            outbox.Enqueue(new IndexRecipesV1(batch));
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// One transaction around a unit of copy writes and their commands, under the context's execution strategy; begun
    /// only when there is none already, because a message handler brings its own (<c>BuildingBlocks.Messaging</c>).
    /// </summary>
    private Task<int> InTransactionAsync(Func<CancellationToken, Task<int>> work, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is not null)
        {
            return work(cancellationToken);
        }

        var strategy = context.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(async ct =>
        {
            context.ChangeTracker.Clear();
            await using var transaction = await context.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            var result = await work(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return result;
        }, cancellationToken);
    }
}
