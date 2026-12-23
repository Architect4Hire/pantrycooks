using Microsoft.EntityFrameworkCore;
using PantryCooks.Household.Domain.Managers.ShoppingLists;

namespace PantryCooks.Household.Domain.Data;

/// <summary>How a list's own write ended (RP.5.5).</summary>
internal enum ListWriteOutcome
{
    Done,
    NotFound,
    NameTaken,
    Full,

    /// <summary>The household's only list, which stays (PC-439).</summary>
    Last,
}

internal enum AddLinesOutcome
{
    Added,
    ListNotFound,
    Full,
}

/// <summary>
/// The household's shopping lists and their lines. Everything here is read and written inside the household the request
/// entered, by the context's own filter: no query names a household.
/// </summary>
internal interface IShoppingListDataLayer
{
    /// <summary>The household's lists, oldest first, with the one it has made if it had none.</summary>
    Task<IReadOnlyList<ShoppingList>> EnsureListsAsync(Guid householdId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Every line of every list in the household, oldest first.</summary>
    Task<List<ShoppingListLine>> HouseholdLinesAsync(CancellationToken cancellationToken);

    Task<ShoppingList?> FindAsync(Guid listId, CancellationToken cancellationToken);

    /// <summary>The list's lines, oldest first.</summary>
    Task<List<ShoppingListLine>> LinesAsync(Guid listId, CancellationToken cancellationToken);

    /// <summary>
    /// What each of the household's people is called here, by their account (PC-410, RP.5.7): what a line's "added by"
    /// says. Somebody who has left, and an account that is gone, are in nobody's list and are named nowhere.
    /// </summary>
    Task<Dictionary<Guid, string>> MemberNamesAsync(CancellationToken cancellationToken);

    /// <summary>Adds the lines, if the list is still there and has room for all of them.</summary>
    Task<AddLinesOutcome> AddAsync(Guid listId, IReadOnlyList<ShoppingListLine> lines, CancellationToken cancellationToken);

    /// <summary>Ticks a line or puts it back. A line ticked twice keeps the first tick. False when there is no such line.</summary>
    Task<bool> CheckAsync(
        Guid listId, Guid lineId, bool check, Guid accountId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<bool> RemoveAsync(Guid listId, Guid lineId, CancellationToken cancellationToken);

    /// <summary>Ticks those of the lines still on the list, or puts them back; how many were there.</summary>
    Task<int> CheckManyAsync(
        Guid listId, IReadOnlyCollection<Guid> lineIds, bool check, Guid accountId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Takes those of the lines still on the list off it; how many were there.</summary>
    Task<int> RemoveManyAsync(Guid listId, IReadOnlyCollection<Guid> lineIds, CancellationToken cancellationToken);

    /// <summary>A new list, if the household has room and no list by that name, ignoring case (RP.5.5).</summary>
    Task<ListWriteOutcome> CreateAsync(ShoppingList list, CancellationToken cancellationToken);

    Task<ListWriteOutcome> RenameAsync(Guid householdId, Guid listId, string name, CancellationToken cancellationToken);

    /// <summary>The list and every line on it, unless it is the household's only one.</summary>
    Task<ListWriteOutcome> DeleteAsync(Guid householdId, Guid listId, CancellationToken cancellationToken);
}

internal sealed class ShoppingListDataLayer(HouseholdDbContext context, IHouseholdTransactions transactions)
    : IShoppingListDataLayer
{
    public async Task<IReadOnlyList<ShoppingList>> EnsureListsAsync(
        Guid householdId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var lists = await ListsAsync(cancellationToken).ConfigureAwait(false);
        if (lists.Count > 0)
        {
            return lists;
        }

        // Two members opening it at once: the household's row lets one make the first list, and the other finds it.
        await transactions.RunAsync(async ct =>
        {
            if (!await LockAsync(householdId, ct).ConfigureAwait(false)
                || await context.ShoppingLists.AnyAsync(ct).ConfigureAwait(false))
            {
                return false;
            }

            context.ShoppingLists.Add(new ShoppingList { Id = Guid.CreateVersion7(now), HouseholdId = householdId, CreatedAt = now });
            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return await ListsAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<List<ShoppingListLine>> HouseholdLinesAsync(CancellationToken cancellationToken) =>
        context.ShoppingListLines.AsNoTracking()
            .OrderBy(line => line.AddedAt).ThenBy(line => line.Id)
            .ToListAsync(cancellationToken);

    public Task<ShoppingList?> FindAsync(Guid listId, CancellationToken cancellationToken) =>
        context.ShoppingLists.AsNoTracking().SingleOrDefaultAsync(list => list.Id == listId, cancellationToken);

    public async Task<Dictionary<Guid, string>> MemberNamesAsync(CancellationToken cancellationToken) =>
        (await context.HouseholdMembers.AsNoTracking()
            .Where(member => member.DisplayName != null)
            .Select(member => new { member.AccountId, member.DisplayName })
            .ToListAsync(cancellationToken).ConfigureAwait(false))
        .GroupBy(member => member.AccountId)
        .ToDictionary(group => group.Key, group => group.First().DisplayName!);

    public Task<List<ShoppingListLine>> LinesAsync(Guid listId, CancellationToken cancellationToken) =>
        context.ShoppingListLines.AsNoTracking()
            .Where(line => line.ListId == listId)
            .OrderBy(line => line.AddedAt).ThenBy(line => line.Id)
            .ToListAsync(cancellationToken);

    public async Task<AddLinesOutcome> AddAsync(
        Guid listId, IReadOnlyList<ShoppingListLine> lines, CancellationToken cancellationToken)
    {
        var outcome = AddLinesOutcome.ListNotFound;
        await transactions.RunAsync(async ct =>
        {
            // The household's row first, as every change to it takes it, so two adds cannot both take the last room.
            var householdId = lines[0].HouseholdId;
            if (await context.Households
                    .Where(household => household.Id == householdId)
                    .ExecuteUpdateAsync(set => set.SetProperty(household => household.MemberCount, household => household.MemberCount), ct)
                    .ConfigureAwait(false) == 0
                || !await context.ShoppingLists.AnyAsync(list => list.Id == listId, ct).ConfigureAwait(false))
            {
                outcome = AddLinesOutcome.ListNotFound;
                return false;
            }

            if (await context.ShoppingListLines.CountAsync(line => line.ListId == listId, ct).ConfigureAwait(false) + lines.Count
                > ShoppingListLimits.MaxLines)
            {
                outcome = AddLinesOutcome.Full;
                return false;
            }

            context.ShoppingListLines.AddRange(lines);
            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            outcome = AddLinesOutcome.Added;
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return outcome;
    }

    public async Task<bool> CheckAsync(
        Guid listId, Guid lineId, bool check, Guid accountId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var line = context.ShoppingListLines.Where(row => row.Id == lineId && row.ListId == listId);
        return check
            ? await line.ExecuteUpdateAsync(
                set => set
                    .SetProperty(row => row.CheckedByAccountId, row => row.CheckedAt == null ? accountId : row.CheckedByAccountId)
                    .SetProperty(row => row.CheckedAt, row => row.CheckedAt ?? now),
                cancellationToken).ConfigureAwait(false) == 1
            : await line.ExecuteUpdateAsync(
                set => set
                    .SetProperty(row => row.CheckedAt, (DateTimeOffset?)null)
                    .SetProperty(row => row.CheckedByAccountId, (Guid?)null),
                cancellationToken).ConfigureAwait(false) == 1;
    }

    public async Task<bool> RemoveAsync(Guid listId, Guid lineId, CancellationToken cancellationToken) =>
        await context.ShoppingListLines
            .Where(line => line.Id == lineId && line.ListId == listId)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false) == 1;

    public Task<int> CheckManyAsync(
        Guid listId, IReadOnlyCollection<Guid> lineIds, bool check, Guid accountId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // One statement, so the lines of one thing are ticked together; a line ticked already keeps its first tick.
        var lines = context.ShoppingListLines.Where(row => row.ListId == listId && lineIds.Contains(row.Id));
        return check
            ? lines.ExecuteUpdateAsync(
                set => set
                    .SetProperty(row => row.CheckedByAccountId, row => row.CheckedAt == null ? accountId : row.CheckedByAccountId)
                    .SetProperty(row => row.CheckedAt, row => row.CheckedAt ?? now),
                cancellationToken)
            : lines.ExecuteUpdateAsync(
                set => set
                    .SetProperty(row => row.CheckedAt, (DateTimeOffset?)null)
                    .SetProperty(row => row.CheckedByAccountId, (Guid?)null),
                cancellationToken);
    }

    public async Task<ListWriteOutcome> CreateAsync(ShoppingList list, CancellationToken cancellationToken)
    {
        var outcome = ListWriteOutcome.NotFound;
        await transactions.RunAsync(async ct =>
        {
            if (!await LockAsync(list.HouseholdId, ct).ConfigureAwait(false))
            {
                return false;
            }

            var names = await context.ShoppingLists.Select(row => row.Name).ToListAsync(ct).ConfigureAwait(false);
            outcome = names.Count >= ShoppingListLimits.MaxLists ? ListWriteOutcome.Full
                : names.Any(name => string.Equals(name, list.Name, StringComparison.OrdinalIgnoreCase)) ? ListWriteOutcome.NameTaken
                : ListWriteOutcome.Done;
            if (outcome != ListWriteOutcome.Done)
            {
                return false;
            }

            context.ShoppingLists.Add(list);
            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return outcome;
    }

    public async Task<ListWriteOutcome> RenameAsync(Guid householdId, Guid listId, string name, CancellationToken cancellationToken)
    {
        var outcome = ListWriteOutcome.NotFound;
        await transactions.RunAsync(async ct =>
        {
            if (!await LockAsync(householdId, ct).ConfigureAwait(false))
            {
                return false;
            }

            var lists = await context.ShoppingLists.Select(row => new { row.Id, row.Name }).ToListAsync(ct).ConfigureAwait(false);
            outcome = lists.All(row => row.Id != listId) ? ListWriteOutcome.NotFound
                : lists.Any(row => row.Id != listId && string.Equals(row.Name, name, StringComparison.OrdinalIgnoreCase))
                    ? ListWriteOutcome.NameTaken
                    : ListWriteOutcome.Done;
            if (outcome != ListWriteOutcome.Done)
            {
                return false;
            }

            await context.ShoppingLists.Where(row => row.Id == listId)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Name, name), ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return outcome;
    }

    public async Task<ListWriteOutcome> DeleteAsync(Guid householdId, Guid listId, CancellationToken cancellationToken)
    {
        var outcome = ListWriteOutcome.NotFound;
        await transactions.RunAsync(async ct =>
        {
            // The household's row first, so two people deleting its last two lists at once cannot leave it none.
            if (!await LockAsync(householdId, ct).ConfigureAwait(false))
            {
                return false;
            }

            var ids = await context.ShoppingLists.Select(row => row.Id).ToListAsync(ct).ConfigureAwait(false);
            outcome = !ids.Contains(listId) ? ListWriteOutcome.NotFound
                : ids.Count == 1 ? ListWriteOutcome.Last
                : ListWriteOutcome.Done;
            if (outcome != ListWriteOutcome.Done)
            {
                return false;
            }

            await context.ShoppingListLines.Where(line => line.ListId == listId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
            await context.ShoppingLists.Where(row => row.Id == listId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return outcome;
    }

    /// <summary>The household's row, taken for the rest of the transaction; false when it is not there.</summary>
    private async Task<bool> LockAsync(Guid householdId, CancellationToken cancellationToken) =>
        await context.Households
            .Where(household => household.Id == householdId)
            .ExecuteUpdateAsync(set => set.SetProperty(household => household.MemberCount, household => household.MemberCount), cancellationToken)
            .ConfigureAwait(false) == 1;

    public Task<int> RemoveManyAsync(Guid listId, IReadOnlyCollection<Guid> lineIds, CancellationToken cancellationToken) =>
        context.ShoppingListLines
            .Where(line => line.ListId == listId && lineIds.Contains(line.Id))
            .ExecuteDeleteAsync(cancellationToken);

    private async Task<List<ShoppingList>> ListsAsync(CancellationToken cancellationToken) =>
        await context.ShoppingLists.AsNoTracking()
            .OrderBy(list => list.CreatedAt).ThenBy(list => list.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
}
