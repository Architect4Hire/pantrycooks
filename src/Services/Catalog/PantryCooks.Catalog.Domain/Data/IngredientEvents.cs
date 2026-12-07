using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Managers.Ingredients;

namespace PantryCooks.Catalog.Domain.Data;

/// <summary>
/// Puts a <c>Catalog.IngredientChanged.v1</c> in the outbox for every ingredient the save about to happen creates or
/// changes (RP.1.8, PC-141): called by the ingredient repository immediately before each of its
/// <c>SaveChanges</c>, so the events commit — or roll back — with the rows they describe
/// (<c>.claude/rules/messaging.md</c>, "Publishing").
/// </summary>
/// <remarks>
/// <para>
/// One hook rather than a line in every write, because a write changes more ingredients than the one it is about: a
/// merge changes its source, its target and every ingredient already merged into the source, and the starter load
/// adds hundreds. Reading what is about to be saved from the change tracker is the one place none of them can be
/// forgotten — a new kind of write gets its event without anyone remembering to add one.
/// </para>
/// <para>
/// Each event carries the ingredient's words as they will stand after the save: its rows are brought into the
/// tracker first, and a row already tracked keeps its pending change, so a word handed from a merge's source to its
/// target is counted under the target and under nothing else.
/// </para>
/// </remarks>
internal interface IIngredientEvents
{
    /// <summary>Stages one event per ingredient added or changed in the context. Does not save.</summary>
    Task StageAsync(CancellationToken cancellationToken);
}

internal sealed class IngredientEvents(CatalogDbContext context, IOutbox outbox) : IIngredientEvents
{
    public async Task StageAsync(CancellationToken cancellationToken)
    {
        var changed = context.ChangeTracker.Entries<Ingredient>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified)
            .Select(entry => entry.Entity)
            .ToList();

        if (changed.Count == 0)
        {
            return;
        }

        var ids = changed.Select(ingredient => ingredient.Id).ToList();

        await context.IngredientLookupKeys.Where(key => ids.Contains(key.IngredientId))
            .LoadAsync(cancellationToken).ConfigureAwait(false);
        await context.IngredientNames.Where(name => ids.Contains(name.IngredientId))
            .LoadAsync(cancellationToken).ConfigureAwait(false);

        var words = context.ChangeTracker.Entries<IngredientLookupKey>()
            .Where(entry => entry.State is not (EntityState.Deleted or EntityState.Detached))
            .Select(entry => entry.Entity)
            .ToLookup(key => key.IngredientId);

        var names = context.ChangeTracker.Entries<IngredientName>()
            .Where(entry => entry.State is not (EntityState.Deleted or EntityState.Detached))
            .Select(entry => entry.Entity)
            .ToLookup(name => name.IngredientId);

        foreach (var ingredient in changed)
        {
            outbox.Enqueue(ToEvent(ingredient, names[ingredient.Id], words[ingredient.Id]));
        }
    }

    internal static IngredientChangedV1 ToEvent(
        Ingredient ingredient, IEnumerable<IngredientName> names, IEnumerable<IngredientLookupKey> words) => new(
        ingredient.Id,
        ingredient.Key,
        ingredient.Status,
        ingredient.Status == IngredientStatuses.Merged ? ingredient.MergedIntoId : null,
        ingredient.Version,
        [.. names.OrderBy(name => name.Locale, StringComparer.Ordinal)
            .Select(name => new IngredientNameV1(name.Locale, name.Singular, name.Plural))],

        // A merged ingredient's words went to its survivor; any left behind are not offered under it.
        ingredient.Status == IngredientStatuses.Merged
            ? []
            : [.. words.OrderBy(word => word.Locale, StringComparer.Ordinal)
                .ThenBy(word => word.Normalized, StringComparer.Ordinal)
                .Select(word => new IngredientWordV1(word.Locale, word.Normalized, word.Kind))]);
}
