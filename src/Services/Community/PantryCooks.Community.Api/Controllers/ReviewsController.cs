using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Community.Domain.Managers.Reviews;

namespace PantryCooks.Community.Api.Controllers;

/// <summary>
/// A recipe's ratings and its published reviews (<c>/api/v1/reviews</c>, CM-03, RP.3.7): public content, read by
/// anyone.
/// </summary>
/// <remarks>
/// <para>
/// Anonymous, because a recipe page is. The SSR host reads this when it renders a recipe, beside Recipes' own read
/// and with a timeout of its own: a Community that is slow renders a placeholder rather than failing the page
/// (<c>.claude/rules/seo-ssr.md</c>, "Rendering").
/// </para>
/// <para>
/// <b>Published words only</b>, and nothing about who wrote them. A review waiting for a moderator, one refused and
/// one whose author has since rewritten it are none of the public's business
/// (<c>.claude/rules/community.md</c>), and Community holds no profile to put a name to until RP.3.9.
/// </para>
/// <para>
/// The route is not <c>/api/v1/recipes/{id}/reviews</c>: that prefix is Recipes', and a route belongs to exactly one
/// service (<c>.claude/rules/api-contract.md</c>, "Ownership"). The recipe is a query parameter of Community's own
/// route instead.
/// </para>
/// </remarks>
[ApiController]
[AllowAnonymous]
[Route("api/v1/reviews")]
public sealed class ReviewsController(IRecipeReviewFacade reviews) : ControllerBase
{
    /// <summary>
    /// One recipe's figures — the average, how many have rated it and how many of those wrote words — and a page of
    /// its published reviews, most recently published first. <c>cursor</c> is the <c>nextCursor</c> of the page
    /// before.
    /// </summary>
    /// <remarks>
    /// A recipe nobody has rated answers a null average and two counts of nought, which is the truth and not an
    /// absence; so does one Community has not heard of, because the page asking is rendering a recipe Recipes has
    /// already published and nothing about who exists is disclosed either way.
    /// </remarks>
    [HttpGet]
    [ProducesResponseType<RecipeReviewsServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Read(
        [FromQuery] Guid recipe,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        var result = await reviews.ReadAsync(recipe, cursor, limit, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }
}
