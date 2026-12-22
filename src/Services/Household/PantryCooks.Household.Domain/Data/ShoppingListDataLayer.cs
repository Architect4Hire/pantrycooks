using Microsoft.EntityFrameworkCore;
using PantryCooks.Household.Domain.Managers.ShoppingLists;

namespace PantryCooks.Household.Domain.Data;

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
    /// <summary>The household's lists, with the one it has made if it had none.</summary>
    Task<IReadOnlyList<ShoppingListSummaryServiceModel>> EnsureListsAsync(
        Guid householdId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<ShoppingList?> FindAsync(Guid listId, CancellationToken cancellationToken);

    /// <summary>The list's lines, oldest first.</summary>
    Task<List<ShoppingListLine>> LinesAsync(Guid listId, CancellationToken cancellationToken);

    /// <summary>Adds the lines, if the list is still there and has room for all of them.</summary>
    Task<AddLinesOutcome> AddAsync(Guid listId, IReadOnlyList<ShoppingListLine> lines, CancellationToken cancellationToken);

    /// <summary>Ticks a line or puts it back. A line ticked twice keeps the first tick. False when there is no such line.</summary>
    Task<bool> CheckAsync(
        Guid listId, Guid lineId, bool check, Guid accountId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<bool> RemoveAsync(Guid listId, Guid lineId, CancellationToken cancellationToken);
}

internal sealed class ShoppingListDataLayer(HouseholdDbContext context, IHouseholdTransactions transactions)
    : IShoppingListDataLayer
{
    public async Task<IReadOnlyList<ShoppingListSummaryServiceModel>> EnsureListsAsync(
        Guid householdId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var lists = await SummariesAsync(cancellationToken).ConfigureAwait(false);
        if (lists.Count > 0)
        {
            return lists;
        }

        try
        {
            context.ShoppingLists.Add(new ShoppingList
            {
                Id = Guid.CreateVersion7(now),
                HouseholdId = householdId,
                CreatedAt = now,
            });
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Two members opened it at once, and the unique index let one of them make it.
            context.ChangeTracker.Clear();
        }

        return await SummariesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<ShoppingList?> FindAsync(Guid listId, CancellationToken cancellationToken) =>
        context.ShoppingLists.AsNoTracking().SingleOrDefaultAsync(list => list.Id == listId, cancellationToken);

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

    private async Task<List<ShoppingListSummaryServiceModel>> SummariesAsync(CancellationToken cancellationToken) =>
        await context.ShoppingLists.AsNoTracking()
            .OrderBy(list => list.CreatedAt)
            .Select(list => new ShoppingListSummaryServiceModel(
                list.Id,
                list.Name,
                context.ShoppingListLines.Count(line => line.ListId == list.Id && line.CheckedAt == null),
                context.ShoppingListLines.Count(line => line.ListId == list.Id && line.CheckedAt != null)))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
}
