using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Community.Domain.Managers.Reviews;

namespace PantryCooks.Community.Api.Controllers;

/// <summary>
/// The signed-in account's own rating of a recipe (<c>/api/v1/me/reviews</c>, routed to Community by the gateway on
/// the account limit; CM-03, RP.3.7).
/// </summary>
/// <remarks>
/// <para>
/// The account is the session's. It is never a field, a query parameter or a header, and a service token is refused:
/// no service rates a recipe for a person (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </para>
/// <para>
/// <b>One rating per account per recipe, and the replace is the operation.</b> There is no <c>POST</c>: sending the
/// <c>PUT</c> twice leaves the same state, so a retry whose first answer was lost costs nothing
/// (<c>.claude/rules/api-contract.md</c>). The database holds the rule as well as the code does — one row per
/// account per recipe, by a unique index.
/// </para>
/// <para>
/// <b>Nothing here makes words public.</b> The stars are in the recipe's average as soon as they are written; the
/// words go to a moderator, and the words a moderator already passed stay public while the new ones wait (RC-11's
/// rule). There is no operation on this route that writes <c>published</c>.
/// </para>
/// <para>
/// No <c>[OperationLimit]</c>: <c>LimitedOperation</c> does not exist yet, as every prompt since RP.0.8 has
/// recorded (<c>.claude/rules/backend.md</c>, "Limits"). The restriction's per-account rate limit is the allowance
/// counted from the account's own queue rows, over the gateway's <c>account</c> policy at the edge.
/// </para>
/// </remarks>
[ApiController]
[Route("api/v1/me/reviews")]
public sealed class MyReviewsController(IMyReviewFacade reviews) : ControllerBase
{
    /// <summary>
    /// This account's rating of one recipe: the stars, the words as it last wrote them, where those words are and
    /// why, and the recipe's own figures beside them.
    /// </summary>
    /// <remarks>
    /// A recipe this account has not rated answers <c>stars: null</c> rather than a 404: a read of your own rating is
    /// a question with an answer either way, and the panel draws "not rated yet" from it.
    /// </remarks>
    [HttpGet("{recipeId:guid}")]
    [ProducesResponseType<MyReviewServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Read(Guid recipeId, CancellationToken cancellationToken) =>
        Respond(await reviews.ReadAsync(recipeId, cancellationToken));

    /// <summary>
    /// Replaces this account's rating of one recipe: one to five stars, and words or none.
    /// </summary>
    /// <remarks>
    /// Changing the stars moves the recipe's average by the difference. New words are sent to a moderator and answer
    /// <c>pending</c>; clearing them takes the published ones down, which needs no decision because it is the
    /// author's own hand. A recipe that is not public answers
    /// <c>community.review.recipe.not_found</c> — the same answer as one that does not exist. An account that has
    /// written as many reviews today as PantryCooks takes answers
    /// <c>community.review.too_many.unprocessable</c>, with its own figures and nobody else's.
    /// </remarks>
    [HttpPut("{recipeId:guid}")]
    [ProducesResponseType<MyReviewServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Write(
        Guid recipeId, WriteReviewViewModel input, CancellationToken cancellationToken) =>
        Respond(await reviews.WriteAsync(recipeId, input, cancellationToken));

    private IActionResult Respond(OperationResult<MyReviewServiceModel> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
