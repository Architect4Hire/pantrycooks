using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Api.Controllers;

/// <summary>
/// The editors' recipe routes (<c>/api/v1/admin/recipes</c>, RC-01). Reading is the <c>Editor</c>'s, the
/// <c>TestKitchen</c>'s or the <c>Moderator</c>'s, because a tester and a moderator have to read a recipe's version
/// before marking it tested or overriding a tag (RP.1.9); every write is one role's alone — creating, saving and
/// publishing the <c>Editor</c>'s, the test-kitchen mark the <c>TestKitchen</c>'s (RC-10, PC-138), a tag override the
/// <c>Moderator</c>'s (<c>RecipeTagsAdminController</c>). No role implies another. Every change names the version it
/// was read at.
/// </summary>
/// <remarks>
/// The class admits either role and each write narrows it to one, since a role on an action is required as well as
/// the class's: an action added without one is still staff-only, never open to every signed-in person.
/// </remarks>
/// <remarks>
/// There is no public way to write a recipe yet: community submissions are CM-01's, and the test kitchen's and the
/// CMS's workflows are Editorial's (ED-01). Until those arrive this is how a recipe comes to exist, which is also
/// what the slug-redirect behaviour is driven through.
/// </remarks>
[ApiController]
[Authorize(Roles = PlatformRoleNames.Editor + "," + PlatformRoleNames.TestKitchen + "," + PlatformRoleNames.Moderator)]
[Route("api/v1/admin/recipes")]
public sealed class RecipesAdminController(IRecipeAdminFacade recipes) : ControllerBase
{
    /// <summary>
    /// Recipes in slug order, a page at a time. <c>status</c> is one of the recipe states; <c>q</c> matches part of
    /// a title or a slug.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<AdminRecipePageServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> List(
        [FromQuery] string? q,
        [FromQuery] string? status,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken) =>
        Respond(await recipes.ListAsync(q, status, cursor, limit, cancellationToken));

    /// <summary>One recipe in any state, with every slug it has had.</summary>
    [HttpGet("{recipeId:guid}")]
    [ProducesResponseType<AdminRecipeServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(Guid recipeId, CancellationToken cancellationToken) =>
        Respond(await recipes.GetAsync(recipeId, cancellationToken));

    /// <summary>
    /// A new recipe, as a draft. Its slug is the one given, or one taken from the title; either way it is chosen now
    /// and only a rename changes it.
    /// </summary>
    /// <remarks>
    /// A recipe created without <c>ingredientGroups</c> or <c>stepGroups</c> is created with one unnamed, empty
    /// group of each kind (RC-03): a recipe always has at least one, and an unnamed single group draws no heading.
    /// Lines and steps may be created with it; a step cannot reference a line created in the same request, because
    /// that line has no id yet (PC-120).
    /// </remarks>
    [HttpPost]
    [Authorize(Roles = PlatformRoleNames.Editor)]
    [ProducesResponseType<AdminRecipeServiceModel>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Create(CreateRecipeViewModel input, CancellationToken cancellationToken)
    {
        var result = await recipes.CreateAsync(input, cancellationToken);

        return result.Succeeded
            ? CreatedAtAction(nameof(Get), new { recipeId = result.Value.Id }, result.Value)
            : this.ProblemFor(result.Error);
    }

    /// <summary>
    /// Replaces the recipe, from the version it was read at. A <c>slug</c> different from the current one renames
    /// it and keeps the old slug redirecting for good; a null <c>slug</c> leaves it alone.
    /// </summary>
    /// <remarks>
    /// A save from an older version is refused with <c>recipes.recipe.stale.conflict</c>; a slug another recipe has
    /// used, with <c>recipes.recipe.slug_taken.conflict</c>; a picture the photo pipeline has not finished, with
    /// <c>recipes.recipe.picture_not_ready.conflict</c>.
    /// </remarks>
    /// <remarks>
    /// <c>ingredientGroups</c> and <c>stepGroups</c> are the recipe's groups in order, each with the lines or the
    /// steps in it (RC-03, RC-04). A group, a line or a step named by its <c>id</c> is kept; one named without an
    /// id is added; one the recipe has that the list does not name is deleted. <b>Omitting the field leaves the
    /// recipe's grouping, lines and steps exactly as they are</b>, and an explicit empty list clears them back to
    /// one unnamed empty group (PC-116).
    /// </remarks>
    /// <remarks>
    /// A step's <c>ingredientLineIds</c> name the lines it uses. One this same save removes is dropped rather than
    /// left dangling, and the answer's <c>warnings</c> say so (PC-118); one that names no line of this recipe at
    /// all is refused with <c>recipes.recipe.invalid</c> under that step's path.
    /// </remarks>
    [HttpPut("{recipeId:guid}")]
    [Authorize(Roles = PlatformRoleNames.Editor)]
    [ProducesResponseType<AdminRecipeServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Save(
        Guid recipeId, SaveRecipeViewModel input, CancellationToken cancellationToken) =>
        Respond(await recipes.SaveAsync(recipeId, input, cancellationToken));

    /// <summary>
    /// Makes the recipe public, from the version it was read at. Publishing one that is already published changes
    /// nothing but its version.
    /// </summary>
    [HttpPost("{recipeId:guid}/publish")]
    [Authorize(Roles = PlatformRoleNames.Editor)]
    [ProducesResponseType<AdminRecipeServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Publish(
        Guid recipeId, PublishRecipeViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return Respond(await recipes.PublishAsync(recipeId, input.Version, cancellationToken));
    }

    /// <summary>
    /// The test kitchen marks an editorial recipe tested, or takes the mark off, from the version it was read at
    /// (RC-10). The <c>TestKitchen</c> role's alone: an editor cannot, and no field of a save can (PC-138).
    /// </summary>
    /// <remarks>
    /// Marking a recipe that is already marked, or unmarking one that is not, changes nothing — not its version and
    /// not the date it was first marked. A recipe that is not editorial is refused with
    /// <c>recipes.recipe.not_testable.unprocessable</c>. Interim: ED-01's workflow in Editorial takes this over with
    /// <c>RecipeTested</c> (RP.4.2), and this route goes with it.
    /// </remarks>
    [HttpPut("{recipeId:guid}/test-kitchen")]
    [Authorize(Roles = PlatformRoleNames.TestKitchen)]
    [ProducesResponseType<AdminRecipeServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> TestKitchen(
        Guid recipeId, TestKitchenViewModel input, CancellationToken cancellationToken) =>
        Respond(await recipes.MarkTestedAsync(recipeId, input, cancellationToken));

    /// <summary>
    /// The ingredient lines waiting for a person (RP.1.8, PC-145): every line the parser was not sure of, oldest first,
    /// with the recipe it is in and the version to confirm it from, and the parser's reasons. A page at a time;
    /// <c>cursor</c> is the <c>nextCursor</c> of the page before.
    /// </summary>
    [HttpGet("ingredient-lines/needs-review")]
    [ProducesResponseType<AdminLineReviewPageServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> NeedsReview(
        [FromQuery] string? cursor, [FromQuery] int? limit, CancellationToken cancellationToken) =>
        Respond(await recipes.ReviewQueueAsync(cursor, limit, cancellationToken));

    /// <summary>
    /// A person's reading of one ingredient line, from the version the recipe was read at (RP.1.8, PC-145): the
    /// amount, unit, ingredient, item, preparation and optional flag as they should be. It replaces the parser's, is
    /// <c>confirmed</c> from then on, and stays until the line's text changes — a save that keeps the text keeps it.
    /// </summary>
    /// <remarks>
    /// Every field is the whole answer: one left out is cleared, so a line that names no ingredient ("6-inch wooden
    /// skewers") is confirmed by sending none. An ingredient is named by its key and must be one the catalogue offers.
    /// The line's text is never changed here.
    /// </remarks>
    [HttpPut("{recipeId:guid}/ingredient-lines/{lineId:guid}/parse")]
    [Authorize(Roles = PlatformRoleNames.Editor)]
    [ProducesResponseType<AdminRecipeServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> ConfirmLine(
        Guid recipeId, Guid lineId, ConfirmIngredientLineViewModel input, CancellationToken cancellationToken) =>
        Respond(await recipes.ConfirmLineAsync(recipeId, lineId, input, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
