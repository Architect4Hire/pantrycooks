using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Editorial.Domain.Facade;
using PantryCooks.Editorial.Domain.Managers.TestKitchen;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Api.Controllers;

/// <summary>
/// The test kitchen (<c>/api/v1/admin/cms/recipe-tests</c>, ED-01, RP.4.2): which recipes PantryCooks' own kitchen
/// has cooked, when, and what it found.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading is the desk's; writing is the test kitchen's.</b> All four editorial roles open these reads, as they
/// open the rest of the desk (PC-367) — an editor placing a recipe in an article wants to know whether the kitchen
/// has cooked it — and <see cref="Record"/> and <see cref="Withdraw"/> are the <c>TestKitchen</c> role's alone, which
/// is the work RP.4.1 left the fourth role without. No role implies another
/// (<c>.claude/rules/auth.md</c>): a writer, an editor and a publisher all get 403 on a write here.
/// </para>
/// <para>
/// A verdict is kept under the recipe's own id, so recording one twice writes one row. Every write names the
/// version the caller read it at — <c>0</c> for a recipe the kitchen has never recorded anything about — and is
/// written to the append-only admin audit log in the transaction that makes it (RP.3.1, AD-09), with
/// <c>Editorial.RecipeTested.v1</c> in the outbox beside it. Recipes consumes that and decides what the recipe's own
/// mark becomes.
/// </para>
/// </remarks>
[ApiController]
[Authorize(Roles = EditorialRoles.DeskPolicy)]
[Route("api/v1/admin/cms/recipe-tests")]
public sealed class RecipeTestsController(IRecipeTestFacade tests) : ControllerBase
{
    /// <summary>
    /// The kitchen's verdicts, a page at a time, newest change first. <c>state</c> is <c>tested</c> or
    /// <c>withdrawn</c>, or left out for both. A cursor carries where the page before ended.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<RecipeTestDeskServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> List(
        [FromQuery] string? state,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken) =>
        Respond(await tests.ListAsync(state, cursor, limit, cancellationToken));

    /// <summary>One recipe's verdict.</summary>
    [HttpGet("{recipeId:guid}")]
    [ProducesResponseType<RecipeTestServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(Guid recipeId, CancellationToken cancellationToken) =>
        Respond(await tests.GetAsync(recipeId, cancellationToken));

    /// <summary>
    /// Which recipe the slug on a page names, and the verdict the kitchen has already recorded about it: how a tester
    /// finds the recipe they have just cooked. A slug the recipe has since left still finds it.
    /// </summary>
    /// <remarks>
    /// Read from Recipes, which owns it. A recipe nobody has, and an account's own private copy, answer alike
    /// (PC-136); a recipe from any other source is <c>editorial.recipe-test.not_testable.unprocessable</c>, because
    /// only our own editorial recipes are tested and a source never changes.
    /// </remarks>
    [HttpGet("recipes/{slug}")]
    [ProducesResponseType<RecipeTestSubjectServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> FindRecipe(string slug, CancellationToken cancellationToken) =>
        Respond(await tests.FindRecipeAsync(slug, cancellationToken));

    /// <summary>
    /// Records the kitchen's verdict about a recipe: the mark, and what the kitchen found. <c>version</c> is what the
    /// caller read it at, or 0 for a recipe with none. The date is the server's — it is set when the recipe becomes
    /// tested and is not moved by a later edit to the notes.
    /// </summary>
    [HttpPut("{recipeId:guid}")]
    [ProducesResponseType<RecipeTestServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> Record(
        Guid recipeId, RecordRecipeTestViewModel input, CancellationToken cancellationToken) =>
        Respond(await tests.RecordAsync(recipeId, input, cancellationToken));

    /// <summary>
    /// Takes the verdict back: the badge comes off the recipe and the notes go with it. The row stays, so the next
    /// verdict is newer than this one. A verdict already withdrawn answers as it stands and writes nothing.
    /// </summary>
    [HttpDelete("{recipeId:guid}")]
    [ProducesResponseType<RecipeTestServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Withdraw(
        Guid recipeId, [FromQuery] int version, CancellationToken cancellationToken) =>
        Respond(await tests.WithdrawAsync(recipeId, version, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
