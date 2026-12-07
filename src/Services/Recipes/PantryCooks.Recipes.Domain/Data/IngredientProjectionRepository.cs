using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence.Projections;
using PantryCooks.Recipes.Domain.Managers.Ingredients;
using PantryCooks.Recipes.Domain.Managers.Parsing;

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
    /// saved. False when the projection already holds this version or a newer one.
    /// </summary>
    Task<bool> StageAsync(IngredientUpdate update, CancellationToken cancellationToken);
}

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

    public async Task<bool> StageAsync(IngredientUpdate update, CancellationToken cancellationToken)
    {
        var existing = await context.Ingredients
            .Include(ingredient => ingredient.Names)
            .Include(ingredient => ingredient.Words)
            .AsSplitQuery()
            .SingleOrDefaultAsync(ingredient => ingredient.Id == update.Id, cancellationToken).ConfigureAwait(false);

        if (!ProjectionGuard.IsNewer(existing?.Version, update.Version))
        {
            return false;
        }

        if (existing is null)
        {
            existing = new CatalogIngredient { Id = update.Id };
            context.Ingredients.Add(existing);
        }

        existing.Key = update.Key;
        existing.State = update.State;
        existing.MergedIntoId = update.MergedIntoId;
        existing.Version = update.Version;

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

        return true;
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
}
