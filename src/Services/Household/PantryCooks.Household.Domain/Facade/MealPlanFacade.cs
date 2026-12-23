using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.BuildingBlocks.Idempotency;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Household.Domain.Business;
using PantryCooks.Household.Domain.Gateways.Realtime;
using PantryCooks.Household.Domain.Managers.MealPlans;
using PantryCooks.Household.Domain.Managers.Realtime;
using PantryCooks.Household.Domain.Managers.Tenancy;

namespace PantryCooks.Household.Domain.Facade;

/// <summary>
/// The household's weekly meal plan (MP-01, RP.5.8), inside the household the request entered. Anybody in it may read
/// the week, plan a recipe, move one and take one out.
/// </summary>
public interface IMealPlanFacade
{
    /// <summary>One week of the plan, by the Monday it starts on: seven days, each with its four meals.</summary>
    Task<OperationResult<MealPlanWeekServiceModel>> WeekAsync(string? weekStart, CancellationToken cancellationToken);

    /// <summary>
    /// A recipe into one meal of that week. With an <c>Idempotency-Key</c>, a second press or a retry plans nothing more
    /// and answers the first; without one the plan's own uniqueness does the same.
    /// </summary>
    Task<IdempotentOutcome<PlannedServiceModel>> PlanAsync(
        string? weekStart, PlanRecipeViewModel input, string? idempotencyKey, CancellationToken cancellationToken);

    /// <summary>
    /// Moves a planned recipe to another day or meal of the same week; answers where it now is, the week as it now
    /// reads, and what the move cost — the mark it cleared on the meal it moved into (MP-13, RP.5.9).
    /// </summary>
    Task<OperationResult<PlannedServiceModel>> MoveAsync(
        string? weekStart, Guid slotId, MovePlannedRecipeViewModel input, CancellationToken cancellationToken);

    /// <summary>Takes a planned recipe out. A second press changes nothing.</summary>
    Task<OperationResult> RemoveAsync(string? weekStart, Guid slotId, CancellationToken cancellationToken);

    /// <summary>
    /// Marks a meal as one the household is not cooking — eating out, or skipped — or clears the mark (MP-13, RP.5.9);
    /// answers the week as it now reads.
    /// </summary>
    Task<OperationResult<MealPlanWeekServiceModel>> MarkAsync(
        string? weekStart, MarkMealViewModel input, CancellationToken cancellationToken);
}

internal sealed class MealPlanFacade(
    IMealPlanBusiness plans,
    IIdempotentCommandExecutor idempotent,
    IHouseholdContext household,
    IHouseholdLive live,
    IAnalyticsLog analytics,
    ILogger<MealPlanFacade> logger) : IMealPlanFacade
{
    /// <summary>The operation name an idempotency key is kept under.</summary>
    internal const string PlanOperation = "household.meal_plan.plan_recipe";

    public Task<OperationResult<MealPlanWeekServiceModel>> WeekAsync(string? weekStart, CancellationToken cancellationToken) =>
        plans.WeekAsync(weekStart, cancellationToken);

    public async Task<IdempotentOutcome<PlannedServiceModel>> PlanAsync(
        string? weekStart, PlanRecipeViewModel input, string? idempotencyKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        // The household was entered, and so the caller authorised, before this runs; a replay is answered only to
        // somebody still in the household.
        var scope = Entered();
        var outcome = await idempotent.ExecuteAsync(
            new IdempotentCommand(
                scope.AccountId.ToString(),
                scope.HouseholdId,
                PlanOperation,
                idempotencyKey,
                new { weekStart, input.Date, input.Meal, input.RecipeId, input.Servings, input.Units },
                KeyRequired: false),
            ct => plans.PlanAsync(weekStart, input, ct),
            cancellationToken).ConfigureAwait(false);

        // One planned meal is one funnel event, and a replay is not another (NF-11). Which screen it was planned from
        // is not recorded: the server cannot tell the recipe page from the plan page, and it does not take the
        // browser's word for a field (.claude/rules/analytics.md).
        if (outcome is { Replayed: false, Result.Succeeded: true })
        {
            analytics.Record(AnalyticsEventNames.RecipePlanned, fields => fields
                .Id("recipeId", outcome.Result.Value.Slot.RecipeId)
                .Choice("slot", MealPlanMeals.Parse(input.Meal)!));
            await AnnounceAsync(scope, cancellationToken).ConfigureAwait(false);
        }

        return outcome;
    }

    public Task<OperationResult<PlannedServiceModel>> MoveAsync(
        string? weekStart, Guid slotId, MovePlannedRecipeViewModel input, CancellationToken cancellationToken) =>
        AnnouncedAsync(() => plans.MoveAsync(weekStart, slotId, input, cancellationToken), cancellationToken);

    // A mark is nothing a model or a figure is drawn from, so nothing of it is recorded in the funnel: there is no
    // event for it in the catalogue, and a page's own screen is not a thing the server may invent one from
    // (.claude/rules/analytics.md).
    public Task<OperationResult<MealPlanWeekServiceModel>> MarkAsync(
        string? weekStart, MarkMealViewModel input, CancellationToken cancellationToken) =>
        AnnouncedAsync(() => plans.MarkAsync(weekStart, input, cancellationToken), cancellationToken);

    public async Task<OperationResult> RemoveAsync(string? weekStart, Guid slotId, CancellationToken cancellationToken)
    {
        var scope = Entered();
        var result = await plans.RemoveAsync(weekStart, slotId, cancellationToken).ConfigureAwait(false);
        if (result.Succeeded)
        {
            await AnnounceAsync(scope, cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>
    /// Tells the household's other open pages that the plan changed (SL-06, RP.5.7). Only a write that succeeded is
    /// announced, and the notice carries no content: a page re-reads the week it has open, and a page that may not
    /// read it is refused there.
    /// </summary>
    private Task AnnounceAsync(HouseholdScope scope, CancellationToken cancellationToken) =>
        live.Quietly(
            scope.HouseholdId,
            new HouseholdLiveNotice(HouseholdChangeKinds.Plan, null, scope.DisplayName),
            logger,
            cancellationToken);

    /// <summary>
    /// The household this request entered, read <b>before</b> the write: a facade reached without one is a defect, and
    /// it should fail before the change rather than after it has been made and cannot be told about.
    /// </summary>
    private HouseholdScope Entered() =>
        household.Current ?? throw new InvalidOperationException("No household has been entered for this request.");

    private async Task<OperationResult<T>> AnnouncedAsync<T>(
        Func<Task<OperationResult<T>>> write, CancellationToken cancellationToken)
    {
        var scope = Entered();
        var result = await write().ConfigureAwait(false);
        if (result.Succeeded)
        {
            await AnnounceAsync(scope, cancellationToken).ConfigureAwait(false);
        }

        return result;
    }
}
