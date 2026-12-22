using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Household.Domain.Data;
using PantryCooks.Household.Domain.Managers.Catalog;
using PantryCooks.Household.Domain.Managers.Stores;
using PantryCooks.Household.Domain.Managers.Tenancy;

namespace PantryCooks.Household.Domain.Business;

/// <summary>
/// The household's stores and their aisle orders (SL-04, RP.5.4). Anybody in the household may add one, reorder it,
/// rename it or take it away, as they may the list itself: a shared shop is what a household is for.
/// </summary>
internal interface IStoreBusiness
{
    Task<OperationResult<StoresServiceModel>> ListAsync(CancellationToken cancellationToken);

    Task<OperationResult<StoreServiceModel>> CreateAsync(CreateStoreViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<StoreServiceModel>> UpdateAsync(Guid storeId, UpdateStoreViewModel input, CancellationToken cancellationToken);

    Task<OperationResult> DeleteAsync(Guid storeId, CancellationToken cancellationToken);
}

internal sealed class StoreBusiness(
    IStoreDataLayer stores, ICatalogCopyDataLayer catalog, HouseholdContext household, IClock clock) : IStoreBusiness
{
    public async Task<OperationResult<StoresServiceModel>> ListAsync(CancellationToken cancellationToken)
    {
        var aisles = await catalog.AislesAsync(cancellationToken).ConfigureAwait(false);
        var held = await stores.ListAsync(cancellationToken).ConfigureAwait(false);

        return new StoresServiceModel(
            [.. held.Select(row => ToModel(row.Store, row.Order, aisles))],
            AisleOrder.Of(aisles, []),
            StoreLimits.MaxStores);
    }

    public async Task<OperationResult<StoreServiceModel>> CreateAsync(CreateStoreViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (Name(input.Name) is not { } name)
        {
            return NameInvalid();
        }

        var scope = household.Require();
        var store = new Store
        {
            Id = Guid.CreateVersion7(clock.UtcNow), HouseholdId = scope.HouseholdId, Name = name, CreatedAt = clock.UtcNow,
        };

        return await stores.CreateAsync(store, cancellationToken).ConfigureAwait(false) switch
        {
            StoreWriteOutcome.Done => ToModel(store, [], await catalog.AislesAsync(cancellationToken).ConfigureAwait(false)),
            StoreWriteOutcome.Full => OperationError.Of(
                StoreErrorCodes.Full, $"A household keeps at most {StoreLimits.MaxStores} stores. Take one away first."),
            StoreWriteOutcome.NameTaken => NameTaken(),
            _ => NotFound(),
        };
    }

    public async Task<OperationResult<StoreServiceModel>> UpdateAsync(
        Guid storeId, UpdateStoreViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var aisles = await catalog.AislesAsync(cancellationToken).ConfigureAwait(false);
        var known = AisleOrder.Of(aisles, []).Select(aisle => aisle.Key).ToHashSet(StringComparer.Ordinal);
        var order = input.Aisles?.ToList();

        // Until Catalog's aisles have been read, no order can be checked; that is not the cook's mistake.
        if (order is { Count: > 0 } && aisles.Count == 0)
        {
            return OperationError.Of(
                StoreErrorCodes.AislesUnavailable, "The aisles are not here yet. Nothing was changed; try again in a moment.");
        }

        var problems = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (Name(input.Name) is not { } name)
        {
            problems["name"] = [NameRule];
            name = string.Empty;
        }

        if (order is not null
            && (order.Distinct(StringComparer.Ordinal).Count() != order.Count || order.Any(key => !known.Contains(key))))
        {
            problems["aisles"] = ["Name each aisle once, from the aisles the list knows."];
        }

        if (input.Version is not > 0)
        {
            problems["version"] = ["Say which version of the store this changes."];
        }

        if (problems.Count > 0)
        {
            return new OperationError(StoreErrorCodes.Invalid, "Check what was sent.", problems);
        }

        var scope = household.Require();
        switch (await stores.UpdateAsync(scope.HouseholdId, storeId, input.Version!.Value, name, order, cancellationToken).ConfigureAwait(false))
        {
            case StoreWriteOutcome.Changed:
                return OperationError.Of(
                    StoreErrorCodes.Changed, "Somebody changed this store a moment ago. Open it again to see their order.");
            case StoreWriteOutcome.NameTaken:
                return NameTaken();
            case StoreWriteOutcome.NotFound:
                return NotFound();
        }

        var saved = await stores.FindAsync(storeId, cancellationToken).ConfigureAwait(false);
        return saved is { } row ? ToModel(row.Store, row.Order, aisles) : NotFound();
    }

    public async Task<OperationResult> DeleteAsync(Guid storeId, CancellationToken cancellationToken) =>
        await stores.DeleteAsync(household.Require().HouseholdId, storeId, cancellationToken).ConfigureAwait(false)
            ? OperationResult.Success
            : NotFound();

    private const string NameRule = "Give the store a name of at most 60 characters.";

    /// <summary>The name as it will be kept: trimmed, its runs of space one space; null when there is none, or too long.</summary>
    internal static string? Name(string? name)
    {
        var tidy = string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return tidy.Length is > 0 and <= StoreLimits.Name ? tidy : null;
    }

    private static StoreServiceModel ToModel(Store store, IReadOnlyList<string> order, IReadOnlyList<CatalogAisle> aisles) =>
        new(store.Id, store.Name, store.Version, AisleOrder.Of(aisles, order));

    private static OperationError NameInvalid() => new(
        StoreErrorCodes.Invalid,
        "Check what was sent.",
        new Dictionary<string, string[]>(StringComparer.Ordinal) { ["name"] = [NameRule] });

    private static OperationError NameTaken() => new(
        StoreErrorCodes.NameTaken,
        "The household has a store by that name already.",
        new Dictionary<string, string[]>(StringComparer.Ordinal) { ["name"] = ["Choose a name no other store has."] });

    private static OperationError NotFound() =>
        OperationError.Of(StoreErrorCodes.NotFound, "There is no such store in this household.");
}
