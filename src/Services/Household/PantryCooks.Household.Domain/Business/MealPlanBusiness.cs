using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Household.Domain.Data;
using PantryCooks.Household.Domain.Gateways.Recipes;
using PantryCooks.Household.Domain.Managers.MealPlans;
using PantryCooks.Household.Domain.Managers.Tenancy;

namespace PantryCooks.Household.Domain.Business;

/// <summary>
/// The household's weekly meal plan (MP-01, RP.5.8): what is planned for each meal of each day, and planning, moving and
/// taking out a recipe. Everybody in the household may do all of it, as everybody may change a shopping list.
/// </summary>
internal interface IMealPlanBusiness
{
    Task<OperationResult<MealPlanWeekServiceModel>> WeekAsync(string? weekStart, CancellationToken cancellationToken);

    Task<OperationResult<PlannedServiceModel>> PlanAsync(
        string? weekStart, PlanRecipeViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<PlannedServiceModel>> MoveAsync(
        string? weekStart, Guid slotId, MovePlannedRecipeViewModel input, CancellationToken cancellationToken);

    Task<OperationResult> RemoveAsync(string? weekStart, Guid slotId, CancellationToken cancellationToken);

    /// <summary>Marks a meal as one the household is not cooking, or clears the mark (MP-13, RP.5.9).</summary>
    Task<OperationResult<MealPlanWeekServiceModel>> MarkAsync(
        string? weekStart, MarkMealViewModel input, CancellationToken cancellationToken);
}

internal sealed class MealPlanBusiness(
    IMealPlanDataLayer plans,
    IRecipeShoppingGateway recipes,
    HouseholdContext household,
    IClock clock,
    ILogger<MealPlanBusiness> logger) : IMealPlanBusiness
{
    public async Task<OperationResult<MealPlanWeekServiceModel>> WeekAsync(string? weekStart, CancellationToken cancellationToken)
    {
        if (Week(weekStart) is not { } week)
        {
            return WeekInvalid();
        }

        return await ReadAsync(week, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Plans a recipe into one meal. The recipe is read from Recipes — Household's one synchronous hop — so that what
    /// the plan names is a recipe somebody can actually open, and its title and slug are Recipes' rather than the
    /// browser's. A recipe already in that meal is left where it is, and the request succeeds: pressing twice plans
    /// one dinner.
    /// </summary>
    public async Task<OperationResult<PlannedServiceModel>> PlanAsync(
        string? weekStart, PlanRecipeViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var scope = household.Require();

        if (WeekToWrite(weekStart) is not { } week)
        {
            return WeekNotWritable();
        }

        var problems = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (input.Date is not { } date || !MealPlanWeek.Holds(week, date))
        {
            problems["date"] = ["Say which day of that week."];
        }

        if (MealPlanMeals.Parse(input.Meal) is not { } meal)
        {
            problems["meal"] = ["Say which meal: breakfast, lunch, dinner or snack."];
        }

        if (input.RecipeId is not { } recipeId || recipeId == Guid.Empty)
        {
            problems["recipeId"] = ["Say which recipe."];
        }

        if (input.Servings is { } servings
            && servings is < MealPlanLimits.MinServings or > MealPlanLimits.MaxServings)
        {
            problems["servings"] =
                [$"A plan is for {MealPlanLimits.MinServings} to {MealPlanLimits.MaxServings} servings."];
        }

        if (problems.Count > 0)
        {
            return new OperationError(MealPlanErrorCodes.Invalid, "Check what was sent.", problems);
        }

        var read = await recipes.ReadAsync(input.RecipeId!.Value, input.Servings, input.Units, cancellationToken)
            .ConfigureAwait(false);
        switch (read.Status)
        {
            case RecipeReadStatus.NotFound:
                return OperationError.Of(MealPlanErrorCodes.RecipeNotFound, "That recipe is not on PantryCooks any more.");
            case RecipeReadStatus.Refused:
                // Recipes does not say which of the two it refused, so neither field is blamed for the other.
                return OperationError.Of(
                    MealPlanErrorCodes.Invalid,
                    "That serving count or measuring system can't be used. Choose one the recipe page offers.");
            case RecipeReadStatus.Unavailable:
                return OperationError.Of(
                    MealPlanErrorCodes.RecipesUnavailable,
                    "We couldn't read the recipe just now. Nothing was planned; try again in a moment.");
        }

        var recipe = read.Recipe!;
        var now = clock.UtcNow;
        var slot = new MealPlanSlot
        {
            Id = Guid.CreateVersion7(now),
            HouseholdId = scope.HouseholdId,
            Date = input.Date!.Value,
            Meal = MealPlanMeals.Parse(input.Meal)!,
            RecipeId = recipe.RecipeId,
            RecipeTitle = Cut(recipe.Title, MealPlanLimits.RecipeTitle),
            RecipeSlug = Cut(recipe.Slug, MealPlanLimits.RecipeSlug),
            Servings = input.Servings,
            Units = input.Units is { Length: <= 10 } units ? units : null,
            AddedAt = now,
            AddedByAccountId = scope.AccountId,
        };

        var written = await plans.AddAsync(slot, cancellationToken).ConfigureAwait(false);
        switch (written.Outcome)
        {
            case PlanWriteOutcome.NotFound:
                return OperationError.Of(MealPlanErrorCodes.NotFound, "There is no such plan in this household.");
            case PlanWriteOutcome.MealFull:
                return OperationError.Of(
                    MealPlanErrorCodes.MealFull,
                    $"That meal holds {MealPlanLimits.MaxPerMeal} recipes already. Take one out first.");
        }

        logger.LogInformation("Planned a recipe into {Meal} on {Date}.", slot.Meal, slot.Date);
        return await PlannedAsync(week, slot, written.ClearedMarker, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<PlannedServiceModel>> MoveAsync(
        string? weekStart, Guid slotId, MovePlannedRecipeViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var scope = household.Require();

        if (WeekToWrite(weekStart) is not { } week)
        {
            return WeekNotWritable();
        }

        var problems = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (input.Date is not { } date || !MealPlanWeek.Holds(week, date))
        {
            problems["date"] = ["Say which day of that week."];
        }

        if (MealPlanMeals.Parse(input.Meal) is not { } meal)
        {
            problems["meal"] = ["Say which meal: breakfast, lunch, dinner or snack."];
        }

        if (problems.Count > 0)
        {
            return new OperationError(MealPlanErrorCodes.Invalid, "Check what was sent.", problems);
        }

        // Only what is in the week the route named may be moved inside it; anything else is as absent as a slot that
        // was never there.
        if (await plans.FindAsync(slotId, cancellationToken).ConfigureAwait(false) is not { } planned
            || !MealPlanWeek.Holds(week, planned.Date))
        {
            return NotPlanned();
        }

        var to = MealPlanMeals.Parse(input.Meal)!;
        var written = await plans.MoveAsync(scope.HouseholdId, slotId, input.Date!.Value, to, cancellationToken)
            .ConfigureAwait(false);
        switch (written.Outcome)
        {
            case PlanWriteOutcome.NotFound:
                return NotPlanned();
            case PlanWriteOutcome.MealFull:
                return OperationError.Of(
                    MealPlanErrorCodes.MealFull,
                    $"That meal holds {MealPlanLimits.MaxPerMeal} recipes already. Take one out first.");
        }

        // Where it now is, so the answer says what a plan's does — including the mark the move cleared (PC-467).
        planned.Date = input.Date!.Value;
        planned.Meal = to;
        return await PlannedAsync(week, planned, written.ClearedMarker, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult> RemoveAsync(string? weekStart, Guid slotId, CancellationToken cancellationToken)
    {
        if (Week(weekStart) is not { } week)
        {
            return WeekInvalid();
        }

        return await plans.FindAsync(slotId, cancellationToken).ConfigureAwait(false) is { } planned
            && MealPlanWeek.Holds(week, planned.Date)
            && await plans.RemoveAsync(slotId, cancellationToken).ConfigureAwait(false)
                ? OperationResult.Success
                : NotPlanned();
    }

    /// <summary>
    /// Marks a meal as one the household is not cooking, or clears the mark (MP-13, RP.5.9). A meal a recipe is planned
    /// for is refused: taking that recipe out is the cook's own hand, never a mark's.
    /// </summary>
    public async Task<OperationResult<MealPlanWeekServiceModel>> MarkAsync(
        string? weekStart, MarkMealViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var scope = household.Require();

        if (WeekToWrite(weekStart) is not { } week)
        {
            return WeekNotWritable();
        }

        var problems = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (input.Date is not { } date || !MealPlanWeek.Holds(week, date))
        {
            problems["date"] = ["Say which day of that week."];
        }

        if (MealPlanMeals.Parse(input.Meal) is not { } meal)
        {
            problems["meal"] = ["Say which meal: breakfast, lunch, dinner or snack."];
        }

        // Null clears the mark; anything else must be a mark this service knows.
        if (input.Marker is not null && MealMarkers.Parse(input.Marker) is null)
        {
            problems["marker"] = ["Say what is happening instead: eating out, or skipped."];
        }

        if (problems.Count > 0)
        {
            return new OperationError(MealPlanErrorCodes.Invalid, "Check what was sent.", problems);
        }

        var day = input.Date!.Value;
        var which = MealPlanMeals.Parse(input.Meal)!;

        if (input.Marker is null)
        {
            // A meal that was not marked is a meal that is not marked: a second press changes nothing.
            await plans.ClearMarkAsync(scope.HouseholdId, day, which, cancellationToken).ConfigureAwait(false);
            return await ReadAsync(week, cancellationToken).ConfigureAwait(false);
        }

        var now = clock.UtcNow;
        var marker = new MealPlanMarker
        {
            Id = Guid.CreateVersion7(now),
            HouseholdId = scope.HouseholdId,
            Date = day,
            Meal = which,
            Marker = MealMarkers.Parse(input.Marker)!,
            MarkedAt = now,
            MarkedByAccountId = scope.AccountId,
        };

        switch (await plans.MarkAsync(marker, cancellationToken).ConfigureAwait(false))
        {
            case PlanWriteOutcome.NotFound:
                return OperationError.Of(MealPlanErrorCodes.NotFound, "There is no such plan in this household.");
            case PlanWriteOutcome.MealPlanned:
                return OperationError.Of(
                    MealPlanErrorCodes.MealPlanned,
                    "Something is planned for that meal. Take it out first, and then say you are not cooking it.");
        }

        logger.LogInformation("Marked {Meal} on {Date} as {Marker}.", which, day, marker.Marker);
        return await ReadAsync(week, cancellationToken).ConfigureAwait(false);
    }

    private static string Cut(string words, int most) => words.Length <= most ? words : words[..most];

    /// <summary>A week nobody can read: it is not a Monday, or it is not a date at all.</summary>
    private static OperationError WeekInvalid() => WeekRefused("A week starts on a Monday.");

    /// <summary>A week nobody may plan into: the same, or too far from this one to be a week anybody is cooking.</summary>
    private static OperationError WeekNotWritable() =>
        WeekRefused("A week starts on a Monday, within a year of this one.");

    private static OperationError WeekRefused(string why) => new(
        MealPlanErrorCodes.Invalid,
        "Check what was sent.",
        new Dictionary<string, string[]>(StringComparer.Ordinal) { ["weekStart"] = [why] });

    private static OperationError NotPlanned() =>
        OperationError.Of(MealPlanErrorCodes.NotFound, "That is not in the plan any more.");

    /// <summary>
    /// Today as the plan counts it, which decides only how far ahead and behind a week may be planned and whether the
    /// week's label says its year. Which week is <i>now</i> is the page's: it knows what day it is where the cook is
    /// standing, and a household has no time zone of its own (RP.5.8).
    /// </summary>
    private DateOnly Today() => DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

    /// <summary>The week a route names, for a read: any Monday, however long ago (<see cref="MealPlanWeek.Parse"/>).</summary>
    private static DateOnly? Week(string? weekStart) => MealPlanWeek.Parse(weekStart);

    /// <summary>The week a route names, for a write: one a plan may still be written for.</summary>
    private DateOnly? WeekToWrite(string? weekStart) =>
        Week(weekStart) is { } week && MealPlanWeek.Within(week, Today()) ? week : null;

    private async Task<MealPlanWeekServiceModel> ReadAsync(DateOnly week, CancellationToken cancellationToken)
    {
        var scope = household.Require();
        var planned = await plans.WeekAsync(week, cancellationToken).ConfigureAwait(false);
        var marked = await plans.MarkersAsync(week, cancellationToken).ConfigureAwait(false);
        var names = await plans.MemberNamesAsync(scope.HouseholdId, cancellationToken).ConfigureAwait(false);
        var today = Today();
        var earlier = week.AddDays(-7);
        var later = week.AddDays(7);

        return new MealPlanWeekServiceModel(
            week,
            week.AddDays(6),
            MealPlanWeek.LabelFor(week, today),
            MealPlanWeek.Within(earlier, today) ? earlier : null,
            MealPlanWeek.Within(later, today) ? later : null,
            planned.Count,
            marked.Count,
            MealPlanLimits.MaxPerMeal,
            [.. Enumerable.Range(0, 7).Select(offset => Day(week.AddDays(offset), planned, marked, names))]);
    }

    /// <summary>
    /// The week as it now reads, with the recipe that has just been planned named out of it, and what planning it cost:
    /// a mark on that meal, which planning a recipe into it clears (MP-13, RP.5.9).
    /// </summary>
    private async Task<OperationResult<PlannedServiceModel>> PlannedAsync(
        DateOnly week, MealPlanSlot slot, string? clearedMarker, CancellationToken cancellationToken)
    {
        var read = await ReadAsync(week, cancellationToken).ConfigureAwait(false);
        var day = read.Days.SingleOrDefault(row => row.Date == slot.Date);
        var meal = day?.Meals.SingleOrDefault(row => row.Meal == slot.Meal);
        var planned = meal?.Recipes.SingleOrDefault(row => row.RecipeId == slot.RecipeId);

        if (planned is null || day is null || meal is null)
        {
            return NotPlanned();
        }

        IReadOnlyList<MealPlanWarningServiceModel> warnings = clearedMarker is null
            ? []
            : [new MealPlanWarningServiceModel(
                "meal",
                $"{day.DayName}’s {meal.Name.ToLowerInvariant()} was marked “{MealMarkers.NameOf(clearedMarker)}”. "
                + "Planning this took that mark off.")];

        return new PlannedServiceModel(planned, read, warnings);
    }

    private static MealPlanDayServiceModel Day(
        DateOnly date,
        IReadOnlyList<MealPlanSlot> planned,
        IReadOnlyList<MealPlanMarker> marked,
        IReadOnlyDictionary<Guid, string> names) => new(
        date,
        MealPlanWeek.ShortDay(date),
        MealPlanWeek.LongDay(date),
        MealPlanWeek.DayLabel(date),
        [.. MealPlanMeals.All.Select(meal => Meal(date, meal, planned, marked, names))]);

    /// <summary>
    /// One meal: what is planned in it, or the mark saying the household is not cooking it (MP-13, RP.5.9). Never both,
    /// which is what the writes hold to.
    /// </summary>
    private static MealPlanMealServiceModel Meal(
        DateOnly date,
        string meal,
        IReadOnlyList<MealPlanSlot> planned,
        IReadOnlyList<MealPlanMarker> marked,
        IReadOnlyDictionary<Guid, string> names)
    {
        var mark = marked.FirstOrDefault(row => row.Date == date && row.Meal == meal);

        return new MealPlanMealServiceModel(
            meal,
            MealPlanMeals.NameOf(meal),
            [.. planned
                .Where(slot => slot.Date == date && slot.Meal == meal)
                .Select(slot => new PlannedRecipeServiceModel(
                    slot.Id,
                    slot.RecipeId,
                    slot.RecipeTitle,
                    slot.RecipeSlug,
                    slot.Servings,
                    Named(slot.AddedByAccountId, names)))],
            mark?.Marker,
            mark is null ? null : MealMarkers.NameOf(mark.Marker),
            mark is null ? null : Named(mark.MarkedByAccountId, names));
    }

    /// <summary>What this household calls whoever did it, or null where there is nobody left to name (PC-410).</summary>
    private static string? Named(Guid? account, IReadOnlyDictionary<Guid, string> names) =>
        account is { } who && names.TryGetValue(who, out var name) ? name : null;
}
