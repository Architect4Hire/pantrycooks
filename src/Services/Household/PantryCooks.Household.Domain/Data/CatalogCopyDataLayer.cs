using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence.Projections;
using PantryCooks.Household.Domain.Gateways.Catalog;
using PantryCooks.Household.Domain.Managers.Catalog;

namespace PantryCooks.Household.Domain.Data;

/// <summary>Household's copy of Catalog's ingredients and aisles (RP.5.4), and the reads a list's aisles come from.</summary>
internal interface ICatalogCopyDataLayer
{
    /// <summary>Applies each update newer than what is held; how many changed something.</summary>
    Task<int> ApplyAsync(IReadOnlyCollection<CatalogIngredientUpdate> updates, CancellationToken cancellationToken);

    /// <summary>Puts every aisle's name and place as Catalog says them; how many changed.</summary>
    Task<int> ReplaceAislesAsync(IReadOnlyCollection<CatalogAisleUpdate> aisles, CancellationToken cancellationToken);

    Task<(IReadOnlyList<CatalogIngredientUpdate> Ingredients, string? Next)> ReadCatalogIngredientsAsync(
        string? after, CancellationToken cancellationToken);

    Task<IReadOnlyList<CatalogAisleUpdate>> ReadCatalogAislesAsync(CancellationToken cancellationToken);

    /// <summary>Every aisle the copy holds, in Catalog's order.</summary>
    Task<List<CatalogAisle>> AislesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The aisle each of these ingredient keys is in, a merged ingredient answering with its survivor's; a key the copy
    /// does not hold is not in the answer.
    /// </summary>
    Task<IReadOnlyDictionary<string, string?>> AislesOfAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken);

    /// <summary>
    /// The ingredient a cook chose for words they typed (RP.5.6): its key and name, a merged one answering as its
    /// survivor; null for a key the copy does not hold, a retired ingredient, and one whose name it has not been told.
    /// </summary>
    Task<(string Key, string Name)?> IngredientAsync(string key, CancellationToken cancellationToken);
}

internal sealed class CatalogCopyDataLayer(HouseholdDbContext context, ICatalogGateway catalog) : ICatalogCopyDataLayer
{
    public async Task<int> ApplyAsync(IReadOnlyCollection<CatalogIngredientUpdate> updates, CancellationToken cancellationToken)
    {
        var ids = updates.Select(update => update.Id).Distinct().ToList();
        var held = await context.CatalogIngredients.Where(ingredient => ids.Contains(ingredient.Id))
            .ToDictionaryAsync(ingredient => ingredient.Id, cancellationToken).ConfigureAwait(false);
        var changed = 0;

        foreach (var update in updates)
        {
            held.TryGetValue(update.Id, out var ingredient);
            if (!ProjectionGuard.IsNewer(ingredient?.Version, update.Version))
            {
                // A copy kept before RP.5.6 has no names: the next read of the same version fills them, and changes
                // nothing else, so an older delivery still cannot move an aisle or a state back.
                if (ingredient is { Name: null } && update.Version == ingredient.Version && update.Name is { } name)
                {
                    ingredient.Name = name;
                    changed++;
                }

                continue;
            }

            if (ingredient is null)
            {
                ingredient = new CatalogIngredient { Id = update.Id };
                context.CatalogIngredients.Add(ingredient);
                held.Add(update.Id, ingredient);
            }

            (ingredient.Key, ingredient.State, ingredient.MergedIntoId, ingredient.Version, ingredient.AisleKey, ingredient.Name) =
                (update.Key, update.State, update.MergedIntoId, update.Version, update.AisleKey, update.Name);
            changed++;
        }

        if (changed > 0)
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return changed;
    }

    public async Task<int> ReplaceAislesAsync(IReadOnlyCollection<CatalogAisleUpdate> aisles, CancellationToken cancellationToken)
    {
        var held = await context.CatalogAisles.ToDictionaryAsync(aisle => aisle.Key, cancellationToken).ConfigureAwait(false);
        var changed = 0;

        foreach (var update in aisles)
        {
            if (!held.TryGetValue(update.Key, out var aisle))
            {
                context.CatalogAisles.Add(new CatalogAisle { Key = update.Key, Name = update.Name, Position = update.Position });
                changed++;
            }
            else if (aisle.Name != update.Name || aisle.Position != update.Position)
            {
                (aisle.Name, aisle.Position) = (update.Name, update.Position);
                changed++;
            }
        }

        if (changed > 0)
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return changed;
    }

    public Task<(IReadOnlyList<CatalogIngredientUpdate> Ingredients, string? Next)> ReadCatalogIngredientsAsync(
        string? after, CancellationToken cancellationToken) => catalog.IngredientsAsync(after, cancellationToken);

    public Task<IReadOnlyList<CatalogAisleUpdate>> ReadCatalogAislesAsync(CancellationToken cancellationToken) =>
        catalog.AislesAsync(cancellationToken);

    public Task<List<CatalogAisle>> AislesAsync(CancellationToken cancellationToken) =>
        context.CatalogAisles.AsNoTracking().OrderBy(aisle => aisle.Position).ThenBy(aisle => aisle.Key).ToListAsync(cancellationToken);

    public async Task<(string Key, string Name)?> IngredientAsync(string key, CancellationToken cancellationToken)
    {
        // The newest row for the key: two deliveries out of order may briefly hold two (the index is not unique).
        var named = await context.CatalogIngredients.AsNoTracking()
            .Where(ingredient => ingredient.Key == key)
            .OrderByDescending(ingredient => ingredient.Version)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        // One step, as Catalog merges into a live ingredient only.
        if (named is { State: CatalogCopyLimits.Merged, MergedIntoId: { } survivorId })
        {
            named = await context.CatalogIngredients.AsNoTracking()
                .FirstOrDefaultAsync(ingredient => ingredient.Id == survivorId, cancellationToken).ConfigureAwait(false);
        }

        return named is { State: CatalogCopyLimits.Active, Name: { } name } ? (named.Key, name) : null;
    }

    public async Task<IReadOnlyDictionary<string, string?>> AislesOfAsync(
        IReadOnlyCollection<string> keys, CancellationToken cancellationToken)
    {
        if (keys.Count == 0)
        {
            return new Dictionary<string, string?>(StringComparer.Ordinal);
        }

        var named = await context.CatalogIngredients.AsNoTracking()
            .Where(ingredient => keys.Contains(ingredient.Key))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        // A merged ingredient is shopped for as its survivor; one step, as Catalog merges into a live ingredient only.
        var survivorIds = named.Where(ingredient => ingredient.MergedIntoId is not null).Select(ingredient => ingredient.MergedIntoId!.Value).Distinct().ToList();
        var survivors = survivorIds.Count == 0
            ? new Dictionary<Guid, string?>()
            : await context.CatalogIngredients.AsNoTracking()
                .Where(ingredient => survivorIds.Contains(ingredient.Id))
                .ToDictionaryAsync(ingredient => ingredient.Id, ingredient => ingredient.AisleKey, cancellationToken).ConfigureAwait(false);

        // Two rows under one key happen only between two deliveries out of order: the newest says it.
        return named
            .GroupBy(ingredient => ingredient.Key, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group =>
                {
                    var newest = group.OrderByDescending(ingredient => ingredient.Version).First();
                    return newest.MergedIntoId is { } survivor ? survivors.GetValueOrDefault(survivor) : newest.AisleKey;
                },
                StringComparer.Ordinal);
    }
}
