using Microsoft.EntityFrameworkCore;
using PantryCooks.Household.Domain.Managers.MealPlans;

namespace PantryCooks.Household.Domain.Data;

/// <summary>How a write to the plan ended (MP-01, RP.5.8).</summary>
internal enum PlanWriteOutcome
{
    Done,

    /// <summary>Nothing of this household's plan has that id, or the household itself has gone.</summary>
    NotFound,

    /// <summary>That meal holds as many recipes as it may.</summary>
    MealFull,

    /// <summary>The recipe is in that meal already, so there was nothing to do.</summary>
    AlreadyThere,

    /// <summary>A recipe is planned for that meal, so it is not one to mark (MP-13, RP.5.9).</summary>
    MealPlanned,
}

/// <summary>
/// How a write that puts a recipe in a meal ended, and what it cost: planning into a marked meal clears the mark, and
/// the cook is told which one went (MP-13, RP.5.9).
/// </summary>
internal sealed record PlanWrite(PlanWriteOutcome Outcome, string? ClearedMarker = null);

/// <summary>
/// The household's meal plan. Every read and write here is inside the household the request entered, by the context's own
/// filter: no query names a household.
/// </summary>
internal interface IMealPlanDataLayer
{
    /// <summary>Everything planned in that week, by day, meal and the order each was planned in.</summary>
    Task<List<MealPlanSlot>> WeekAsync(DateOnly weekStart, CancellationToken cancellationToken);

    /// <summary>What each of the household's people is called here (PC-410): what "planned by" says.</summary>
    Task<Dictionary<Guid, string>> MemberNamesAsync(Guid householdId, CancellationToken cancellationToken);

    Task<MealPlanSlot?> FindAsync(Guid slotId, CancellationToken cancellationToken);

    /// <summary>The marks on that week's meals, by day and meal (MP-13, RP.5.9).</summary>
    Task<List<MealPlanMarker>> MarkersAsync(DateOnly weekStart, CancellationToken cancellationToken);

    /// <summary>
    /// Plans the recipe, if the meal has room and the recipe is not in it already, clearing any mark on that meal. The
    /// slot's own position is set here, inside the transaction that counts the meal, so two cooks planning at once
    /// cannot take the same place.
    /// </summary>
    Task<PlanWrite> AddAsync(MealPlanSlot slot, CancellationToken cancellationToken);

    /// <summary>Moves a planned recipe to another day or meal, by the same counting and the same clearing.</summary>
    Task<PlanWrite> MoveAsync(
        Guid householdId, Guid slotId, DateOnly date, string meal, CancellationToken cancellationToken);

    /// <summary>
    /// Marks a meal as one the household is not cooking, or replaces the mark on it (MP-13, RP.5.9). Refused for a meal
    /// a recipe is planned for: taking that recipe out is the cook's own hand.
    /// </summary>
    Task<PlanWriteOutcome> MarkAsync(MealPlanMarker marker, CancellationToken cancellationToken);

    /// <summary>Clears a meal's mark. False when there was none, which a second press is.</summary>
    Task<bool> ClearMarkAsync(Guid householdId, DateOnly date, string meal, CancellationToken cancellationToken);

    /// <summary>Takes it out of the plan. False when it is not there, which a second press is.</summary>
    Task<bool> RemoveAsync(Guid slotId, CancellationToken cancellationToken);
}

internal sealed class MealPlanDataLayer(
    HouseholdDbContext context, IHouseholdRepository households, IHouseholdTransactions transactions)
    : IMealPlanDataLayer
{
    public Task<List<MealPlanSlot>> WeekAsync(DateOnly weekStart, CancellationToken cancellationToken)
    {
        var end = weekStart.AddDays(6);
        return context.MealPlanSlots.AsNoTracking()
            .Where(slot => slot.Date >= weekStart && slot.Date <= end)
            .OrderBy(slot => slot.Date).ThenBy(slot => slot.Position).ThenBy(slot => slot.AddedAt).ThenBy(slot => slot.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<List<MealPlanMarker>> MarkersAsync(DateOnly weekStart, CancellationToken cancellationToken)
    {
        var end = weekStart.AddDays(6);
        return context.MealPlanMarkers.AsNoTracking()
            .Where(marker => marker.Date >= weekStart && marker.Date <= end)
            .ToListAsync(cancellationToken);
    }

    public async Task<Dictionary<Guid, string>> MemberNamesAsync(Guid householdId, CancellationToken cancellationToken) =>
        (await households.MembersAsync(householdId, cancellationToken).ConfigureAwait(false))
        .Where(member => member.DisplayName is not null)
        .GroupBy(member => member.AccountId)
        .ToDictionary(group => group.Key, group => group.First().DisplayName!);

    public Task<MealPlanSlot?> FindAsync(Guid slotId, CancellationToken cancellationToken) =>
        context.MealPlanSlots.AsNoTracking().SingleOrDefaultAsync(slot => slot.Id == slotId, cancellationToken);

    public async Task<PlanWrite> AddAsync(MealPlanSlot slot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(slot);

        var write = new PlanWrite(PlanWriteOutcome.NotFound);
        await transactions.RunAsync(async ct =>
        {
            // The household's row first, as every change that counts something in it takes it, so two cooks planning
            // into one meal cannot both take its last place.
            if (!await households.LockAsync(slot.HouseholdId, ct).ConfigureAwait(false))
            {
                write = new PlanWrite(PlanWriteOutcome.NotFound);
                return false;
            }

            if (await PlaceAsync(slot.Date, slot.Meal, slot.RecipeId, null, ct).ConfigureAwait(false) is not { } position)
            {
                write = new PlanWrite(await RefusedAsync(slot.Date, slot.Meal, slot.RecipeId, ct).ConfigureAwait(false));
                return false;
            }

            // Cooking after all: the mark goes, in the same transaction, and the answer says which one did (RP.5.9).
            var cleared = await ClearAsync(slot.Date, slot.Meal, ct).ConfigureAwait(false);

            slot.Position = position;
            context.MealPlanSlots.Add(slot);
            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            write = new PlanWrite(PlanWriteOutcome.Done, cleared);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return write;
    }

    public async Task<PlanWrite> MoveAsync(
        Guid householdId, Guid slotId, DateOnly date, string meal, CancellationToken cancellationToken)
    {
        var write = new PlanWrite(PlanWriteOutcome.NotFound);
        await transactions.RunAsync(async ct =>
        {
            if (!await households.LockAsync(householdId, ct).ConfigureAwait(false))
            {
                write = new PlanWrite(PlanWriteOutcome.NotFound);
                return false;
            }

            var slot = await context.MealPlanSlots.AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == slotId, ct).ConfigureAwait(false);
            if (slot is null)
            {
                write = new PlanWrite(PlanWriteOutcome.NotFound);
                return false;
            }

            if (slot.Date == date && string.Equals(slot.Meal, meal, StringComparison.Ordinal))
            {
                // Where it already is: nothing to do, and nothing to refuse either.
                write = new PlanWrite(PlanWriteOutcome.AlreadyThere);
                return false;
            }

            if (await PlaceAsync(date, meal, slot.RecipeId, slotId, ct).ConfigureAwait(false) is not { } position)
            {
                write = new PlanWrite(await RefusedAsync(date, meal, slot.RecipeId, ct).ConfigureAwait(false));
                return false;
            }

            // The meal it moves into is one the household is cooking after all (RP.5.9).
            var cleared = await ClearAsync(date, meal, ct).ConfigureAwait(false);

            await context.MealPlanSlots.Where(row => row.Id == slotId)
                .ExecuteUpdateAsync(
                    set => set
                        .SetProperty(row => row.Date, date)
                        .SetProperty(row => row.Meal, meal)
                        .SetProperty(row => row.Position, position),
                    ct)
                .ConfigureAwait(false);

            write = new PlanWrite(PlanWriteOutcome.Done, cleared);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return write;
    }

    public async Task<PlanWriteOutcome> MarkAsync(MealPlanMarker marker, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(marker);

        var outcome = PlanWriteOutcome.NotFound;
        await transactions.RunAsync(async ct =>
        {
            // The household's row, as every change to its plan takes it: a recipe planned into this meal at the same
            // moment is either before this mark or after it, never beside it.
            if (!await households.LockAsync(marker.HouseholdId, ct).ConfigureAwait(false))
            {
                outcome = PlanWriteOutcome.NotFound;
                return false;
            }

            if ((await InAsync(marker.Date, marker.Meal, ct).ConfigureAwait(false)).Count > 0)
            {
                outcome = PlanWriteOutcome.MealPlanned;
                return false;
            }

            // One mark to a cell: the one there is replaced, so marking twice marks once.
            await context.MealPlanMarkers
                .Where(row => row.Date == marker.Date && row.Meal == marker.Meal)
                .ExecuteDeleteAsync(ct).ConfigureAwait(false);
            context.MealPlanMarkers.Add(marker);
            await context.SaveChangesAsync(ct).ConfigureAwait(false);

            outcome = PlanWriteOutcome.Done;
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return outcome;
    }

    public async Task<bool> ClearMarkAsync(
        Guid householdId, DateOnly date, string meal, CancellationToken cancellationToken)
    {
        var cleared = false;
        await transactions.RunAsync(async ct =>
        {
            // The household's row, as marking takes it: without it the read of what is there and the delete of it are
            // two statements a mark written between them would be lost to.
            if (!await households.LockAsync(householdId, ct).ConfigureAwait(false))
            {
                return false;
            }

            cleared = await ClearAsync(date, meal, ct).ConfigureAwait(false) is not null;
            return cleared;
        }, cancellationToken).ConfigureAwait(false);

        return cleared;
    }

    public async Task<bool> RemoveAsync(Guid slotId, CancellationToken cancellationToken) =>
        await context.MealPlanSlots.Where(slot => slot.Id == slotId)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false) == 1;

    /// <summary>Takes the mark off a meal and answers which one it was, or null when there was none.</summary>
    private async Task<string?> ClearAsync(DateOnly date, string meal, CancellationToken cancellationToken)
    {
        var marked = context.MealPlanMarkers.Where(row => row.Date == date && row.Meal == meal);
        var was = await marked.Select(row => row.Marker).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (was is null)
        {
            return null;
        }

        await marked.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        return was;
    }

    /// <summary>Which of the two refusals it was: the recipe is in that meal already, or the meal is full.</summary>
    private async Task<PlanWriteOutcome> RefusedAsync(
        DateOnly date, string meal, Guid recipeId, CancellationToken cancellationToken) =>
        (await InAsync(date, meal, cancellationToken).ConfigureAwait(false)).Exists(row => row.RecipeId == recipeId)
            ? PlanWriteOutcome.AlreadyThere
            : PlanWriteOutcome.MealFull;

    /// <summary>
    /// The place a recipe would take in that meal, or null when it may not take one — the meal is full, or that recipe
    /// is in it already. Read inside the transaction that holds the household's row.
    /// </summary>
    private async Task<int?> PlaceAsync(
        DateOnly date, string meal, Guid recipeId, Guid? moving, CancellationToken cancellationToken)
    {
        var inMeal = await InAsync(date, meal, cancellationToken).ConfigureAwait(false);
        var others = inMeal.Where(row => row.Id != moving).ToList();
        return others.Count >= MealPlanLimits.MaxPerMeal || others.Exists(row => row.RecipeId == recipeId)
            ? null
            : others.Count == 0 ? 0 : others.Max(row => row.Position) + 1;
    }

    private async Task<List<(Guid Id, Guid RecipeId, int Position)>> InAsync(
        DateOnly date, string meal, CancellationToken cancellationToken) =>
        (await context.MealPlanSlots.AsNoTracking()
            .Where(slot => slot.Date == date && slot.Meal == meal)
            .Select(slot => new { slot.Id, slot.RecipeId, slot.Position })
            .ToListAsync(cancellationToken).ConfigureAwait(false))
        .ConvertAll(slot => (slot.Id, slot.RecipeId, slot.Position));
}
