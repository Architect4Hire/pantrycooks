using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Tags;

namespace PantryCooks.Recipes.Api.Controllers;

/// <summary>
/// A recipe's diet tags and allergen flags as staff change them (RP.1.9, RC-07): a moderator's override of one tag,
/// with a reason, and the append-only record of every override. The tags themselves are worked out from the recipe's
/// ingredients on every read and are on the recipe's own answers; nothing here changes the rules' result.
/// </summary>
/// <remarks>
/// Reading the record is staff's (the <c>Editor</c>, <c>TestKitchen</c> and <c>Moderator</c> roles, as reading a
/// recipe is); overriding is the <c>Moderator</c>'s alone (RC-07: "editable by moderators").
/// </remarks>
[ApiController]
[Authorize(Roles = PlatformRoleNames.Editor + "," + PlatformRoleNames.TestKitchen + "," + PlatformRoleNames.Moderator)]
[Route("api/v1/admin/recipes/{recipeId:guid}/tags")]
public sealed class RecipeTagsAdminController(IRecipeTagFacade tags) : ControllerBase
{
    /// <summary>
    /// Overrides one tag, from the version the recipe was read at: <c>state</c> one of the tag's own — an allergen's
    /// <c>contains</c>, <c>does-not-contain</c> or <c>not-confirmed</c>; a diet's <c>suitable</c>, <c>not-suitable</c>
    /// or <c>not-confirmed</c> — or null to clear the override. A <c>reason</c> is required either way, and the action
    /// is recorded.
    /// </summary>
    /// <remarks>
    /// An override that tells a cook they may go ahead — <c>does-not-contain</c>, <c>suitable</c> — holds only for the
    /// ingredient lines the recipe has now: when they change, it lapses and the computed state shows again. Any other
    /// override holds until it is cleared.
    /// </remarks>
    [HttpPut("{tag}")]
    [Authorize(Roles = PlatformRoleNames.Moderator)]
    [ProducesResponseType<AdminRecipeServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Set(
        Guid recipeId, string tag, SetRecipeTagViewModel input, CancellationToken cancellationToken) =>
        Respond(await tags.SetAsync(recipeId, tag, input, cancellationToken));

    /// <summary>Every override set or cleared on the recipe's tags, newest first, with who, when and why.</summary>
    [HttpGet("audit")]
    [ProducesResponseType<IReadOnlyList<RecipeTagAuditServiceModel>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Audit(Guid recipeId, CancellationToken cancellationToken) =>
        Respond(await tags.AuditAsync(recipeId, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
