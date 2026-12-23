using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Household.Domain.Managers.Catalog;

namespace PantryCooks.Household.Domain.Managers.Stores;

/// <summary>A new store, by the name the household calls it.</summary>
public sealed record CreateStoreViewModel(string? Name);

/// <summary>
/// A store's name and the order its aisles are walked in (RP.5.4). <paramref name="Aisles"/> names aisles by Catalog's
/// key, first to last, and replaces the order; any it leaves out follow, in Catalog's order. Omitted, the order is kept as
/// it is, so a rename never loses one. <paramref name="Version"/> is the one the page read, so two people reordering one
/// store cannot overwrite each other unawares.
/// </summary>
public sealed record UpdateStoreViewModel(string? Name, IReadOnlyList<string>? Aisles, int? Version);

/// <summary>The store a list is being shopped at, or null for none: Catalog's order.</summary>
public sealed record ChooseStoreViewModel(Guid? StoreId);

/// <summary>An aisle, by Catalog's key and name.</summary>
public sealed record AisleServiceModel(string Key, string Name);

/// <param name="Aisles">Every aisle, in the order this store is walked: its own order, then any it has not placed.</param>
public sealed record StoreServiceModel(Guid Id, string Name, int Version, IReadOnlyList<AisleServiceModel> Aisles);

/// <param name="Stores">The household's stores, by name.</param>
/// <param name="CatalogOrder">Every aisle in Catalog's own order: a list with no store, and a new store, start here.</param>
/// <param name="MaxStores">How many stores a household keeps.</param>
public sealed record StoresServiceModel(
    IReadOnlyList<StoreServiceModel> Stores, IReadOnlyList<AisleServiceModel> CatalogOrder, int MaxStores);

/// <summary>The store a list is being shopped at.</summary>
public sealed record ShoppingListStoreServiceModel(Guid Id, string Name);

public static class StoreErrorCodes
{
    public const string NotFound = "household.store.not_found";

    public const string Invalid = "household.store.invalid";

    /// <summary>Another of the household's stores has that name already. A different name succeeds; the same never will.</summary>
    [RetryAdvice(ProblemRetry.None)]
    public const string NameTaken = "household.store.name_taken.conflict";

    /// <summary>Somebody changed the store since the page read it.</summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string Changed = "household.store.changed.conflict";

    public const string Full = "household.store.full.unprocessable";

    /// <summary>
    /// Household has not read Catalog's aisles yet, so an order cannot be checked: the same request will succeed once it
    /// has, and the cook is not told they named an aisle wrongly (RP.5.4).
    /// </summary>
    public const string AislesUnavailable = "household.aisles.unavailable";
}

/// <summary>
/// The order a list's aisles are walked in (RP.5.4): a store's own order first, then every aisle it has not placed in
/// Catalog's order. "Other" is always there, even before the copy of Catalog's aisles is filled, so nothing is hidden.
/// </summary>
internal static class AisleOrder
{
    public static IReadOnlyList<AisleServiceModel> Of(IReadOnlyList<CatalogAisle> catalog, IReadOnlyList<string> storeOrder)
    {
        var known = catalog.OrderBy(aisle => aisle.Position).ThenBy(aisle => aisle.Key, StringComparer.Ordinal).ToList();
        if (known.All(aisle => aisle.Key != CatalogCopyLimits.OtherAisle))
        {
            known.Add(new CatalogAisle { Key = CatalogCopyLimits.OtherAisle, Name = CatalogCopyLimits.OtherAisleName, Position = int.MaxValue });
        }

        var byKey = known.ToDictionary(aisle => aisle.Key, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var order = new List<AisleServiceModel>(known.Count);

        foreach (var key in storeOrder.Concat(known.Select(aisle => aisle.Key)))
        {
            if (byKey.TryGetValue(key, out var aisle) && seen.Add(key))
            {
                order.Add(new AisleServiceModel(aisle.Key, aisle.Name));
            }
        }

        return order;
    }

    /// <summary>The aisle a line goes in: its ingredient's, when the copy knows one that is on the list; otherwise "other".</summary>
    public static string For(string? ingredientKey, IReadOnlyDictionary<string, string?> aisleOfIngredient, IReadOnlyList<AisleServiceModel> order) =>
        ingredientKey is not null
        && aisleOfIngredient.TryGetValue(ingredientKey, out var aisle)
        && aisle is not null
        && order.Any(known => known.Key == aisle)
            ? aisle
            : CatalogCopyLimits.OtherAisle;
}
