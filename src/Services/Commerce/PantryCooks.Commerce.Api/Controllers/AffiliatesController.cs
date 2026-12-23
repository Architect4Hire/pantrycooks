using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Commerce.Domain.Facade;
using PantryCooks.Commerce.Domain.Managers.Affiliates;

namespace PantryCooks.Commerce.Api.Controllers;

/// <summary>
/// The affiliate links a public page shows (<c>/api/v1/affiliates</c>, GR-09, RP.4.6): anonymous, and the same for
/// every visitor, which is what lets the page that renders them be identical for everybody.
/// </summary>
/// <remarks>
/// A page that shows one says it is an affiliate link beside it (<c>.claude/rules/community.md</c>, "Sponsored and
/// affiliate"). Neither read takes anything about who is asking, and no answer carries a price.
/// </remarks>
[ApiController]
[AllowAnonymous]
[Route("api/v1/affiliates")]
public sealed class AffiliatesController(IAffiliatePlacementFacade affiliates) : ControllerBase
{
    /// <summary>
    /// The links for a recipe: at most six, one for each piece of equipment and each ingredient that has one, equipment
    /// first. The recipe's page sends what the recipe uses; what has no link is simply not in the answer.
    /// </summary>
    /// <param name="equipment">The keys of its equipment terms, comma-separated.</param>
    /// <param name="ingredients">The keys of its canonical ingredients, comma-separated.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    [HttpGet("for-recipe")]
    [ProducesResponseType<AffiliateLinksServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ForRecipe(
        [FromQuery] string? equipment, [FromQuery] string? ingredients, CancellationToken cancellationToken) =>
        Respond(await affiliates.ForRecipeAsync(equipment, ingredients, cancellationToken));

    /// <summary>
    /// The active links among these, in the order asked for: what an article's product blocks are drawn from. One that
    /// has been turned off is not in the answer, so the page draws nothing for it.
    /// </summary>
    /// <param name="ids">Up to 20 link ids, comma-separated.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    [HttpGet("links")]
    [ProducesResponseType<AffiliateLinksServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Links([FromQuery] string? ids, CancellationToken cancellationToken) =>
        Respond(await affiliates.ByIdAsync(ids, cancellationToken));

    private IActionResult Respond(OperationResult<AffiliateLinksServiceModel> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
