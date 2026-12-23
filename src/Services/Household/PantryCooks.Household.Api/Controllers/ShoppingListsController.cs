using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Idempotency;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Household.Api.Tenancy;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Managers.ShoppingLists;
using PantryCooks.Household.Domain.Managers.Stores;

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
    /// <summary>The household's lists, oldest first, each with how many things are to buy; the first made when anybody first asks.</summary>
    [HttpGet]
    [ProducesResponseType<ShoppingListsServiceModel>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Lists(CancellationToken cancellationToken) =>
        Respond(await lists.ListsAsync(cancellationToken));

    /// <summary>
    /// A list: every line as it was added, oldest first, with the recipes they came from, and the list as a cook reads it —
    /// the same ingredient from several recipes as one thing, its amounts added up where the units allow (RP.5.3).
    /// </summary>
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

    /// <summary>
    /// Puts something a cook typed on the list, as they wrote it — "paper towels", "2 packs of dish soap" (SL-07, RP.5.6).
    /// It is an ingredient only when <c>ingredientKey</c> names the one the cook chose for it; the words are never matched
    /// to one here. One the list cannot name is refused with <c>household.shopping_list.ingredient_unknown.unprocessable</c>,
    /// and the words alone may still be added. Takes an optional <c>Idempotency-Key</c>, so a second press adds nothing more.
    /// </summary>
    [HttpPost("{listId:guid}/lines")]
    [ProducesResponseType<AddedToListServiceModel>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> AddItem(
        Guid listId,
        AddItemToListViewModel input,
        [FromHeader(Name = IdempotencyPolicy.KeyHeader)] string? idempotencyKey,
        CancellationToken cancellationToken) =>
        this.IdempotentResult(
            await lists.AddItemAsync(listId, input, idempotencyKey, cancellationToken),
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

    /// <summary>
    /// Ticks off, or puts back, the lines one thing on the list was made of — an entry's <c>from</c> — in one go (RP.5.3).
    /// A line added since the page read the list is not among them, and is left as it is. Answers the list as it now reads.
    /// </summary>
    [HttpPost("{listId:guid}/lines/check")]
    [ProducesResponseType<ShoppingListServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> CheckLines(
        Guid listId, CheckShoppingLinesViewModel input, CancellationToken cancellationToken) =>
        Respond(await lists.CheckLinesAsync(listId, input, cancellationToken));

    /// <summary>
    /// Takes the lines one thing on the list was made of off it (RP.5.3). A line already gone is gone, so a second press
    /// changes nothing. Answers the list as it now reads.
    /// </summary>
    [HttpPost("{listId:guid}/lines/remove")]
    [ProducesResponseType<ShoppingListServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> RemoveLines(
        Guid listId, RemoveShoppingLinesViewModel input, CancellationToken cancellationToken) =>
        Respond(await lists.RemoveLinesAsync(listId, input, cancellationToken));

    /// <summary>
    /// The store the list is being shopped at, whose aisle order it is read in, or <c>null</c> for Catalog's own (RP.5.4).
    /// Answers the list as it now reads.
    /// </summary>
    [HttpPut("{listId:guid}/store")]
    [ProducesResponseType<ShoppingListServiceModel>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ChooseStore(Guid listId, ChooseStoreViewModel input, CancellationToken cancellationToken) =>
        Respond(await lists.ChooseStoreAsync(listId, input, cancellationToken));

    /// <summary>A new, empty list (SL-05, RP.5.5), by a name no other list in the household has, ignoring case.</summary>
    [HttpPost]
    [ProducesResponseType<ShoppingListSummaryServiceModel>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Create(ShoppingListNameViewModel input, CancellationToken cancellationToken)
    {
        var created = await lists.CreateListAsync(input, cancellationToken);
        return created.Succeeded ? StatusCode(StatusCodes.Status201Created, created.Value) : this.ProblemFor(created.Error);
    }

    /// <summary>A list's new name.</summary>
    [HttpPut("{listId:guid}")]
    [ProducesResponseType<ShoppingListSummaryServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Rename(Guid listId, ShoppingListNameViewModel input, CancellationToken cancellationToken) =>
        Respond(await lists.RenameListAsync(listId, input, cancellationToken));

    /// <summary>
    /// Deletes a list and everything on it. The page asks first; the household's only list is refused with
    /// <c>household.shopping_list.last.unprocessable</c>, because one always stays.
    /// </summary>
    [HttpDelete("{listId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Delete(Guid listId, CancellationToken cancellationToken) =>
        Respond(await lists.DeleteListAsync(listId, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);

    private IActionResult Respond(OperationResult result) =>
        result.Succeeded ? NoContent() : this.ProblemFor(result.Error);
}
