using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Idempotency;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Household.Api.Tenancy;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Managers.ShoppingLists;

namespace PantryCooks.Household.Api.Controllers;

/// <summary>
/// A household's shopping lists (<c>/api/v1/households/{householdSlug}/shopping-lists</c>, SL-01, RP.5.2). Everybody in
/// the household reads and changes them; nobody else is told they exist.
/// </summary>
/// <remarks>
/// No <c>[OperationLimit]</c>: <c>LimitedOperation</c> does not exist yet, as every prompt since RP.0.8 has recorded. A list
/// holds at most 500 lines, and the gateway's account limit bounds the requests.
/// </remarks>
[ApiController]
[HouseholdRoute]
[Route(HouseholdRouteAttribute.Prefix + "/shopping-lists")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
public sealed class ShoppingListsController(IShoppingListFacade lists) : ControllerBase
{
    /// <summary>The household's lists — one, until named lists arrive — made the first time anybody asks.</summary>
    [HttpGet]
    [ProducesResponseType<ShoppingListsServiceModel>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Lists(CancellationToken cancellationToken) =>
        Respond(await lists.ListsAsync(cancellationToken));

    /// <summary>A list and every line on it, oldest first, with the recipes they came from.</summary>
    [HttpGet("{listId:guid}")]
    [ProducesResponseType<ShoppingListServiceModel>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid listId, CancellationToken cancellationToken) =>
        Respond(await lists.GetAsync(listId, cancellationToken));

    /// <summary>
    /// Puts the chosen lines of a recipe on the list, as the cook's page showed them: the serving count and the measuring
    /// system are the page's, and the lines are read from Recipes, never from the request. A recipe that has changed since
    /// the page read it is refused with <c>household.recipe.changed.conflict</c>. Takes an optional
    /// <c>Idempotency-Key</c>, so a second press adds nothing more.
    /// </summary>
    [HttpPost("{listId:guid}/recipes")]
    [ProducesResponseType<AddedToListServiceModel>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> AddRecipe(
        Guid listId,
        AddRecipeToListViewModel input,
        [FromHeader(Name = IdempotencyPolicy.KeyHeader)] string? idempotencyKey,
        CancellationToken cancellationToken) =>
        this.IdempotentResult(
            await lists.AddRecipeAsync(listId, input, idempotencyKey, cancellationToken),
            added => StatusCode(StatusCodes.Status201Created, added));

    /// <summary>Ticks a line off, or puts it back. Two people ticking one line leave it ticked once.</summary>
    [HttpPut("{listId:guid}/lines/{lineId:guid}")]
    [ProducesResponseType<ShoppingListLineServiceModel>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Check(
        Guid listId, Guid lineId, CheckShoppingLineViewModel input, CancellationToken cancellationToken) =>
        Respond(await lists.CheckAsync(listId, lineId, input, cancellationToken));

    /// <summary>Takes a line off the list.</summary>
    [HttpDelete("{listId:guid}/lines/{lineId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Remove(Guid listId, Guid lineId, CancellationToken cancellationToken) =>
        Respond(await lists.RemoveAsync(listId, lineId, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);

    private IActionResult Respond(OperationResult result) =>
        result.Succeeded ? NoContent() : this.ProblemFor(result.Error);
}
