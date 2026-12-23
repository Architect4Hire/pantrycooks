using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence.Projections;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Search.Domain.Managers.Documents;
using PantryCooks.Search.Domain.Managers.Hubs;
using PantryCooks.Search.Domain.Managers.Projection;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Domain.Data;

internal interface ISearchProjectionRepository
{
    /// <summary>Writes the recipe's copy when the update is newer than what is held; answers whether it wrote.</summary>
    Task<bool> UpsertRecipeAsync(RecipeUpdate update, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the recipe's copy and writes the tombstone that keeps it out (RP.3.2); answers whether it wrote. A
    /// removal no newer than what is already known changes nothing.
    /// </summary>
    Task<bool> RemoveRecipeAsync(RecipeRemoval removal, CancellationToken cancellationToken);

    /// <summary>Writes the ingredient's copy when newer; answers whether its state or words changed.</summary>
    Task<bool> UpsertIngredientAsync(IngredientUpdate update, CancellationToken cancellationToken);

    /// <summary>Writes the term's copy when newer; answers whether what a tag reads changed (its name or state).</summary>
    /// <summary>
    /// Writes Search's copy of one term. Says whether anything changed, and whether the recipes carrying it have to
    /// be written to the index again (AD-04, RP.4.5).
    /// </summary>
    Task<TermWriteOutcome> UpsertTermAsync(TermUpdate update, CancellationToken cancellationToken);

    /// <summary>
    /// Points every recipe in Search's copy that carried <paramref name="fromTermId"/> at
    /// <paramref name="intoTermId"/> (AD-04, RP.4.5). Two set-based statements; the copy of a recipe that carried
    /// both keeps one row.
    /// </summary>
    /// <returns>How many copies now carry the survivor instead.</returns>
    Task<int> RewriteDocumentTermsAsync(Guid fromTermId, Guid intoTermId, CancellationToken cancellationToken);

    /// <summary>
    /// Which of <paramref name="termIds"/> have been merged, and into what: what a recipe's copy stores instead, so
    /// that a publication already in flight when a merge arrived cannot write the merged term back.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, Guid>> SurvivorsOfAsync(IReadOnlyCollection<Guid> termIds, CancellationToken cancellationToken);

    /// <summary>
    /// The term that answers for the merged term <paramref name="facet"/>/<paramref name="key"/> names, or null when
    /// no term of that key was merged: what a hub's address redirects to (AD-04, RP.4.5).
    /// </summary>
    Task<MergedTermRecord?> MergedTermAsync(string facet, string key, CancellationToken cancellationToken);

    Task<List<Guid>> RecipesNamingTermAsync(Guid termId, CancellationToken cancellationToken);

    Task<int> RecipeCountAsync(CancellationToken cancellationToken);

    Task<BackfillProgress?> BackfillProgressAsync(string name, CancellationToken cancellationToken);

    /// <summary>Records how far a backfill has read; saved with whatever else the caller's transaction writes.</summary>
    Task RecordBackfillAsync(string name, Guid? resumeAfter, bool completed, DateTimeOffset now, CancellationToken cancellationToken);

    Task<List<Guid>> RecipeIdsAfterAsync(Guid? after, int take, CancellationToken cancellationToken);

    Task<List<DocumentSource>> DocumentSourcesAsync(IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken);

    /// <summary>
    /// Writes one recipe's rating figures into Search's copy (CM-03, RP.3.7); false when the copy already held
    /// figures at least as new. Staged in the caller's transaction, saved by it.
    /// </summary>
    Task<bool> UpsertRatingAsync(RatingUpdate update, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Whether Search's copy holds the recipe at all, which is whether there is a document to write again.</summary>
    Task<bool> HoldsRecipeAsync(Guid recipeId, CancellationToken cancellationToken);

    Task<List<IngredientWords>> IngredientWordsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Every active ingredient holding one of <paramref name="words"/> (matching form), with all of its words and the
    /// ingredients merged into it (RP.1.15): what a search's include and exclude tokens are resolved from.
    /// </summary>
    Task<List<IngredientMatch>> IngredientsNamedAsync(IReadOnlyCollection<string> words, CancellationToken cancellationToken);

    /// <summary>
    /// The active terms of each of <paramref name="facets"/>, by its words then its key (RP.1.16): the values the
    /// taxonomy facets offer. A retired term is left out, so a search can never start using one (PC-132).
    /// </summary>
    Task<IReadOnlyList<TaxonomyFacetValue>> ActiveTermsAsync(
        IReadOnlyCollection<string> facets, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces Search's copy of the view leaderboard with <paramref name="counts"/> and records the snapshot it came
    /// from (RP.1.17, PC-202); answers false when what is held is already as new or newer. Staged in the caller's
    /// transaction, saved by it.
    /// </summary>
    Task<bool> ReplaceViewCountsAsync(ViewRankingUpdate update, CancellationToken cancellationToken);

    /// <summary>The snapshot Search's leaderboard was last written from, or null before the first.</summary>
    Task<ViewRankingState?> ViewRankingStateAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The week's views of each recipe Search's copy holds, with when it was published: what the trending pass
    /// ranks (RP.1.17, PC-203). A recipe the leaderboard names and the copy does not is absent.
    /// </summary>
    Task<List<TrendingCandidate>> TrendingCandidatesAsync(int take, CancellationToken cancellationToken);

    /// <summary>Replaces the trending row with <paramref name="ranked"/>, in its own order.</summary>
    Task ReplaceTrendingAsync(IReadOnlyList<TrendingPlace> ranked, DateTimeOffset computedAt, CancellationToken cancellationToken);

    /// <summary>The trending row in its order, at most <paramref name="take"/> of it, and when its pass ran.</summary>
    Task<(List<Guid> RecipeIds, DateTimeOffset? AsOf)> TrendingRowAsync(int take, CancellationToken cancellationToken);

    /// <summary>
    /// The published recipes carrying one of Catalog's active terms, most trending first and then most recently
    /// published (RP.1.17): the seasonal row's order.
    /// </summary>
    Task<List<Guid>> RecipesWithTermAsync(string facet, string key, int take, CancellationToken cancellationToken);

    /// <summary>
    /// The published recipes the test kitchen has tested, then the editors' own, most recently published first: the
    /// editors' row until Editorial's curation exists (RP.10.23, AD-07).
    /// </summary>
    Task<List<Guid>> EditorialRecipesAsync(int take, CancellationToken cancellationToken);

    /// <summary>
    /// Every active term of <paramref name="facets"/> with the published recipes behind it (RP.1.18): how many carry
    /// it, how many of those are tested, how many are within <paramref name="quickMinutes"/>, and when one of them
    /// last changed. A term with no recipes is answered with zeros, so a hub that is waiting for its first recipe is
    /// still a hub; a retired term is left out, as it is everywhere a visitor can see (PC-132).
    /// </summary>
    Task<IReadOnlyList<HubCount>> HubCountsAsync(
        IReadOnlyCollection<string> facets, int quickMinutes, CancellationToken cancellationToken);
}

internal sealed class SearchProjectionRepository(SearchDbContext context) : ISearchProjectionRepository
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// The landing copy an editor wrote for a term, or null where there is none — which is also what a lede with no
    /// paragraphs and paragraphs with no lede are, because a hub's copy is both and a half of it is not copy.
    /// </summary>
    private static HubWords? Words(string? lede, string? paragraphs)
    {
        if (string.IsNullOrWhiteSpace(lede) || paragraphs is null)
        {
            return null;
        }

        var written = JsonSerializer.Deserialize<string[]>(paragraphs, Json) ?? [];
        return written.Length == 0 ? null : new HubWords(lede, written);
    }

    /// <summary>Recipes' editorial source, as its events spell it: the editors' own recipes.</summary>
    private const string EditorialSource = "editorial";

    public async Task<bool> UpsertRecipeAsync(RecipeUpdate update, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var existing = await context.RecipeDocuments
            .Include(document => document.Terms)
            .SingleOrDefaultAsync(document => document.RecipeId == update.RecipeId, cancellationToken).ConfigureAwait(false);

        // Older than what the copy holds, or the same delivery again (.claude/rules/messaging.md, "Consuming"). The
        // first message about a recipe may carry revision 0 (the backfill of a recipe published before RP.1.13).
        // Newer, or the same revision into a row of an older copy shape (RP.1.16, PC-198): the recipe fill reads every
        // published recipe again for a shape that gained a fact, and those recipes carry the revision already held.
        var fillsOlderShape = existing is not null
            && existing.Revision == update.Revision
            && existing.CopyVersion < ProjectionShape.CopyVersion;

        if (existing is not null && !ProjectionGuard.IsNewer(existing.Revision, update.Revision) && !fillsOlderShape)
        {
            return false;
        }

        // A recipe that left the public (RP.3.2): its copy was deleted, so there is no revision on a row to compare
        // against. The tombstone holds it, and a publication no newer than the hiding is one that was already in
        // flight when the recipe was taken down — writing it would put a hidden recipe back in the index.
        if (await context.RemovedRecipes
                .AsNoTracking()
                .SingleOrDefaultAsync(removed => removed.RecipeId == update.RecipeId, cancellationToken)
                .ConfigureAwait(false) is { } tombstone)
        {
            if (!ProjectionGuard.IsNewer(tombstone.Revision, update.Revision))
            {
                return false;
            }

            // Newer: moderation has let the recipe back, so the tombstone goes with this publication.
            await context.RemovedRecipes
                .Where(removed => removed.RecipeId == update.RecipeId)
                .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        }

        if (existing is null)
        {
            existing = new RecipeDocument { RecipeId = update.RecipeId };
            context.RecipeDocuments.Add(existing);
        }
        else
        {
            context.RecipeDocumentTerms.RemoveRange(existing.Terms);
        }

        existing.Revision = update.Revision;
        existing.CopyVersion = ProjectionShape.CopyVersion;
        existing.Slug = update.Slug;
        existing.Title = update.Title;
        existing.Summary = update.Summary;
        existing.Source = update.Source;
        existing.IngredientLines = JsonSerializer.Serialize(update.Lines, Json);
        existing.TotalMinutes = update.TotalMinutes;
        existing.Difficulty = update.Difficulty;
        existing.Tested = update.Tested;
        existing.HeroPicture = update.Picture is null ? null : JsonSerializer.Serialize(update.Picture, Json);
        existing.DietTags = JsonSerializer.Serialize(update.DietTags, Json);
        existing.AllergenTags = JsonSerializer.Serialize(update.AllergenTags, Json);
        existing.PublishedAt = update.PublishedAt;
        existing.UpdatedAt = update.UpdatedAt;
        existing.ReceivedAt = now;

        // A term this recipe's publication named may have been merged since the message was written, and the two
        // services apply the merge independently (AD-04, RP.4.5): what is stored is the term that answers for it, so
        // the order of the two arrivals cannot put a merged term back into the copy. Its own position is kept, and a
        // recipe that named both keeps the first.
        var survivors = await SurvivorsOfAsync(update.TermIds, cancellationToken).ConfigureAwait(false);
        var written = new HashSet<Guid>();
        var place = 0;
        foreach (var termId in update.TermIds.Select(termId => survivors.TryGetValue(termId, out var survivor) ? survivor : termId))
        {
            if (written.Add(termId))
            {
                context.RecipeDocumentTerms.Add(new RecipeDocumentTerm { RecipeId = update.RecipeId, TermId = termId, Position = place++ });
            }
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> RemoveRecipeAsync(RecipeRemoval removal, CancellationToken cancellationToken)
    {
        var tombstone = await context.RemovedRecipes
            .SingleOrDefaultAsync(removed => removed.RecipeId == removal.RecipeId, cancellationToken).ConfigureAwait(false);

        if (tombstone is not null && !ProjectionGuard.IsNewer(tombstone.Revision, removal.Revision))
        {
            // The same delivery again, or an older hiding after a later one.
            return false;
        }

        if (tombstone is null)
        {
            tombstone = new RemovedRecipe { RecipeId = removal.RecipeId, State = removal.State };
            context.RemovedRecipes.Add(tombstone);
        }

        tombstone.Revision = removal.Revision;
        tombstone.State = removal.State;
        tombstone.RemovedAt = removal.RemovedAt;

        // The copy's row goes, so every read of the copy — a search, a hub, the home feed, a rebuild — leaves the
        // recipe out without being asked to. Its terms go with it (the foreign key cascades).
        await context.RecipeDocuments
            .Where(document => document.RecipeId == removal.RecipeId)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        // And its place in the trending row, which is a copy of its own.
        await context.TrendingRecipes
            .Where(trending => trending.RecipeId == removal.RecipeId)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> UpsertIngredientAsync(IngredientUpdate update, CancellationToken cancellationToken)
    {
        var existing = await context.Ingredients
            .SingleOrDefaultAsync(ingredient => ingredient.IngredientId == update.IngredientId, cancellationToken).ConfigureAwait(false);

        if (existing is not null && !ProjectionGuard.IsNewer(existing.Version, update.Version))
        {
            return false;
        }

        var words = JsonSerializer.Serialize(update.Words, Json);
        var changed = existing is null || existing.State != update.State || existing.Words != words;

        if (existing is null)
        {
            existing = new SearchIngredient { IngredientId = update.IngredientId };
            context.Ingredients.Add(existing);
        }
        else if (existing.Words != words)
        {
            await context.IngredientWords.Where(word => word.IngredientId == update.IngredientId)
                .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        }

        if (existing.Words != words || context.Entry(existing).State == EntityState.Added)
        {
            // The words a search can name it by, a row each (RP.1.15); one too long to be typed is left to the column.
            context.IngredientWords.AddRange(update.Words
                .Where(word => word.Length <= ProjectionLengths.Word)
                .Select(word => new SearchIngredientWord { Word = word, IngredientId = update.IngredientId }));
        }

        existing.Key = update.Key;
        existing.State = update.State;
        existing.MergedIntoId = update.MergedIntoId;
        existing.Version = update.Version;
        existing.Words = words;

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return changed;
    }

    public async Task<TermWriteOutcome> UpsertTermAsync(TermUpdate update, CancellationToken cancellationToken)
    {
        var existing = await context.TaxonomyTerms
            .SingleOrDefaultAsync(term => term.TermId == update.TermId, cancellationToken).ConfigureAwait(false);

        if (existing is not null && !ProjectionGuard.IsNewer(existing.Version, update.Version))
        {
            return TermWriteOutcome.Unchanged;
        }

        var paragraphs = update.Paragraphs is null ? null : JsonSerializer.Serialize(update.Paragraphs, Json);

        // What the index holds about a term is its name and whether it is offered, so only those decide whether the
        // recipes carrying it are written again. An editor's landing copy is read by the hub from this row and is in
        // no document, so writing a paragraph does not re-index a library (AD-04, RP.4.5).
        var reindex = existing is null || existing.State != update.State || existing.Name != update.Name
            || existing.Facet != update.Facet || existing.Key != update.Key || existing.MergedIntoId != update.MergedIntoId;

        var changed = reindex || existing!.Lede != update.Lede || existing.Paragraphs != paragraphs;

        if (existing is null)
        {
            existing = new SearchTerm { TermId = update.TermId };
            context.TaxonomyTerms.Add(existing);
        }

        existing.Facet = update.Facet;
        existing.Key = update.Key;
        existing.State = update.State;
        existing.Version = update.Version;
        existing.Name = update.Name;
        existing.MergedIntoId = update.MergedIntoId;
        existing.Lede = update.Lede;
        existing.Paragraphs = paragraphs;

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new TermWriteOutcome(changed, reindex);
    }

    public async Task<int> RewriteDocumentTermsAsync(Guid fromTermId, Guid intoTermId, CancellationToken cancellationToken)
    {
        // A recipe whose copy carried both keeps one row: the pair is the primary key, so moving the duplicate over
        // would collide with the survivor's own.
        await context.RecipeDocumentTerms
            .Where(term => term.TermId == fromTermId
                && context.RecipeDocumentTerms.Any(other => other.RecipeId == term.RecipeId && other.TermId == intoTermId))
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        return await context.RecipeDocumentTerms
            .Where(term => term.TermId == fromTermId)
            .ExecuteUpdateAsync(set => set.SetProperty(term => term.TermId, intoTermId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<Guid, Guid>> SurvivorsOfAsync(
        IReadOnlyCollection<Guid> termIds, CancellationToken cancellationToken)
    {
        if (termIds.Count == 0)
        {
            return new Dictionary<Guid, Guid>();
        }

        var wanted = termIds.ToList();
        var merged = await context.TaxonomyTerms.AsNoTracking()
            .Where(term => wanted.Contains(term.TermId) && term.MergedIntoId != null)
            .Select(term => new { term.TermId, Survivor = term.MergedIntoId!.Value })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return merged.ToDictionary(term => term.TermId, term => term.Survivor);
    }

    public Task<MergedTermRecord?> MergedTermAsync(string facet, string key, CancellationToken cancellationToken) =>
        context.TaxonomyTerms.AsNoTracking()
            .Where(term => term.Facet == facet && term.Key == key && term.MergedIntoId != null)
            .Join(context.TaxonomyTerms.AsNoTracking(),
                merged => merged.MergedIntoId,
                survivor => (Guid?)survivor.TermId,
                (merged, survivor) => new MergedTermRecord(survivor.Facet, survivor.Key, survivor.State))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<List<Guid>> RecipesNamingTermAsync(Guid termId, CancellationToken cancellationToken) =>
        context.RecipeDocumentTerms.AsNoTracking()
            .Where(term => term.TermId == termId)
            .Select(term => term.RecipeId)
            .ToListAsync(cancellationToken);

    public Task<int> RecipeCountAsync(CancellationToken cancellationToken) => context.RecipeDocuments.CountAsync(cancellationToken);

    public Task<BackfillProgress?> BackfillProgressAsync(string name, CancellationToken cancellationToken) =>
        context.BackfillProgress.AsNoTracking().SingleOrDefaultAsync(progress => progress.Name == name, cancellationToken);

    public async Task RecordBackfillAsync(
        string name, Guid? resumeAfter, bool completed, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var progress = await context.BackfillProgress
            .SingleOrDefaultAsync(row => row.Name == name, cancellationToken).ConfigureAwait(false);
        if (progress is null)
        {
            progress = new BackfillProgress { Name = name };
            context.BackfillProgress.Add(progress);
        }

        progress.ResumeAfter = resumeAfter ?? progress.ResumeAfter;
        progress.CompletedAt = completed ? now : null;
        progress.UpdatedAt = now;
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<List<Guid>> RecipeIdsAfterAsync(Guid? after, int take, CancellationToken cancellationToken)
    {
        var documents = context.RecipeDocuments.AsNoTracking();
        if (after is { } afterId)
        {
            documents = documents.Where(document => document.RecipeId.CompareTo(afterId) > 0);
        }

        return documents.OrderBy(document => document.RecipeId).Take(take).Select(document => document.RecipeId)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> UpsertRatingAsync(
        RatingUpdate update, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);

        var held = await context.RecipeRatings
            .SingleOrDefaultAsync(rating => rating.RecipeId == update.RecipeId, cancellationToken)
            .ConfigureAwait(false);

        if (held is not null && held.Revision >= update.Revision)
        {
            return false;
        }

        if (held is null)
        {
            // Kept even for a recipe Search has never heard of: a rating written while a recipe was hidden, or
            // before its publication arrived, is the recipe's rating and belongs in its document when it comes.
            held = new RecipeRating { RecipeId = update.RecipeId };
            context.RecipeRatings.Add(held);
        }

        held.Revision = update.Revision;
        held.Average = update.Average;
        held.RatingCount = update.RatingCount;
        held.ReviewCount = update.ReviewCount;
        held.ReceivedAt = now;
        return true;
    }

    public Task<bool> HoldsRecipeAsync(Guid recipeId, CancellationToken cancellationToken) =>
        context.RecipeDocuments.AsNoTracking().AnyAsync(document => document.RecipeId == recipeId, cancellationToken);

    public async Task<List<DocumentSource>> DocumentSourcesAsync(
        IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken)
    {
        var documents = await context.RecipeDocuments.AsNoTracking()
            .Include(document => document.Terms)
            .Where(document => recipeIds.Contains(document.RecipeId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var ratings = await context.RecipeRatings.AsNoTracking()
            .Where(rating => recipeIds.Contains(rating.RecipeId))
            .ToDictionaryAsync(rating => rating.RecipeId, cancellationToken).ConfigureAwait(false);

        var termIds = documents.SelectMany(document => document.Terms.Select(term => term.TermId)).Distinct().ToList();
        var terms = await context.TaxonomyTerms.AsNoTracking()
            .Where(term => termIds.Contains(term.TermId))
            .ToDictionaryAsync(term => term.TermId, cancellationToken).ConfigureAwait(false);

        return [.. documents.Select(document => new DocumentSource(
            document,
            JsonSerializer.Deserialize<List<DocumentLine>>(document.IngredientLines, Json) ?? [],
            document.HeroPicture is null ? null : JsonSerializer.Deserialize<DocumentPicture>(document.HeroPicture, Json),
            [.. document.Terms.OrderBy(term => term.Position)
                .Where(term => terms.ContainsKey(term.TermId))
                .Select(term => terms[term.TermId])],
            JsonSerializer.Deserialize<List<DocumentTag>>(document.DietTags, Json) ?? [],
            JsonSerializer.Deserialize<List<DocumentTag>>(document.AllergenTags, Json) ?? [],
            ratings.GetValueOrDefault(document.RecipeId)))];
    }

    public async Task<List<IngredientWords>> IngredientWordsAsync(CancellationToken cancellationToken) =>
        [.. (await context.Ingredients.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false))
            .Select(ingredient => new IngredientWords(
                ingredient.IngredientId,
                ingredient.State,
                JsonSerializer.Deserialize<List<string>>(ingredient.Words, Json) ?? []))];

    public async Task<IReadOnlyList<TaxonomyFacetValue>> ActiveTermsAsync(
        IReadOnlyCollection<string> facets, CancellationToken cancellationToken)
    {
        var wanted = facets.ToList();
        return await context.TaxonomyTerms.AsNoTracking()
            .Where(term => wanted.Contains(term.Facet) && term.State == TaxonomyTermStates.Active)
            .OrderBy(term => term.Facet)
            .ThenBy(term => term.Name ?? term.Key)
            .Select(term => new TaxonomyFacetValue(term.Facet, term.Key, term.Name))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> ReplaceViewCountsAsync(ViewRankingUpdate update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);

        var state = await context.ViewRankingStates
            .SingleOrDefaultAsync(row => row.Name == ViewRankingState.Singleton, cancellationToken)
            .ConfigureAwait(false);

        // A snapshot no newer than the one the copy was written from changes nothing, whether it is a duplicate
        // delivery or one that arrived late (.claude/rules/messaging.md, "Consuming").
        if (state is not null && update.ComputedAt <= state.ComputedAt)
        {
            return false;
        }

        if (state is null)
        {
            state = new ViewRankingState { Name = ViewRankingState.Singleton };
            context.ViewRankingStates.Add(state);
        }

        state.WindowStart = update.WindowStart;
        state.WindowEnd = update.WindowEnd;
        state.ComputedAt = update.ComputedAt;
        state.Partial = update.Partial;

        // The leaderboard is a snapshot, so it is replaced rather than added to; a recipe that has dropped out of
        // the week's top is no longer in it.
        await context.RecipeViewCounts.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        // Only a recipe Search's own copy holds: the count's foreign key would refuse any other, and a recipe this
        // service does not hold is one it could not draw a card for anyway.
        var held = await context.RecipeDocuments.AsNoTracking()
            .Where(document => update.Counts.Keys.Contains(document.RecipeId))
            .Select(document => document.RecipeId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        context.RecipeViewCounts.AddRange(held
            .Select(recipeId => new RecipeViewCount { RecipeId = recipeId, Views = update.Counts[recipeId] }));

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public Task<ViewRankingState?> ViewRankingStateAsync(CancellationToken cancellationToken) =>
        context.ViewRankingStates.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Name == ViewRankingState.Singleton, cancellationToken);

    public async Task<List<TrendingCandidate>> TrendingCandidatesAsync(int take, CancellationToken cancellationToken) =>
        [.. (await context.RecipeViewCounts.AsNoTracking()
            .Join(context.RecipeDocuments.AsNoTracking(),
                count => count.RecipeId, document => document.RecipeId,
                (count, document) => new { count.RecipeId, count.Views, document.PublishedAt })
            .OrderByDescending(row => row.Views)
            .ThenBy(row => row.RecipeId)
            .Take(take)
            .ToListAsync(cancellationToken).ConfigureAwait(false))
            .Select(row => new TrendingCandidate(row.RecipeId, row.Views, row.PublishedAt))];

    public async Task ReplaceTrendingAsync(
        IReadOnlyList<TrendingPlace> ranked, DateTimeOffset computedAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ranked);

        await context.TrendingRecipes.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        context.TrendingRecipes.AddRange(ranked.Select(place => new TrendingRecipe
        {
            RecipeId = place.RecipeId,
            Rank = place.Rank,
            Score = place.Score,
            ComputedAt = computedAt,
        }));

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<(List<Guid> RecipeIds, DateTimeOffset? AsOf)> TrendingRowAsync(int take, CancellationToken cancellationToken)
    {
        var row = await context.TrendingRecipes.AsNoTracking()
            .OrderBy(trending => trending.Rank)
            .Take(take)
            .Select(trending => new { trending.RecipeId, trending.ComputedAt })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return ([.. row.Select(entry => entry.RecipeId)], row.Count == 0 ? null : row[0].ComputedAt);
    }

    public Task<List<Guid>> RecipesWithTermAsync(string facet, string key, int take, CancellationToken cancellationToken) =>
        context.RecipeDocumentTerms.AsNoTracking()
            .Join(context.TaxonomyTerms.AsNoTracking()
                    .Where(term => term.Facet == facet && term.Key == key && term.State == TaxonomyTermStates.Active),
                document => document.TermId, term => term.TermId, (document, _) => document.RecipeId)
            .Join(context.RecipeDocuments.AsNoTracking(),
                recipeId => recipeId, document => document.RecipeId, (recipeId, document) => new
                {
                    recipeId,
                    document.PublishedAt,

                    // Most trending first, and a recipe with no views at all still shows: a season's row is drawn
                    // from the season, and the leaderboard only decides which of them leads it.
                    Views = context.RecipeViewCounts
                        .Where(count => count.RecipeId == document.RecipeId)
                        .Select(count => (int?)count.Views)
                        .FirstOrDefault() ?? 0,
                })
            .OrderByDescending(row => row.Views)
            .ThenByDescending(row => row.PublishedAt)
            .ThenBy(row => row.recipeId)
            .Take(take)
            .Select(row => row.recipeId)
            .ToListAsync(cancellationToken);

    public Task<List<Guid>> EditorialRecipesAsync(int take, CancellationToken cancellationToken) =>
        context.RecipeDocuments.AsNoTracking()
            .Where(document => document.Tested || document.Source == EditorialSource)
            .OrderByDescending(document => document.Tested)
            .ThenByDescending(document => document.PublishedAt)
            .ThenBy(document => document.RecipeId)
            .Take(take)
            .Select(document => document.RecipeId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<HubCount>> HubCountsAsync(
        IReadOnlyCollection<string> facets, int quickMinutes, CancellationToken cancellationToken)
    {
        var wanted = facets.ToList();
        var terms = await context.TaxonomyTerms.AsNoTracking()
            .Where(term => wanted.Contains(term.Facet) && term.State == TaxonomyTermStates.Active)
            .Select(term => new { term.TermId, term.Facet, term.Key, term.Name, term.Lede, term.Paragraphs })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        if (terms.Count == 0)
        {
            return [];
        }

        // One grouped read for every hub at once, by the index on the recipes' terms: a hub's own figures and its
        // siblings' come from the same answer, which is what makes holding it worthwhile (PC-212).
        var termIds = terms.Select(term => term.TermId).ToList();
        var counted = await context.RecipeDocumentTerms.AsNoTracking()
            .Where(row => termIds.Contains(row.TermId))
            .Join(context.RecipeDocuments.AsNoTracking(), row => row.RecipeId, document => document.RecipeId,
                (row, document) => new { row.TermId, document.Tested, document.TotalMinutes, document.UpdatedAt })
            .GroupBy(row => row.TermId)
            .Select(group => new
            {
                TermId = group.Key,
                Recipes = group.Count(),
                Tested = group.Sum(row => row.Tested ? 1 : 0),

                // A recipe whose author entered no times is in neither figure: unknown is not quick (PC-122).
                Quick = group.Sum(row => row.TotalMinutes != null && row.TotalMinutes <= quickMinutes ? 1 : 0),
                LastModified = group.Max(row => (DateTimeOffset?)row.UpdatedAt),
            })
            .ToDictionaryAsync(row => row.TermId, cancellationToken).ConfigureAwait(false);

        return
        [
            .. terms.Select(term => counted.TryGetValue(term.TermId, out var row)
                ? new HubCount(term.Facet, term.Key, term.Name, row.Recipes, row.Tested, row.Quick, row.LastModified, Words(term.Lede, term.Paragraphs))
                : new HubCount(term.Facet, term.Key, term.Name, 0, 0, 0, null, Words(term.Lede, term.Paragraphs))),
        ];
    }

    public async Task<List<IngredientMatch>> IngredientsNamedAsync(
        IReadOnlyCollection<string> words, CancellationToken cancellationToken)
    {
        if (words.Count == 0)
        {
            return [];
        }

        var named = await context.IngredientWords.AsNoTracking()
            .Where(word => words.Contains(word.Word))
            .Join(context.Ingredients.Where(ingredient => ingredient.State == Catalog.Contracts.IngredientStates.Active),
                word => word.IngredientId, ingredient => ingredient.IngredientId,
                (word, ingredient) => new { word.Word, ingredient.IngredientId, ingredient.Words })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        if (named.Count == 0)
        {
            return [];
        }

        var ids = named.Select(row => row.IngredientId).Distinct().ToList();
        var merged = await context.Ingredients.AsNoTracking()
            .Where(ingredient => ingredient.MergedIntoId != null && ids.Contains(ingredient.MergedIntoId.Value))
            .Select(ingredient => new { ingredient.IngredientId, Survivor = ingredient.MergedIntoId!.Value })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return [.. named
            .GroupBy(row => row.IngredientId)
            .Select(group => new IngredientMatch(
                group.Key,
                [.. group.Select(row => row.Word).Distinct(StringComparer.Ordinal)],
                JsonSerializer.Deserialize<List<string>>(group.First().Words, Json) ?? [],
                [.. merged.Where(row => row.Survivor == group.Key).Select(row => row.IngredientId)]))];
    }
}
