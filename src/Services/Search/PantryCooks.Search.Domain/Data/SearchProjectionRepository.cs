using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence.Projections;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Search.Domain.Managers.Documents;
using PantryCooks.Search.Domain.Managers.Projection;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Domain.Data;

internal interface ISearchProjectionRepository
{
    /// <summary>Writes the recipe's copy when the update is newer than what is held; answers whether it wrote.</summary>
    Task<bool> UpsertRecipeAsync(RecipeUpdate update, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Writes the ingredient's copy when newer; answers whether its state or words changed.</summary>
    Task<bool> UpsertIngredientAsync(IngredientUpdate update, CancellationToken cancellationToken);

    /// <summary>Writes the term's copy when newer; answers whether what a tag reads changed (its name or state).</summary>
    Task<bool> UpsertTermAsync(TermUpdate update, CancellationToken cancellationToken);

    Task<List<Guid>> RecipesNamingTermAsync(Guid termId, CancellationToken cancellationToken);

    Task<int> RecipeCountAsync(CancellationToken cancellationToken);

    Task<BackfillProgress?> BackfillProgressAsync(string name, CancellationToken cancellationToken);

    /// <summary>Records how far a backfill has read; saved with whatever else the caller's transaction writes.</summary>
    Task RecordBackfillAsync(string name, Guid? resumeAfter, bool completed, DateTimeOffset now, CancellationToken cancellationToken);

    Task<List<Guid>> RecipeIdsAfterAsync(Guid? after, int take, CancellationToken cancellationToken);

    Task<List<DocumentSource>> DocumentSourcesAsync(IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken);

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
}

internal sealed class SearchProjectionRepository(SearchDbContext context) : ISearchProjectionRepository
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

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

        foreach (var (termId, position) in update.TermIds.Select((termId, index) => (termId, index)))
        {
            context.RecipeDocumentTerms.Add(new RecipeDocumentTerm { RecipeId = update.RecipeId, TermId = termId, Position = position });
        }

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

    public async Task<bool> UpsertTermAsync(TermUpdate update, CancellationToken cancellationToken)
    {
        var existing = await context.TaxonomyTerms
            .SingleOrDefaultAsync(term => term.TermId == update.TermId, cancellationToken).ConfigureAwait(false);

        if (existing is not null && !ProjectionGuard.IsNewer(existing.Version, update.Version))
        {
            return false;
        }

        var changed = existing is null || existing.State != update.State || existing.Name != update.Name
            || existing.Facet != update.Facet || existing.Key != update.Key;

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

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return changed;
    }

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

    public async Task<List<DocumentSource>> DocumentSourcesAsync(
        IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken)
    {
        var documents = await context.RecipeDocuments.AsNoTracking()
            .Include(document => document.Terms)
            .Where(document => recipeIds.Contains(document.RecipeId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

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
            JsonSerializer.Deserialize<List<DocumentTag>>(document.AllergenTags, Json) ?? []))];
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
