using Microsoft.EntityFrameworkCore;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Reference;

namespace PantryCooks.Catalog.Domain.Data;

/// <summary>
/// The catalogue's EF Core queries and writes. Every write is one <c>SaveChanges</c> — one transaction — carrying the
/// ingredient, its child rows and its lookup words together, under the ingredient's version check. Nothing here
/// decides what is valid: Business hands it checked drafts.
/// </summary>
internal interface IIngredientRepository
{
    Task<IngredientRecord?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<IngredientRecord?> FindByKeyAsync(string key, CancellationToken cancellationToken);

    Task<IReadOnlyList<IngredientRecord>> FindByKeysAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken);

    Task<StarterImportResult> ImportStarterDietsAsync(
        string version, IReadOnlyList<(Guid Id, int Version, IReadOnlyList<DietAnswerRecord> Diets)> answers, DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<StarterImportResult> ImportStarterMeasuresAsync(
        string version, IReadOnlyList<(Guid Id, int Version, string Measure)> answers, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The words in <paramref name="normalized"/> the catalogue knows in <paramref name="locale"/>, whatever their ingredient's state.</summary>
    Task<IReadOnlyList<LookupHitRecord>> FindWordsAsync(string locale, IReadOnlyList<string> normalized, CancellationToken cancellationToken);

    /// <summary>Active ingredients' words that start with <paramref name="prefix"/>, or have a word that does; at most <paramref name="take"/>.</summary>
    Task<IReadOnlyList<LookupHitRecord>> SuggestAsync(string locale, string prefix, int take, CancellationToken cancellationToken);

    /// <summary>One page of the editors' list in key order, after <paramref name="afterKey"/>; one row more than asked shows there is another page.</summary>
    Task<IReadOnlyList<IngredientSummaryRecord>> ListAsync(
        string? status, string? normalizedQuery, string? afterKey, int take, string locale, CancellationToken cancellationToken);

    /// <summary>
    /// One page of every ingredient in every state, in key order after <paramref name="afterKey"/>, with its names and
    /// words: what another service's projection is filled from (PC-141). One row more than asked shows there is more.
    /// </summary>
    Task<IReadOnlyList<IngredientForServicesRecord>> ListForServicesAsync(string? afterKey, int take, CancellationToken cancellationToken);

    /// <summary>The ingredient's words that are other ingredients', naming whose.</summary>
    Task<IReadOnlyList<TakenTermRecord>> TakenTermsAsync(
        IReadOnlyList<LookupKeyRecord> keys, IReadOnlyCollection<Guid> owners, CancellationToken cancellationToken);

    Task<bool> KeyExistsAsync(string key, CancellationToken cancellationToken);

    Task<IngredientWriteResult> CreateAsync(Guid id, string key, IngredientDraft draft, DateTimeOffset now, CancellationToken cancellationToken);

    Task<IngredientWriteResult> SaveAsync(Guid id, int expectedVersion, IngredientDraft draft, DateTimeOffset now, CancellationToken cancellationToken);

    Task<IngredientWriteResult> SetStatusAsync(Guid id, int expectedVersion, string status, DateTimeOffset now, CancellationToken cancellationToken);

    Task<IngredientWriteResult> MergeAsync(
        Guid sourceId, int sourceVersion, Guid targetId, int targetVersion, IngredientDraft targetDraft, DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<StarterImportResult> ImportStarterAsync(
        string version, IReadOnlyList<(Guid Id, string Key, IngredientDraft Draft)> entries, DateTimeOffset now, CancellationToken cancellationToken);
}

internal sealed class IngredientRepository(CatalogDbContext context, IIngredientEvents events) : IIngredientRepository
{
    private const string DefaultLocale = CatalogVocabulary.DefaultLocale;

    public async Task<IngredientRecord?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await Graph(context.Ingredients.AsNoTracking())
            .SingleOrDefaultAsync(ingredient => ingredient.Id == id, cancellationToken).ConfigureAwait(false);
        return entity is null ? null : ToRecord(entity);
    }

    public async Task<IngredientRecord?> FindByKeyAsync(string key, CancellationToken cancellationToken)
    {
        var entity = await Graph(context.Ingredients.AsNoTracking())
            .SingleOrDefaultAsync(ingredient => ingredient.Key == key, cancellationToken).ConfigureAwait(false);
        return entity is null ? null : ToRecord(entity);
    }

    public async Task<IReadOnlyList<LookupHitRecord>> FindWordsAsync(
        string locale, IReadOnlyList<string> normalized, CancellationToken cancellationToken)
    {
        if (normalized.Count == 0)
        {
            return [];
        }

        var words = normalized.ToList();
        return await Hits(context.IngredientLookupKeys.AsNoTracking()
                .Where(key => key.Locale == locale && words.Contains(key.Normalized)), locale, activeOnly: false)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<LookupHitRecord>> SuggestAsync(string locale, string prefix, int take, CancellationToken cancellationToken)
    {
        var wordStart = " " + prefix;

        // The candidate words, active ingredients' only, best first by the same order Business ranks in — the word
        // itself, then words that start with it, then shorter — so the cut to `take` never drops an exact word.
        var candidates =
            (from key in context.IngredientLookupKeys.AsNoTracking()
             where key.Locale == locale && (key.Normalized.StartsWith(prefix) || key.Normalized.Contains(wordStart))
             join ingredient in context.Ingredients on key.IngredientId equals ingredient.Id
             where ingredient.Status == IngredientStatuses.Active
             orderby key.Normalized == prefix ? 0 : key.Normalized.StartsWith(prefix) ? 1 : 2,
                 key.Normalized.Length,
                 key.Normalized
             select key)
            .Take(take);

        return await Hits(candidates, locale, activeOnly: true).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<IngredientSummaryRecord>> ListAsync(
        string? status, string? normalizedQuery, string? afterKey, int take, string locale, CancellationToken cancellationToken)
    {
        var query = context.Ingredients.AsNoTracking();
        if (status is not null)
        {
            query = query.Where(ingredient => ingredient.Status == status);
        }

        if (!string.IsNullOrEmpty(normalizedQuery))
        {
            var keyFragment = normalizedQuery.Replace(' ', '-');
            var wordStart = " " + normalizedQuery;
            query = query.Where(ingredient =>
                ingredient.Key.Contains(keyFragment)
                || context.IngredientLookupKeys.Any(key => key.IngredientId == ingredient.Id
                    && (key.Normalized.StartsWith(normalizedQuery) || key.Normalized.Contains(wordStart)))
                || context.IngredientNames.Any(name => name.IngredientId == ingredient.Id
                    && name.Singular.ToLower().StartsWith(normalizedQuery)));
        }

        if (afterKey is not null)
        {
            query = query.Where(ingredient => string.Compare(ingredient.Key, afterKey) > 0);
        }

        return await query
            .OrderBy(ingredient => ingredient.Key)
            .Take(take)
            .Select(ingredient => new IngredientSummaryRecord(
                ingredient.Id,
                ingredient.Key,
                context.IngredientNames
                    .Where(name => name.IngredientId == ingredient.Id && (name.Locale == locale || name.Locale == DefaultLocale))
                    .OrderBy(name => name.Locale == locale ? 0 : 1)
                    .Select(name => name.Singular)
                    .FirstOrDefault() ?? ingredient.Key,
                ingredient.Status,
                ingredient.AisleKey,
                ingredient.UpdatedAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TakenTermRecord>> TakenTermsAsync(
        IReadOnlyList<LookupKeyRecord> keys, IReadOnlyCollection<Guid> owners, CancellationToken cancellationToken)
    {
        var words = keys.Select(key => key.Normalized).Distinct(StringComparer.Ordinal).ToList();
        if (words.Count == 0)
        {
            return [];
        }

        var ownerIds = owners.ToList();
        var rows = await context.IngredientLookupKeys.AsNoTracking()
            .Where(key => words.Contains(key.Normalized) && !ownerIds.Contains(key.IngredientId))
            .Join(context.Ingredients, key => key.IngredientId, ingredient => ingredient.Id, (key, ingredient) => new
            {
                key.Locale,
                key.Normalized,
                ingredient.Key,
                Name = context.IngredientNames
                    .Where(name => name.IngredientId == ingredient.Id && name.Locale == key.Locale)
                    .Select(name => name.Singular)
                    .FirstOrDefault() ?? ingredient.Key,
            })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return
        [
            .. from key in keys
               join row in rows on (key.Locale, key.Normalized) equals (row.Locale, row.Normalized)
               select new TakenTermRecord(key.Locale, key.Normalized, key.Text, row.Key, row.Name),
        ];
    }

    public async Task<IReadOnlyList<IngredientForServicesRecord>> ListForServicesAsync(
        string? afterKey, int take, CancellationToken cancellationToken)
    {
        var query = context.Ingredients.AsNoTracking();
        if (afterKey is not null)
        {
            query = query.Where(ingredient => string.Compare(ingredient.Key, afterKey) > 0);
        }

        var ingredients = await query
            .OrderBy(ingredient => ingredient.Key)
            .Take(take)
            .Select(ingredient => new
            {
                ingredient.Id,
                ingredient.Key,
                ingredient.Status,
                ingredient.MergedIntoId,
                ingredient.Version,
                ingredient.Measure,
                ingredient.AisleKey,
            })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var ids = ingredients.Select(ingredient => ingredient.Id).ToList();

        var names = (await context.IngredientNames.AsNoTracking()
                .Where(name => ids.Contains(name.IngredientId))
                .ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(name => name.IngredientId);

        var words = (await context.IngredientLookupKeys.AsNoTracking()
                .Where(key => ids.Contains(key.IngredientId))
                .ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(key => key.IngredientId);

        var allergens = (await context.IngredientAllergens.AsNoTracking()
                .Where(flag => ids.Contains(flag.IngredientId))
                .ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(flag => flag.IngredientId);

        var diets = (await context.IngredientDiets.AsNoTracking()
                .Where(answer => ids.Contains(answer.IngredientId))
                .ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(answer => answer.IngredientId);

        var densities = await context.IngredientDensities.AsNoTracking()
            .Where(density => ids.Contains(density.IngredientId))
            .ToDictionaryAsync(density => density.IngredientId, cancellationToken).ConfigureAwait(false);

        return
        [
            .. ingredients.Select(ingredient => new IngredientForServicesRecord(
                ingredient.Id,
                ingredient.Key,
                ingredient.Status,
                ingredient.MergedIntoId,
                ingredient.Version,
                [.. names[ingredient.Id].OrderBy(name => name.Locale, StringComparer.Ordinal)
                    .Select(name => new TermRecord(name.Locale, name.Singular, name.Plural))],
                [.. words[ingredient.Id].OrderBy(word => word.Locale, StringComparer.Ordinal)
                    .ThenBy(word => word.Normalized, StringComparer.Ordinal)
                    .Select(word => new LookupKeyRecord(word.Locale, word.Normalized, word.Kind, word.Text))],
                [.. allergens[ingredient.Id].OrderBy(flag => CatalogVocabulary.Allergens.Select(term => term.Key).ToList().IndexOf(flag.AllergenKey))
                    .Select(flag => (flag.AllergenKey, flag.Status))],
                [.. diets[ingredient.Id].OrderBy(answer => DietStatuses.Answerable.ToList().IndexOf(answer.DietKey))
                    .Select(answer => (answer.DietKey, answer.Status))],
                densities.TryGetValue(ingredient.Id, out var density)
                    ? new DensityRecord(density.Grams, density.Amount, density.UnitKey, density.GramsPerMillilitre, density.Citation)
                    : null,
                ingredient.Measure,
                ingredient.AisleKey)),
        ];
    }

    public Task<bool> KeyExistsAsync(string key, CancellationToken cancellationToken) =>
        context.Ingredients.AnyAsync(ingredient => ingredient.Key == key, cancellationToken);

    public async Task<IngredientWriteResult> CreateAsync(
        Guid id, string key, IngredientDraft draft, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await KeyExistsAsync(key, cancellationToken).ConfigureAwait(false))
        {
            return IngredientWriteResult.Of(IngredientWriteStatus.KeyTaken);
        }

        var taken = await TakenTermsAsync(draft.LookupKeys, [id], cancellationToken).ConfigureAwait(false);
        if (taken.Count > 0)
        {
            return new IngredientWriteResult(IngredientWriteStatus.TermTaken, TakenTerms: taken);
        }

        var entity = new Ingredient
        {
            Id = id,
            Key = key,
            Status = IngredientStatuses.Active,
            Version = 1,
            CreatedAt = now,
            UpdatedAt = now,
        };

        context.Ingredients.Add(entity);
        Apply(entity, draft, now);
        AddLookupKeys(id, draft.LookupKeys);

        return await CommitAsync(entity, key, draft.LookupKeys, [id], cancellationToken).ConfigureAwait(false);
    }

    public async Task<IngredientWriteResult> SaveAsync(
        Guid id, int expectedVersion, IngredientDraft draft, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var entity = await Graph(context.Ingredients).SingleOrDefaultAsync(ingredient => ingredient.Id == id, cancellationToken).ConfigureAwait(false);
        if (Refusal(entity, expectedVersion) is { } refused)
        {
            return refused;
        }

        var taken = await ApplyLookupKeysAsync(id, draft.LookupKeys, [id], cancellationToken).ConfigureAwait(false);
        if (taken.Count > 0)
        {
            context.ChangeTracker.Clear();
            return new IngredientWriteResult(IngredientWriteStatus.TermTaken, TakenTerms: taken);
        }

        Apply(entity!, draft, now);
        Touch(entity!, expectedVersion, now);
        return await CommitAsync(entity!, key: null, draft.LookupKeys, [id], cancellationToken).ConfigureAwait(false);
    }

    public async Task<IngredientWriteResult> SetStatusAsync(
        Guid id, int expectedVersion, string status, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var entity = await Graph(context.Ingredients).SingleOrDefaultAsync(ingredient => ingredient.Id == id, cancellationToken).ConfigureAwait(false);
        if (Refusal(entity, expectedVersion) is { } refused)
        {
            return refused;
        }

        if (entity!.Status == status)
        {
            return new IngredientWriteResult(IngredientWriteStatus.Saved, ToRecord(entity));
        }

        entity.Status = status;
        Touch(entity, expectedVersion, now);
        return await CommitAsync(entity, key: null, [], [id], cancellationToken).ConfigureAwait(false);
    }

    public async Task<IngredientWriteResult> MergeAsync(
        Guid sourceId, int sourceVersion, Guid targetId, int targetVersion, IngredientDraft targetDraft, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var source = await context.Ingredients.SingleOrDefaultAsync(ingredient => ingredient.Id == sourceId, cancellationToken).ConfigureAwait(false);
        var target = await Graph(context.Ingredients).SingleOrDefaultAsync(ingredient => ingredient.Id == targetId, cancellationToken).ConfigureAwait(false);

        if (Refusal(source, sourceVersion) is { } sourceRefused)
        {
            return sourceRefused;
        }

        // The target changed state since Business read it (retired or merged meanwhile): read again.
        if (Refusal(target, targetVersion) is { } targetRefused)
        {
            return targetRefused.Status == IngredientWriteStatus.Merged ? IngredientWriteResult.Of(IngredientWriteStatus.Stale) : targetRefused;
        }

        if (target!.Status != IngredientStatuses.Active)
        {
            return IngredientWriteResult.Of(IngredientWriteStatus.Stale);
        }

        // The source's words become the target's: the same rows, handed over, so a word never leaves the catalogue.
        var taken = await ApplyLookupKeysAsync(targetId, targetDraft.LookupKeys, [targetId, sourceId], cancellationToken).ConfigureAwait(false);
        if (taken.Count > 0)
        {
            context.ChangeTracker.Clear();
            return new IngredientWriteResult(IngredientWriteStatus.TermTaken, TakenTerms: taken);
        }

        Apply(target, targetDraft, now);
        Touch(target, targetVersion, now);

        // A word of the source's the survivor's draft did not take is removed rather than left with an ingredient no
        // lookup offers. MergedDraft takes every one; this keeps a later change there from stranding a word.
        var wantedWords = targetDraft.LookupKeys.Select(key => (key.Locale, key.Normalized)).ToHashSet();
        foreach (var stranded in await context.IngredientLookupKeys
            .Where(key => key.IngredientId == sourceId)
            .ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (!wantedWords.Contains((stranded.Locale, stranded.Normalized)))
            {
                context.IngredientLookupKeys.Remove(stranded);
            }
        }

        source!.Status = IngredientStatuses.Merged;
        source.MergedIntoId = targetId;
        Touch(source, sourceVersion, now);

        // Whatever was merged into the source now points straight at the target: one step, never a chain.
        var earlier = await context.Ingredients.Where(ingredient => ingredient.MergedIntoId == sourceId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var merged in earlier)
        {
            merged.MergedIntoId = targetId;
            Touch(merged, merged.Version, now);
        }

        return await CommitAsync(target, key: null, targetDraft.LookupKeys, [targetId, sourceId], cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<IngredientRecord>> FindByKeysAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken)
    {
        var wanted = keys.ToList();
        var entities = await Graph(context.Ingredients.AsNoTracking())
            .Where(ingredient => wanted.Contains(ingredient.Key))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return [.. entities.Select(ToRecord)];
    }

    public async Task<StarterImportResult> ImportStarterMeasuresAsync(
        string version, IReadOnlyList<(Guid Id, int Version, string Measure)> answers, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await context.StarterImports.AnyAsync(import => import.Version == version, cancellationToken).ConfigureAwait(false))
        {
            return new StarterImportResult(AlreadyApplied: true, 0, 0);
        }

        var ids = answers.Select(answer => answer.Id).ToList();
        var entities = await context.Ingredients
            .Where(ingredient => ids.Contains(ingredient.Id))
            .ToDictionaryAsync(ingredient => ingredient.Id, cancellationToken).ConfigureAwait(false);

        var added = 0;
        var skipped = 0;
        foreach (var (id, expectedVersion, measure) in answers)
        {
            // Checked again inside the save: an editor who answered it, or changed the ingredient at all, since the review
            // was held to the rules wins, and the review says nothing about it.
            if (!entities.TryGetValue(id, out var entity) || entity.Version != expectedVersion || entity.Measure is not null
                || entity.Status == IngredientStatuses.Merged)
            {
                skipped++;
                continue;
            }

            entity.Measure = measure;
            Touch(entity, expectedVersion, now);
            added++;
        }

        context.StarterImports.Add(new StarterImport { Version = version, AppliedAt = now, Added = added, Skipped = skipped });

        try
        {
            // Each answered ingredient with its event, in this one save (PC-141's hook).
            await events.StageAsync(cancellationToken).ConfigureAwait(false);
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return new StarterImportResult(AlreadyApplied: false, added, skipped);
        }
        catch (DbUpdateException)
        {
            // Another instance loaded it, or an editor saved one of these ingredients, at the same moment: nothing of
            // this save is kept, and the next start tries again or finds it loaded.
            context.ChangeTracker.Clear();
            if (await context.StarterImports.AnyAsync(import => import.Version == version, cancellationToken).ConfigureAwait(false))
            {
                return new StarterImportResult(AlreadyApplied: true, 0, 0);
            }

            throw;
        }
    }

    public async Task<StarterImportResult> ImportStarterDietsAsync(
        string version, IReadOnlyList<(Guid Id, int Version, IReadOnlyList<DietAnswerRecord> Diets)> answers, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (await context.StarterImports.AnyAsync(import => import.Version == version, cancellationToken).ConfigureAwait(false))
        {
            return new StarterImportResult(AlreadyApplied: true, 0, 0);
        }

        var ids = answers.Select(answer => answer.Id).ToList();
        var entities = await context.Ingredients.Include(ingredient => ingredient.Diets)
            .Where(ingredient => ids.Contains(ingredient.Id))
            .ToDictionaryAsync(ingredient => ingredient.Id, cancellationToken).ConfigureAwait(false);

        var added = 0;
        var skipped = 0;
        foreach (var (id, expectedVersion, diets) in answers)
        {
            // Checked again inside the save: an editor who answered a diet, or changed the ingredient at all, since the
            // review was held to the rules wins, and the review says nothing about it.
            if (!entities.TryGetValue(id, out var entity) || entity.Version != expectedVersion || entity.Diets.Count > 0
                || entity.Status == IngredientStatuses.Merged)
            {
                skipped++;
                continue;
            }

            foreach (var answer in diets)
            {
                entity.Diets.Add(new IngredientDiet
                {
                    IngredientId = id,
                    DietKey = answer.DietKey,
                    Status = answer.Status,
                    Source = answer.Source,
                    Citation = answer.Citation,
                });
            }

            Touch(entity, expectedVersion, now);
            added++;
        }

        context.StarterImports.Add(new StarterImport { Version = version, AppliedAt = now, Added = added, Skipped = skipped });

        try
        {
            // Each answered ingredient with its event, in this one save (PC-141's hook).
            await events.StageAsync(cancellationToken).ConfigureAwait(false);
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return new StarterImportResult(AlreadyApplied: false, added, skipped);
        }
        catch (DbUpdateException)
        {
            // Another instance loaded it, or an editor saved one of these ingredients, at the same moment: nothing of
            // this load was written. The loader tries again and either finds the version loaded or reads afresh.
            context.ChangeTracker.Clear();
            if (await context.StarterImports.AnyAsync(import => import.Version == version, cancellationToken).ConfigureAwait(false))
            {
                return new StarterImportResult(AlreadyApplied: true, 0, 0);
            }

            throw;
        }
    }

    public async Task<StarterImportResult> ImportStarterAsync(
        string version, IReadOnlyList<(Guid Id, string Key, IngredientDraft Draft)> entries, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await context.StarterImports.AnyAsync(import => import.Version == version, cancellationToken).ConfigureAwait(false))
        {
            return new StarterImportResult(AlreadyApplied: true, 0, 0);
        }

        var keys = (await context.Ingredients.Select(ingredient => ingredient.Key).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToHashSet(StringComparer.Ordinal);
        var words = (await context.IngredientLookupKeys.Select(key => new { key.Locale, key.Normalized }).ToListAsync(cancellationToken).ConfigureAwait(false))
            .Select(key => (key.Locale, key.Normalized))
            .ToHashSet();

        var added = 0;
        var skipped = 0;
        foreach (var (id, key, draft) in entries)
        {
            // An editor got there first, with this key or one of these words: theirs stands.
            if (keys.Contains(key) || draft.LookupKeys.Any(word => words.Contains((word.Locale, word.Normalized))))
            {
                skipped++;
                continue;
            }

            var entity = new Ingredient
            {
                Id = id,
                Key = key,
                Status = IngredientStatuses.Active,
                Version = 1,
                CreatedAt = now,
                UpdatedAt = now,
            };
            context.Ingredients.Add(entity);
            Apply(entity, draft, now);
            AddLookupKeys(id, draft.LookupKeys);

            keys.Add(key);
            foreach (var word in draft.LookupKeys)
            {
                words.Add((word.Locale, word.Normalized));
            }

            added++;
        }

        context.StarterImports.Add(new StarterImport { Version = version, AppliedAt = now, Added = added, Skipped = skipped });

        try
        {
            // Each ingredient is born with its event, in this one save (PC-141), as each taxonomy term is (PC-128).
            await events.StageAsync(cancellationToken).ConfigureAwait(false);
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return new StarterImportResult(AlreadyApplied: false, added, skipped);
        }
        catch (DbUpdateException)
        {
            // Another instance loaded it at the same moment: its import stands and this one wrote nothing.
            context.ChangeTracker.Clear();
            if (await context.StarterImports.AnyAsync(import => import.Version == version, cancellationToken).ConfigureAwait(false))
            {
                return new StarterImportResult(AlreadyApplied: true, 0, 0);
            }

            throw;
        }
    }

    private static IQueryable<Ingredient> Graph(IQueryable<Ingredient> ingredients) =>
        ingredients
            .Include(ingredient => ingredient.Names)
            .Include(ingredient => ingredient.Synonyms)
            .Include(ingredient => ingredient.Allergens)
            .Include(ingredient => ingredient.Diets)
            .Include(ingredient => ingredient.Density)
            .Include(ingredient => ingredient.NutritionReferences)
            .AsSplitQuery();

    private IQueryable<LookupHitRecord> Hits(IQueryable<IngredientLookupKey> keys, string locale, bool activeOnly) =>
        from key in keys
        join ingredient in context.Ingredients on key.IngredientId equals ingredient.Id
        where !activeOnly || ingredient.Status == IngredientStatuses.Active
        // Scalar subqueries, not an entity one: SQLite, which the tests run on, has no APPLY.
        select new LookupHitRecord(
            ingredient.Id, ingredient.Key, ingredient.Status, key.Kind, key.Text, key.Normalized,
            context.IngredientNames
                .Where(name => name.IngredientId == ingredient.Id && (name.Locale == locale || name.Locale == DefaultLocale))
                .OrderBy(name => name.Locale == locale ? 0 : 1)
                .Select(name => name.Singular)
                .FirstOrDefault() ?? ingredient.Key,
            context.IngredientNames
                .Where(name => name.IngredientId == ingredient.Id && (name.Locale == locale || name.Locale == DefaultLocale))
                .OrderBy(name => name.Locale == locale ? 0 : 1)
                .Select(name => name.Plural)
                .FirstOrDefault());

    private static IngredientWriteResult? Refusal(Ingredient? entity, int expectedVersion) =>
        entity is null ? IngredientWriteResult.Of(IngredientWriteStatus.NotFound)
        : entity.Status == IngredientStatuses.Merged ? IngredientWriteResult.Of(IngredientWriteStatus.Merged)
        : entity.Version != expectedVersion ? IngredientWriteResult.Of(IngredientWriteStatus.Stale)
        : null;

    private static void Touch(Ingredient entity, int expectedVersion, DateTimeOffset now)
    {
        entity.Version = expectedVersion + 1;
        entity.UpdatedAt = now;
    }

    /// <summary>Writes the draft onto the ingredient's rows: a changed row is updated, never deleted and added again.</summary>
    private void Apply(Ingredient entity, IngredientDraft draft, DateTimeOffset now)
    {
        entity.AisleKey = draft.AisleKey;
        entity.Measure = draft.Measure;

        foreach (var name in entity.Names.Where(name => !draft.Names.Any(wanted => wanted.Locale == name.Locale)).ToList())
        {
            context.Remove(name);
            entity.Names.Remove(name);
        }

        foreach (var wanted in draft.Names)
        {
            if (entity.Names.FirstOrDefault(name => name.Locale == wanted.Locale) is { } name)
            {
                name.Singular = wanted.Singular;
                name.Plural = wanted.Plural;
            }
            else
            {
                entity.Names.Add(new IngredientName { IngredientId = entity.Id, Locale = wanted.Locale, Singular = wanted.Singular, Plural = wanted.Plural });
            }
        }

        // Synonyms by their place in the list: the row at a place is updated, extra rows removed, new places added.
        var existing = entity.Synonyms.OrderBy(synonym => synonym.Position).ToList();
        for (var index = 0; index < Math.Max(existing.Count, draft.Synonyms.Count); index++)
        {
            if (index >= draft.Synonyms.Count)
            {
                context.Remove(existing[index]);
                entity.Synonyms.Remove(existing[index]);
                continue;
            }

            var wanted = draft.Synonyms[index];
            var row = index < existing.Count ? existing[index] : null;
            if (row is null)
            {
                row = new IngredientSynonym { Id = Guid.CreateVersion7(now), IngredientId = entity.Id };
                entity.Synonyms.Add(row);
            }

            row.Locale = wanted.Locale;
            row.Singular = wanted.Singular;
            row.Plural = wanted.Plural;
            row.Position = index;
        }

        foreach (var allergen in entity.Allergens.Where(flag => !draft.Allergens.Any(wanted => wanted.AllergenKey == flag.AllergenKey)).ToList())
        {
            context.Remove(allergen);
            entity.Allergens.Remove(allergen);
        }

        foreach (var wanted in draft.Allergens)
        {
            if (entity.Allergens.FirstOrDefault(flag => flag.AllergenKey == wanted.AllergenKey) is { } flag)
            {
                flag.Status = wanted.Status;
                flag.Source = wanted.Source;
                flag.Citation = wanted.Citation;
            }
            else
            {
                entity.Allergens.Add(new IngredientAllergen
                {
                    IngredientId = entity.Id,
                    AllergenKey = wanted.AllergenKey,
                    Status = wanted.Status,
                    Source = wanted.Source,
                    Citation = wanted.Citation,
                });
            }
        }

        foreach (var diet in entity.Diets.Where(answer => !draft.DietAnswers.Any(wanted => wanted.DietKey == answer.DietKey)).ToList())
        {
            context.Remove(diet);
            entity.Diets.Remove(diet);
        }

        foreach (var wanted in draft.DietAnswers)
        {
            if (entity.Diets.FirstOrDefault(answer => answer.DietKey == wanted.DietKey) is { } answer)
            {
                answer.Status = wanted.Status;
                answer.Source = wanted.Source;
                answer.Citation = wanted.Citation;
            }
            else
            {
                entity.Diets.Add(new IngredientDiet
                {
                    IngredientId = entity.Id,
                    DietKey = wanted.DietKey,
                    Status = wanted.Status,
                    Source = wanted.Source,
                    Citation = wanted.Citation,
                });
            }
        }

        if (draft.Density is null)
        {
            if (entity.Density is not null)
            {
                context.Remove(entity.Density);
                entity.Density = null;
            }
        }
        else
        {
            entity.Density ??= new IngredientDensity { IngredientId = entity.Id };
            entity.Density.Grams = draft.Density.Grams;
            entity.Density.Amount = draft.Density.Amount;
            entity.Density.UnitKey = draft.Density.UnitKey;
            entity.Density.GramsPerMillilitre = draft.Density.GramsPerMillilitre;
            entity.Density.Citation = draft.Density.Citation;
        }

        foreach (var link in entity.NutritionReferences.Where(link => !draft.Nutrition.Any(wanted => wanted.Source == link.Source)).ToList())
        {
            context.Remove(link);
            entity.NutritionReferences.Remove(link);
        }

        foreach (var wanted in draft.Nutrition)
        {
            if (entity.NutritionReferences.FirstOrDefault(link => link.Source == wanted.Source) is { } link)
            {
                link.ExternalId = wanted.ExternalId;
            }
            else
            {
                entity.NutritionReferences.Add(new IngredientNutritionReference { IngredientId = entity.Id, Source = wanted.Source, ExternalId = wanted.ExternalId });
            }
        }
    }

    private void AddLookupKeys(Guid ingredientId, IReadOnlyList<LookupKeyRecord> keys)
    {
        foreach (var key in keys)
        {
            context.IngredientLookupKeys.Add(new IngredientLookupKey
            {
                Locale = key.Locale,
                Normalized = key.Normalized,
                IngredientId = ingredientId,
                Kind = key.Kind,
                Text = key.Text,
            });
        }
    }

    /// <summary>
    /// Makes <paramref name="ingredientId"/>'s words exactly <paramref name="wanted"/>: a word it keeps is updated in place,
    /// a word it drops is removed, and a word it gains is added — or handed over from one of <paramref name="mayTakeFrom"/>
    /// (a merge's source). A word another ingredient has is not taken: those are returned and nothing is changed.
    /// </summary>
    private async Task<IReadOnlyList<TakenTermRecord>> ApplyLookupKeysAsync(
        Guid ingredientId, IReadOnlyList<LookupKeyRecord> wanted, IReadOnlyCollection<Guid> mayTakeFrom, CancellationToken cancellationToken)
    {
        var taken = await TakenTermsAsync(wanted, mayTakeFrom, cancellationToken).ConfigureAwait(false);
        if (taken.Count > 0)
        {
            return taken;
        }

        var words = wanted.Select(key => key.Normalized).Distinct(StringComparer.Ordinal).ToList();
        var rows = await context.IngredientLookupKeys
            .Where(key => key.IngredientId == ingredientId || words.Contains(key.Normalized))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        foreach (var row in rows.Where(row => row.IngredientId == ingredientId
            && !wanted.Any(key => key.Locale == row.Locale && key.Normalized == row.Normalized)))
        {
            context.IngredientLookupKeys.Remove(row);
        }

        foreach (var key in wanted)
        {
            if (rows.FirstOrDefault(row => row.Locale == key.Locale && row.Normalized == key.Normalized) is { } row)
            {
                row.IngredientId = ingredientId;
                row.Kind = key.Kind;
                row.Text = key.Text;
            }
            else
            {
                context.IngredientLookupKeys.Add(new IngredientLookupKey
                {
                    Locale = key.Locale,
                    Normalized = key.Normalized,
                    IngredientId = ingredientId,
                    Kind = key.Kind,
                    Text = key.Text,
                });
            }
        }

        return [];
    }

    /// <summary>
    /// Saves, translating a lost race into what it was: another save moved the version on (stale), another ingredient
    /// took the key or a word between the check and the write. Anything else is a fault, not dressed up as a conflict.
    /// </summary>
    private async Task<IngredientWriteResult> CommitAsync(
        Ingredient entity, string? key, IReadOnlyList<LookupKeyRecord> words, IReadOnlyCollection<Guid> owners, CancellationToken cancellationToken)
    {
        try
        {
            // Every ingredient this save changes, with its event, in the same transaction (PC-141).
            await events.StageAsync(cancellationToken).ConfigureAwait(false);
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return new IngredientWriteResult(IngredientWriteStatus.Saved, ToRecord(entity));
        }
        catch (DbUpdateConcurrencyException)
        {
            context.ChangeTracker.Clear();
            return IngredientWriteResult.Of(IngredientWriteStatus.Stale);
        }
        catch (DbUpdateException)
        {
            context.ChangeTracker.Clear();
            if (key is not null && await KeyExistsAsync(key, cancellationToken).ConfigureAwait(false))
            {
                return IngredientWriteResult.Of(IngredientWriteStatus.KeyTaken);
            }

            var taken = await TakenTermsAsync(words, owners, cancellationToken).ConfigureAwait(false);
            if (taken.Count > 0)
            {
                return new IngredientWriteResult(IngredientWriteStatus.TermTaken, TakenTerms: taken);
            }

            throw;
        }
    }

    private static IngredientRecord ToRecord(Ingredient entity) => new(
        entity.Id,
        entity.Key,
        entity.Status,
        entity.MergedIntoId,
        entity.AisleKey,
        entity.Version,
        [.. entity.Names.OrderBy(name => name.Locale, StringComparer.Ordinal).Select(name => new TermRecord(name.Locale, name.Singular, name.Plural))],
        [.. entity.Synonyms.OrderBy(synonym => synonym.Locale, StringComparer.Ordinal).ThenBy(synonym => synonym.Position)
            .Select(synonym => new TermRecord(synonym.Locale, synonym.Singular, synonym.Plural))],
        [.. entity.Allergens
            .OrderBy(flag => CatalogVocabulary.Allergens.Select(term => term.Key).ToList().IndexOf(flag.AllergenKey))
            .Select(flag => new AllergenFlagRecord(flag.AllergenKey, flag.Status, flag.Source, flag.Citation))],
        entity.Density is { } density
            ? new DensityRecord(density.Grams, density.Amount, density.UnitKey, density.GramsPerMillilitre, density.Citation)
            : null,
        [.. entity.NutritionReferences.OrderBy(link => link.Source, StringComparer.Ordinal).Select(link => new NutritionLinkRecord(link.Source, link.ExternalId))],
        entity.CreatedAt,
        entity.UpdatedAt,
        [.. entity.Diets
            .OrderBy(answer => DietStatuses.Answerable.ToList().IndexOf(answer.DietKey))
            .Select(answer => new DietAnswerRecord(answer.DietKey, answer.Status, answer.Source, answer.Citation))],
        entity.Measure);
}
