using Microsoft.EntityFrameworkCore;
using PantryCooks.Household.Domain.Managers.Stores;

namespace PantryCooks.Household.Domain.Data;

internal enum ChooseStoreOutcome
{
    Done,
    ListNotFound,
    StoreNotFound,
}

internal enum StoreWriteOutcome
{
    Done,
    NotFound,
    NameTaken,
    Changed,
    Full,
}

/// <summary>
/// The household's stores and the order each walks its aisles in (SL-04, RP.5.4), inside the household the request entered.
/// Every write takes the household's row first, as every change to a household does, so two people adding a store or
/// reordering one wait for each other rather than both passing a check.
/// </summary>
internal interface IStoreDataLayer
{
    /// <summary>The household's stores, by name, each with its own order of aisle keys.</summary>
    Task<List<(Store Store, List<string> Order)>> ListAsync(CancellationToken cancellationToken);

    Task<(Store Store, List<string> Order)?> FindAsync(Guid storeId, CancellationToken cancellationToken);

    Task<StoreWriteOutcome> CreateAsync(Store store, CancellationToken cancellationToken);

    /// <summary>Renames the store and, when <paramref name="order"/> is given, replaces its order; null keeps the order.</summary>
    Task<StoreWriteOutcome> UpdateAsync(
        Guid householdId, Guid storeId, int version, string name, IReadOnlyList<string>? order, CancellationToken cancellationToken);

    /// <summary>
    /// Sets the store a list is being shopped at, or none (RP.5.4), under the household's row, so the store a list names
    /// cannot be taken away between the check and the write.
    /// </summary>
    Task<ChooseStoreOutcome> ChooseAsync(Guid householdId, Guid listId, Guid? storeId, CancellationToken cancellationToken);

    /// <summary>Deletes the store and its order, and a list being shopped at it goes back to Catalog's order.</summary>
    Task<bool> DeleteAsync(Guid householdId, Guid storeId, CancellationToken cancellationToken);
}

internal sealed class StoreDataLayer(HouseholdDbContext context, IHouseholdTransactions transactions) : IStoreDataLayer
{
    public async Task<List<(Store Store, List<string> Order)>> ListAsync(CancellationToken cancellationToken)
    {
        var stores = await context.Stores.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var aisles = (await context.StoreAisles.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(aisle => aisle.StoreId);

        return [.. stores
            .OrderBy(store => store.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(store => store.CreatedAt)
            .Select(store => (store, aisles[store.Id].OrderBy(aisle => aisle.Position).Select(aisle => aisle.AisleKey).ToList()))];
    }

    public async Task<(Store Store, List<string> Order)?> FindAsync(Guid storeId, CancellationToken cancellationToken)
    {
        var store = await context.Stores.AsNoTracking().SingleOrDefaultAsync(row => row.Id == storeId, cancellationToken).ConfigureAwait(false);
        if (store is null)
        {
            return null;
        }

        var order = await context.StoreAisles.AsNoTracking()
            .Where(aisle => aisle.StoreId == storeId)
            .OrderBy(aisle => aisle.Position)
            .Select(aisle => aisle.AisleKey)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return (store, order);
    }

    public async Task<StoreWriteOutcome> CreateAsync(Store store, CancellationToken cancellationToken)
    {
        var outcome = StoreWriteOutcome.NotFound;
        await transactions.RunAsync(async ct =>
        {
            if (!await LockAsync(store.HouseholdId, ct).ConfigureAwait(false))
            {
                outcome = StoreWriteOutcome.NotFound;
                return false;
            }

            var names = await context.Stores.Select(row => row.Name).ToListAsync(ct).ConfigureAwait(false);
            if (names.Count >= StoreLimits.MaxStores)
            {
                outcome = StoreWriteOutcome.Full;
                return false;
            }

            if (names.Any(name => string.Equals(name, store.Name, StringComparison.OrdinalIgnoreCase)))
            {
                outcome = StoreWriteOutcome.NameTaken;
                return false;
            }

            context.Stores.Add(store);
            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            outcome = StoreWriteOutcome.Done;
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return outcome;
    }

    public async Task<StoreWriteOutcome> UpdateAsync(
        Guid householdId, Guid storeId, int version, string name, IReadOnlyList<string>? order, CancellationToken cancellationToken)
    {
        var outcome = StoreWriteOutcome.NotFound;
        await transactions.RunAsync(async ct =>
        {
            if (!await LockAsync(householdId, ct).ConfigureAwait(false)
                || await context.Stores.SingleOrDefaultAsync(row => row.Id == storeId, ct).ConfigureAwait(false) is not { } store)
            {
                outcome = StoreWriteOutcome.NotFound;
                return false;
            }

            if (store.Version != version)
            {
                outcome = StoreWriteOutcome.Changed;
                return false;
            }

            if (await context.Stores.AnyAsync(row => row.Id != storeId && row.Name.ToLower() == name.ToLower(), ct).ConfigureAwait(false))
            {
                outcome = StoreWriteOutcome.NameTaken;
                return false;
            }

            if (order is not null)
            {
                await context.StoreAisles.Where(aisle => aisle.StoreId == storeId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
                context.StoreAisles.AddRange(order.Select((key, position) => new StoreAisle
                {
                    StoreId = storeId,
                    HouseholdId = householdId,
                    AisleKey = key,
                    Position = position,
                }));
            }

            (store.Name, store.Version) = (name, store.Version + 1);
            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            outcome = StoreWriteOutcome.Done;
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return outcome;
    }

    public Task<bool> DeleteAsync(Guid householdId, Guid storeId, CancellationToken cancellationToken) =>
        transactions.RunAsync(async ct =>
        {
            if (!await LockAsync(householdId, ct).ConfigureAwait(false)
                || !await context.Stores.AnyAsync(row => row.Id == storeId, ct).ConfigureAwait(false))
            {
                return false;
            }

            await context.ShoppingLists.Where(list => list.StoreId == storeId)
                .ExecuteUpdateAsync(set => set.SetProperty(list => list.StoreId, (Guid?)null), ct).ConfigureAwait(false);
            await context.StoreAisles.Where(aisle => aisle.StoreId == storeId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
            await context.Stores.Where(row => row.Id == storeId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken);

    public async Task<ChooseStoreOutcome> ChooseAsync(Guid householdId, Guid listId, Guid? storeId, CancellationToken cancellationToken)
    {
        var outcome = ChooseStoreOutcome.ListNotFound;
        await transactions.RunAsync(async ct =>
        {
            // The household's row first, as a store's deletion takes it, so a store cannot go between the check and the write.
            if (!await LockAsync(householdId, ct).ConfigureAwait(false))
            {
                return false;
            }

            if (storeId is { } id && !await context.Stores.AnyAsync(row => row.Id == id, ct).ConfigureAwait(false))
            {
                outcome = ChooseStoreOutcome.StoreNotFound;
                return false;
            }

            var chosen = await context.ShoppingLists.Where(list => list.Id == listId)
                .ExecuteUpdateAsync(set => set.SetProperty(list => list.StoreId, storeId), ct).ConfigureAwait(false);
            outcome = chosen == 1 ? ChooseStoreOutcome.Done : ChooseStoreOutcome.ListNotFound;
            return chosen == 1;
        }, cancellationToken).ConfigureAwait(false);

        return outcome;
    }

    /// <summary>The household's row, taken for the rest of the transaction; false when it is not there.</summary>
    private async Task<bool> LockAsync(Guid householdId, CancellationToken cancellationToken) =>
        await context.Households
            .Where(household => household.Id == householdId)
            .ExecuteUpdateAsync(set => set.SetProperty(household => household.MemberCount, household => household.MemberCount), cancellationToken)
            .ConfigureAwait(false) == 1;
}
