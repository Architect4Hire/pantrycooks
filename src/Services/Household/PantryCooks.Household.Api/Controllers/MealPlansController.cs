using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Idempotency;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Household.Api.Tenancy;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Managers.MealPlans;

namespace PantryCooks.Household.Api.Controllers;

/// <summary>
/// A household's weekly meal plan (<c>/api/v1/households/{householdSlug}/meal-plans</c>, MP-01, RP.5.8). Everybody in the
/// household reads and changes it; nobody else is told it exists.
/// </summary>
/// <remarks>
/// <para>
/// A week is named by the Monday it starts on, which the page chooses: it knows what day it is where the cook is
/// standing, and a household has no time zone of its own. Anything that is not a Monday within a year of this one is
/// refused with <c>household.meal_plan.invalid</c> on <c>weekStart</c>.
/// </para>
/// <para>
/// No <c>[OperationLimit]</c>: <c>LimitedOperation</c> does not exist yet, as every prompt since RP.0.8 has recorded. A
/// meal holds at most six recipes, and the gateway's account limit bounds the requests.
/// </para>
/// </remarks>
[ApiController]
[HouseholdRoute]
[Route(HouseholdRouteAttribute.Prefix + "/meal-plans")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
public sealed class MealPlansController(IMealPlanFacade plans) : ControllerBase
{
    /// <summary>
    /// One week of the plan: seven days, each with breakfast, lunch, dinner and snack, and what is planned in each. The
    /// days, their names and the week's label are the server's words, so no page formats a date.
    /// </summary>
    [HttpGet("{weekStart}")]
    [ProducesResponseType<MealPlanWeekServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Week(string weekStart, CancellationToken cancellationToken) =>
        Respond(await plans.WeekAsync(weekStart, cancellationToken));

    /// <summary>
    /// Plans a recipe into one meal of that week, at the serving count and in the measuring system the cook's page was
    /// showing. The recipe is read from Recipes, so its title and its slug are never taken from the request, and one
    /// that is not public answers <c>household.recipe.not_found</c>. A recipe already in that meal stays where it is and
    /// the request succeeds. Takes an optional <c>Idempotency-Key</c>, so a second press plans nothing more.
    /// </summary>
    [HttpPost("{weekStart}/recipes")]
    [ProducesResponseType<PlannedServiceModel>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> Plan(
        string weekStart,
        PlanRecipeViewModel input,
        [FromHeader(Name = IdempotencyPolicy.KeyHeader)] string? idempotencyKey,
        CancellationToken cancellationToken) =>
        this.IdempotentResult(
            await plans.PlanAsync(weekStart, input, idempotencyKey, cancellationToken),
            planned => StatusCode(StatusCodes.Status201Created, planned));

    /// <summary>
    /// Moves a planned recipe to another day or meal of the same week. Answers where it now is, the week as it now
    /// reads, and what the move cost — a mark on the meal it moved into is cleared by it, which <c>warnings</c> says
    /// (MP-13, RP.5.9). A recipe somebody else took out in the meantime answers <c>household.meal_plan.not_found</c>.
    /// </summary>
    [HttpPut("{weekStart}/recipes/{slotId:guid}")]
    [ProducesResponseType<PlannedServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Move(
        string weekStart, Guid slotId, MovePlannedRecipeViewModel input, CancellationToken cancellationToken) =>
        Respond(await plans.MoveAsync(weekStart, slotId, input, cancellationToken));

    /// <summary>
    /// Marks a meal as one the household is not cooking — <c>eating-out</c> or <c>skipped</c> — or clears the mark with
    /// a null <c>marker</c> (MP-13, RP.5.9). A meal a recipe is planned for answers
    /// <c>household.meal_plan.meal_planned.unprocessable</c>: taking the recipe out is the cook's own hand. Marking a
    /// meal that is marked already replaces the mark, so pressing twice marks once. Answers the week as it now reads.
    /// </summary>
    [HttpPut("{weekStart}/markers")]
    [ProducesResponseType<MealPlanWeekServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Mark(string weekStart, MarkMealViewModel input, CancellationToken cancellationToken) =>
        Respond(await plans.MarkAsync(weekStart, input, cancellationToken));

    /// <summary>
    /// Builds the week's plan into one of the household's shopping lists (MP-02, RP.5.10): every recipe planned in the
    /// week, at the serving count and in the measuring system it was planned at, as the lines its author did not mark
    /// optional. A meal the household is not cooking holds no recipes, so nothing is bought for it (MP-13, RP.5.9).
    /// Nothing comes off for what the pantry holds; that is SL-03's.
    /// </summary>
    /// <remarks>
    /// <b>Pressing it twice does not double the list.</b> A line the build has already put on that list for the same
    /// planned meal is not added again, which the answer counts as <c>alreadyThere</c>; an <c>Idempotency-Key</c>
    /// answers a <i>retry of the same press</i> with that press's own figures, warnings and all, rather than building
    /// again. A recipe that could not be read is left out and named in <c>warnings</c> — a later press, with its own
    /// key, picks up exactly what was missed — and a week none of whose recipes could be read answers
    /// <c>household.meal_plan.recipes_unavailable</c> with nothing written.
    /// </remarks>
    [HttpPost("{weekStart}/shopping-list")]
    [ProducesResponseType<BuiltFromPlanServiceModel>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> BuildList(
        string weekStart,
        BuildListFromPlanViewModel input,
        [FromHeader(Name = IdempotencyPolicy.KeyHeader)] string? idempotencyKey,
        CancellationToken cancellationToken) =>
        this.IdempotentResult(
            await plans.BuildListAsync(weekStart, input, idempotencyKey, cancellationToken),
            built => StatusCode(StatusCodes.Status201Created, built));

    /// <summary>Takes a planned recipe out of the week.</summary>
    [HttpDelete("{weekStart}/recipes/{slotId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Remove(string weekStart, Guid slotId, CancellationToken cancellationToken) =>
        Respond(await plans.RemoveAsync(weekStart, slotId, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);

    private IActionResult Respond(OperationResult result) =>
        result.Succeeded ? NoContent() : this.ProblemFor(result.Error);
}
