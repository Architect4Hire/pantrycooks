using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Community.Domain.Managers.MadeIts;

namespace PantryCooks.Community.Api.Controllers;

/// <summary>
/// A recipe's "I made it" figures and its gallery (<c>/api/v1/made-its</c>, CM-04, RP.3.8): public content, read by
/// anyone.
/// </summary>
/// <remarks>
/// <para>
/// Anonymous, because a recipe page is. The SSR host reads this when it renders a recipe, beside Recipes' own read
/// and the reviews', and with a timeout of its own: a Community that is slow renders a placeholder rather than
/// failing the page (<c>.claude/rules/seo-ssr.md</c>, "Rendering").
/// </para>
/// <para>
/// <b>Published content only</b>, and nothing about who showed it. A check-in waiting for a moderator, one refused
/// and one whose author has since changed it are none of the public's business
/// (<c>.claude/rules/community.md</c>), and Community holds no profile to put a name to until RP.3.9. The count,
/// though, is every check-in: a cook saying they made a recipe is a fact about the recipe and waits for nobody
/// (PC-336).
/// </para>
/// <para>
/// The route is not <c>/api/v1/recipes/{id}/made-its</c>: that prefix is Recipes', and a route belongs to exactly one
/// service (<c>.claude/rules/api-contract.md</c>, "Ownership"). The recipe is a query parameter of Community's own
/// route instead, as the reviews' is.
/// </para>
/// </remarks>
[ApiController]
[AllowAnonymous]
[Route("api/v1/made-its")]
public sealed class MadeItsController(IRecipeMadeItFacade madeIts) : ControllerBase
{
    /// <summary>
    /// One recipe's figures — how many cooks have made it, and how many of those have something in the gallery — and
    /// a page of that gallery, most recently published first. <c>cursor</c> is the <c>nextCursor</c> of the page
    /// before.
    /// </summary>
    /// <remarks>
    /// A recipe nobody has made answers two counts of nought and an empty gallery, which is the truth and not an
    /// absence; so does one Community has not heard of, because the page asking is rendering a recipe Recipes has
    /// already published and nothing about who exists is disclosed either way.
    /// </remarks>
    [HttpGet]
    [ProducesResponseType<RecipeMadeItsServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Read(
        [FromQuery] Guid recipe,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        var result = await madeIts.ReadAsync(recipe, cursor, limit, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }
}
