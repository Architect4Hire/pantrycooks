using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Managers.RecipeBox;

namespace PantryCooks.Recipes.Api.Controllers;

/// <summary>
/// The signed-in account's recipe box (<c>/api/v1/me/recipe-box</c>, routed to Recipes by the gateway on the
/// account limit; RP.1.19, BR-03): the recipes it has saved, the folders they are shelved on, and the private note
/// on each.
/// </summary>
/// <remarks>
/// <para>
/// Every route is the session's account's. The account is never a field, a query parameter or a header, and a
/// service token is refused: no service reads or changes a person's box for them
/// (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </para>
/// <para>
/// Nothing here is cached at any shared layer and nothing here is public. A recipe the account has not saved, a
/// folder it does not have and another account's anything all answer <c>not_found</c>, so the box never says
/// whether something exists elsewhere.
/// </para>
/// <para>
/// No <c>[OperationLimit]</c>: <c>LimitedOperation</c> does not exist yet, as every prompt since RP.0.8 has
/// recorded (<c>.claude/rules/backend.md</c>, "Limits"). The gateway's <c>account</c> rate-limit policy is what
/// bounds these routes today.
/// </para>
/// </remarks>
[ApiController]
[Route("api/v1/me/recipe-box")]
public sealed class RecipeBoxController(IRecipeBoxFacade box) : ControllerBase
{
    /// <summary>
    /// The box, newest first, a page at a time. <c>folder</c> is a folder's id or <c>unsorted</c>; without one the
    /// whole box is answered. <c>cursor</c> is the <c>nextCursor</c> of the page before.
    /// </summary>
    /// <remarks>
    /// An entry whose recipe can no longer be read — taken down, retired, gone — stays in the box with
    /// <c>available</c> false, the title it was saved under, no slug and no picture. Its note stays with it.
    /// </remarks>
    [HttpGet]
    [ProducesResponseType<RecipeBoxPageServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> List(
        [FromQuery] string? folder,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken) =>
        Respond(await box.ListAsync(folder, cursor, limit, cancellationToken));

    /// <summary>Every folder the account has, with how many recipes are on it, and how many are unsorted.</summary>
    [HttpGet("folders")]
    [ProducesResponseType<RecipeBoxFoldersServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Folders(CancellationToken cancellationToken) =>
        Respond(await box.ListFoldersAsync(cancellationToken));

    /// <summary>A new folder.</summary>
    [HttpPost("folders")]
    [ProducesResponseType<RecipeBoxFolderServiceModel>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> CreateFolder(
        CreateRecipeBoxFolderViewModel input, CancellationToken cancellationToken)
    {
        var result = await box.CreateFolderAsync(input, cancellationToken);

        // 201 with no Location: a folder has no address of its own to point at, and pointing at the collection
        // would name a resource that is not the one just made.
        return result.Succeeded
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : this.ProblemFor(result.Error);
    }

    /// <summary>
    /// Renames a folder, from the version it was read at. A name this account already uses, ignoring case, is
    /// refused with <c>recipes.recipe_box_folder.name_taken.conflict</c>.
    /// </summary>
    [HttpPut("folders/{folderId:guid}")]
    [ProducesResponseType<RecipeBoxFolderServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> RenameFolder(
        Guid folderId, RenameRecipeBoxFolderViewModel input, CancellationToken cancellationToken) =>
        Respond(await box.RenameFolderAsync(folderId, input, cancellationToken));

    /// <summary>
    /// Deletes a folder. <b>Every recipe on it stays in the box</b> and becomes unsorted: tidying up never loses a
    /// recipe or a note.
    /// </summary>
    [HttpDelete("folders/{folderId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> DeleteFolder(Guid folderId, CancellationToken cancellationToken) =>
        Respond(await box.DeleteFolderAsync(folderId, cancellationToken));

    /// <summary>
    /// Which of <c>recipes</c> — recipe ids separated by commas — this account has saved. What a page of cards asks
    /// once, so each card's save button draws the state the server holds.
    /// </summary>
    /// <remarks>Only saved recipes are answered: a recipe missing from the answer is one that is not in the box.</remarks>
    [HttpGet("saves")]
    [ProducesResponseType<RecipeBoxSaveStatesServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> States([FromQuery] string? recipes, CancellationToken cancellationToken) =>
        Respond(await box.StatesAsync(recipes, cancellationToken));

    /// <summary>
    /// Saves a recipe to the box, optionally on a folder.
    /// </summary>
    /// <remarks>
    /// Idempotent: saving a recipe that is already saved answers 200 with the entry rather than creating a second
    /// one, keeps its note and the day it was saved, and shelves it where the request asked. Only a published
    /// recipe can be saved — a draft, a hidden recipe, an account's private copy and a recipe that does not exist
    /// all answer <c>recipes.recipe.not_found</c>.
    /// </remarks>
    [HttpPost("saves")]
    [ProducesResponseType<RecipeBoxEntryServiceModel>(StatusCodes.Status201Created)]
    [ProducesResponseType<RecipeBoxEntryServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Save(SaveRecipeToBoxViewModel input, CancellationToken cancellationToken)
    {
        var result = await box.SaveAsync(input, cancellationToken);
        if (!result.Succeeded)
        {
            return this.ProblemFor(result.Error);
        }

        // 201 with no Location, by the same reasoning as a folder's: a save is read as part of the box or as the
        // state of a card, not at an address of its own.
        return result.Value.Created
            ? StatusCode(StatusCodes.Status201Created, result.Value.Entry)
            : Ok(result.Value.Entry);
    }

    /// <summary>Moves a save onto a folder, or — with a null <c>folderId</c> — off the one it is on.</summary>
    [HttpPut("saves/{recipeId:guid}")]
    [ProducesResponseType<RecipeBoxEntryServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Move(
        Guid recipeId, MoveRecipeBoxSaveViewModel input, CancellationToken cancellationToken) =>
        Respond(await box.MoveAsync(recipeId, input, cancellationToken));

    /// <summary>
    /// Takes a recipe out of the box. <b>Its note goes with it</b>, because the note is the save's (RP.1.19); every
    /// screen that offers this says so first.
    /// </summary>
    [HttpDelete("saves/{recipeId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Unsave(Guid recipeId, CancellationToken cancellationToken) =>
        Respond(await box.UnsaveAsync(recipeId, cancellationToken));

    /// <summary>The private note on a saved recipe. Private to this account, and never rendered on a public page.</summary>
    [HttpGet("saves/{recipeId:guid}/note")]
    [ProducesResponseType<RecipeBoxNoteServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Note(Guid recipeId, CancellationToken cancellationToken) =>
        Respond(await box.GetNoteAsync(recipeId, cancellationToken));

    /// <summary>
    /// Writes the note, from the version it was read at. Blank clears it and the save stays; a write from an older
    /// version is refused with <c>recipes.recipe_box_note.stale.conflict</c> and nothing is written.
    /// </summary>
    [HttpPut("saves/{recipeId:guid}/note")]
    [ProducesResponseType<RecipeBoxNoteServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> WriteNote(
        Guid recipeId, WriteRecipeNoteViewModel input, CancellationToken cancellationToken) =>
        Respond(await box.WriteNoteAsync(recipeId, input, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);

    private IActionResult Respond(OperationResult result) =>
        result.Succeeded ? NoContent() : this.ProblemFor(result.Error);
}
