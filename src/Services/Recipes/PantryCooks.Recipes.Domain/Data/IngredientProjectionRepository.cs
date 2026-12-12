using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence.Projections;
using PantryCooks.Recipes.Domain.Managers.Ingredients;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Tags;

namespace PantryCooks.Recipes.Domain.Data;

/// <summary>
/// The projection of Catalog's canonical ingredients (RP.1.8, PC-141): the words a line's forms are looked up by, the
/// ingredient a confirmation names by key, the name a page shows, and the writes an event or the backfill makes. A
/// write is staged here and committed by the DataLayer.
/// </summary>
internal interface IIngredientProjectionRepository
{
    /// <summary>Every ingredient each form means in <paramref name="locale"/>, with its state; a form none has is absent.</summary>
    Task<Dictionary<string, IReadOnlyList<WordHit>>> FindWordsAsync(
        string locale, IReadOnlyCollection<string> forms, CancellationToken cancellationToken);

    /// <summary>The projected ingredient with <paramref name="key"/>, in any state, or null.</summary>
    Task<(Guid Id, string State)?> FindByKeyAsync(string key, CancellationToken cancellationToken);

    /// <summary>
    /// How a page names each of <paramref name="ids"/>: a merged ingredient as its survivor, by the default locale's
    /// singular, falling back to its key. An id the projection has not heard of is absent.
    /// </summary>
    Task<Dictionary<Guid, IngredientRef>> DescribeAsync(
        IReadOnlyCollection<Guid> ids, string locale, CancellationToken cancellationToken);

    /// <summary>
    /// Stages <paramref name="update"/> when it is newer than the row it would replace, or when there is none. Not
    /// saved. Not applied when the projection already holds this version or a newer one.
    /// </summary>
    Task<IngredientStage> StageAsync(IngredientUpdate update, CancellationToken cancellationToken);
}

/// <summary>What staging one ingredient did.</summary>
/// <param name="Applied">Whether the row was written: false when the projection already held this version or a newer one.</param>
/// <param name="FactsChanged">
/// Whether what a recipe's tags are worked out from has moved (RP.1.16, PC-197): an allergen or diet answer added,
/// changed or taken away, the ingredient's answers arriving for the first time, or the ingredient being merged into
/// another, whose answers its lines are then judged by. False for a row written for the first time, which no
/// published recipe's trusted parse can yet name.
/// </param>
public readonly record struct IngredientStage(bool Applied, bool FactsChanged);

internal sealed class IngredientProjectionRepository(RecipesDbContext context) : IIngredientProjectionRepository
{
    public async Task<Dictionary<string, IReadOnlyList<WordHit>>> FindWordsAsync(
        string locale, IReadOnlyCollection<string> forms, CancellationToken cancellationToken)
    {
        if (forms.Count == 0)
        {
            return new Dictionary<string, IReadOnlyList<WordHit>>(StringComparer.Ordinal);
        }

        var wanted = forms.ToList();

        var rows = await (
                from word in context.IngredientWords.AsNoTracking()
                where word.Locale == locale && wanted.Contains(word.Form)
                join ingredient in context.Ingredients.AsNoTracking() on word.IngredientId equals ingredient.Id
                select new { word.Form, ingredient.Id, ingredient.State })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return rows
            .GroupBy(row => row.Form, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<WordHit>)[.. group.Select(row => new WordHit(row.Id, row.State))],
                StringComparer.Ordinal);
    }

    public async Task<(Guid Id, string State)?> FindByKeyAsync(string key, CancellationToken cancellationToken)
    {
        var found = await context.Ingredients.AsNoTracking()
            .Where(ingredient => ingredient.Key == key)
            .Select(ingredient => new { ingredient.Id, ingredient.State })
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        return found is null ? null : (found.Id, found.State);
    }

    public Task<Dictionary<Guid, IngredientRef>> DescribeAsync(
        IReadOnlyCollection<Guid> ids, string locale, CancellationToken cancellationToken) =>
        IngredientDescriptions.DescribeAsync(context, ids, locale, cancellationToken);

    public async Task<IngredientStage> StageAsync(IngredientUpdate update, CancellationToken cancellationToken)
    {
        var existing = await context.Ingredients
            .Include(ingredient => ingredient.Names)
            .Include(ingredient => ingredient.Words)
            .Include(ingredient => ingredient.Allergens)
            .Include(ingredient => ingredient.Diets)
            .AsSplitQuery()
            .SingleOrDefaultAsync(ingredient => ingredient.Id == update.Id, cancellationToken).ConfigureAwait(false);

        // Newer, or the same version now with Catalog's answers when the row was written without them (RP.1.9): a
        // message from before the answers, or a row this service held before it learned to keep them.
        var catchesUpOnFacts = existing is { HasFacts: false } && existing.Version == update.Version && update.HasFacts;

        // And the same for the measures (RP.2.2, PC-236): a row written before Catalog published them takes them from a
        // later copy of the same version, so a conversion does not wait for the ingredient's next change.
        var catchesUpOnMeasures = existing is { HasMeasures: false } && existing.Version == update.Version && update.HasMeasures;
        if (!ProjectionGuard.IsNewer(existing?.Version, update.Version) && !catchesUpOnFacts && !catchesUpOnMeasures)
        {
            return new IngredientStage(Applied: false, FactsChanged: false);
        }

        // Read before anything is written: what a recipe's diet tags and allergen flags rest on, as the projection
        // holds it now, so a change to it can be told from a rename or a new word (RP.1.16, PC-197).
        var factsChanged = existing is not null && MovesTags(existing, update);

        if (existing is null)
        {
            existing = new CatalogIngredient { Id = update.Id };
            context.Ingredients.Add(existing);
        }

        existing.Key = update.Key;
        existing.State = update.State;
        existing.MergedIntoId = update.MergedIntoId;
        existing.Version = update.Version;

        // A message that does not carry the answers leaves none: nothing known is not confirmed, which is safe, where
        // keeping an older version's answers could be wrong.
        existing.HasFacts = update.HasFacts;

        // As with the answers: a message without measures leaves none, which converts nothing by a density it lacks.
        existing.HasMeasures = update.HasMeasures;
        existing.DensityGrams = update.Measures?.DensityGrams;
        existing.DensityAmount = update.Measures?.DensityAmount;
        existing.DensityUnit = update.Measures?.DensityUnit;
        existing.Measure = update.Measures?.Measure;

        var allergens = (update.Allergens ?? []).ToDictionary(flag => flag.Allergen, flag => flag.Status, StringComparer.Ordinal);
        foreach (var allergen in existing.Allergens.ToList())
        {
            if (allergens.Remove(allergen.Allergen, out var status))
            {
                allergen.Status = status;
            }
            else
            {
                existing.Allergens.Remove(allergen);
            }
        }

        foreach (var (allergen, status) in allergens)
        {
            existing.Allergens.Add(new CatalogIngredientAllergen { IngredientId = update.Id, Allergen = allergen, Status = status });
        }

        var diets = (update.Diets ?? []).ToDictionary(answer => answer.Diet, answer => answer.Status, StringComparer.Ordinal);
        foreach (var diet in existing.Diets.ToList())
        {
            if (diets.Remove(diet.Diet, out var status))
            {
                diet.Status = status;
            }
            else
            {
                existing.Diets.Remove(diet);
            }
        }

        foreach (var (diet, status) in diets)
        {
            existing.Diets.Add(new CatalogIngredientDiet { IngredientId = update.Id, Diet = diet, Status = status });
        }

        var names = update.Names.ToDictionary(name => name.Locale, StringComparer.Ordinal);
        foreach (var name in existing.Names.ToList())
        {
            if (names.Remove(name.Locale, out var wanted))
            {
                name.Singular = wanted.Singular;
                name.Plural = wanted.Plural;
            }
            else
            {
                existing.Names.Remove(name);
            }
        }

        foreach (var name in names.Values)
        {
            existing.Names.Add(new CatalogIngredientName
            {
                IngredientId = update.Id,
                Locale = name.Locale,
                Singular = name.Singular,
                Plural = name.Plural,
            });
        }

        var words = update.Words.ToDictionary(word => (word.Locale, word.Form));
        foreach (var word in existing.Words.ToList())
        {
            if (words.Remove((word.Locale, word.Form), out var wanted))
            {
                word.Kind = wanted.Kind;
            }
            else
            {
                existing.Words.Remove(word);
            }
        }

        foreach (var word in words.Values)
        {
            existing.Words.Add(new CatalogIngredientWord
            {
                IngredientId = update.Id,
                Locale = word.Locale,
                Form = word.Form,
                Kind = word.Kind,
            });
        }

        return new IngredientStage(Applied: true, factsChanged);
    }

    /// <summary>
    /// Whether <paramref name="update"/> moves what a recipe's tags are computed from (RP.1.9's facts): the answers
    /// themselves, whether there are any at all, or the survivor a merged ingredient's lines are judged by.
    /// </summary>
    private static bool MovesTags(CatalogIngredient existing, IngredientUpdate update)
    {
        static bool Same(
            IEnumerable<KeyValuePair<string, string>> held, IReadOnlyList<(string Key, string Status)>? arriving)
        {
            var now = held.ToDictionary(fact => fact.Key, fact => fact.Value, StringComparer.Ordinal);
            var next = (arriving ?? []).ToDictionary(fact => fact.Key, fact => fact.Status, StringComparer.Ordinal);

            return now.Count == next.Count
                && now.All(fact => next.TryGetValue(fact.Key, out var status)
                    && string.Equals(status, fact.Value, StringComparison.Ordinal));
        }

        return existing.HasFacts != update.HasFacts
            || existing.MergedIntoId != update.MergedIntoId
            || !Same(
                existing.Allergens.Select(flag => KeyValuePair.Create(flag.Allergen, flag.Status)),
                update.Allergens?.Select(flag => (flag.Allergen, flag.Status)).ToList())
            || !Same(
                existing.Diets.Select(answer => KeyValuePair.Create(answer.Diet, answer.Status)),
                update.Diets?.Select(answer => (answer.Diet, answer.Status)).ToList());
    }
}

/// <summary>
/// How a page names the ingredients lines store, from the projection: one query shape, used by the recipe reads and
/// the review queue alike.
/// </summary>
internal static class IngredientDescriptions
{
    public static async Task<Dictionary<Guid, IngredientRef>> DescribeAsync(
        RecipesDbContext context, IReadOnlyCollection<Guid> ids, string locale, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var wanted = ids.ToList();
        var rows = await context.Ingredients.AsNoTracking()
            .Where(ingredient => wanted.Contains(ingredient.Id))
            .Select(ingredient => new { ingredient.Id, ingredient.MergedIntoId })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        // A merged ingredient answers as the one it was merged into, which Catalog keeps to one step (PC-59).
        var shown = rows.ToDictionary(row => row.Id, row => row.MergedIntoId ?? row.Id);
        var shownIds = shown.Values.Distinct().ToList();

        var described = await context.Ingredients.AsNoTracking()
            .Where(ingredient => shownIds.Contains(ingredient.Id))
            .Select(ingredient => new
            {
                ingredient.Id,
                ingredient.Key,
                Name = ingredient.Names.Where(name => name.Locale == locale).Select(name => name.Singular).FirstOrDefault(),
            })
            .ToDictionaryAsync(row => row.Id, cancellationToken).ConfigureAwait(false);

        var result = new Dictionary<Guid, IngredientRef>();
        foreach (var (id, shownId) in shown)
        {
            if (described.TryGetValue(shownId, out var row))
            {
                result[id] = new IngredientRef(id, row.Key, row.Name ?? row.Key);
            }
        }

        return result;
    }

    /// <summary>
    /// What the projection knows about each of <paramref name="ids"/> (RP.1.9): a merged ingredient's facts are its
    /// survivor's, which took them over. An id the projection has not heard of is absent — nothing known.
    /// </summary>
    public static async Task<Dictionary<Guid, IngredientFactsRecord>> FactsAsync(
        RecipesDbContext context, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var wanted = ids.ToList();
        var survivors = await context.Ingredients.AsNoTracking()
            .Where(ingredient => wanted.Contains(ingredient.Id))
            .Select(ingredient => new { ingredient.Id, ShownId = ingredient.MergedIntoId ?? ingredient.Id })
            .ToDictionaryAsync(row => row.Id, row => row.ShownId, cancellationToken).ConfigureAwait(false);

        var shownIds = survivors.Values.Distinct().ToList();
        var rows = await context.Ingredients.AsNoTracking()
            .Where(ingredient => shownIds.Contains(ingredient.Id))
            .Include(ingredient => ingredient.Allergens)
            .Include(ingredient => ingredient.Diets)
            .AsSplitQuery()
            .ToDictionaryAsync(ingredient => ingredient.Id, cancellationToken).ConfigureAwait(false);

        var facts = new Dictionary<Guid, IngredientFactsRecord>();
        foreach (var (id, shownId) in survivors)
        {
            if (rows.TryGetValue(shownId, out var row))
            {
                facts[id] = new IngredientFactsRecord(
                    row.HasFacts,
                    row.Allergens.ToDictionary(flag => flag.Allergen, flag => flag.Status, StringComparer.Ordinal),
                    row.Diets.ToDictionary(answer => answer.Diet, answer => answer.Status, StringComparer.Ordinal),
                    new IngredientMeasureFacts(
                        row.DensityGrams is { } grams && row.DensityAmount is { } amount && row.DensityUnit is { } unit
                            ? new DensityFact(grams, amount, unit)
                            : null,
                        row.Measure));
            }
        }

        return facts;
    }
}
