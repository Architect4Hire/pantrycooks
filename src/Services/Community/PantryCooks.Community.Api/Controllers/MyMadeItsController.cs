using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Community.Domain.Managers.MadeIts;

namespace PantryCooks.Community.Api.Controllers;

/// <summary>
/// The signed-in account's own "I made it" check-in of a recipe (<c>/api/v1/me/made-its</c>, routed to Community by
/// the gateway on the account limit; CM-04, RP.3.8).
/// </summary>
/// <remarks>
/// <para>
/// The account is the session's. It is never a field, a query parameter or a header, and a service token is refused:
/// no service cooks a recipe for a person (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </para>
/// <para>
/// <b>One check-in per account per recipe per day, and the replace is the operation.</b> There is no <c>POST</c>:
/// sending the <c>PUT</c> twice leaves the same state, so a retry whose first answer was lost costs nothing
/// (<c>.claude/rules/api-contract.md</c>). The database holds the rule as well as the code does — one row per
/// account per recipe per day, by a unique index. There is no field for the day either: a check-in is for today, by
/// the server's clock, and a cook who made it last week says so in the note.
/// </para>
/// <para>
/// <b>Nothing here makes a note or a photograph public.</b> The check-in is in the recipe's count as soon as it is
/// written; what it shows goes to a moderator, and what a moderator already passed stays in the gallery while the new
/// reading waits (RC-11's rule, PC-325). There is no operation on this route that writes <c>published</c>.
/// </para>
/// <para>
/// <b>A member shows their own photographs.</b> Every picture named must be one this account uploaded for a review
/// and that Media has finished; anything else is <c>community.made-it.picture_not_ready.conflict</c>, with the same
/// words whether the picture is someone else's, was never there, or is still rendering (PC-310's rule).
/// </para>
/// <para>
/// No <c>[OperationLimit]</c>: <c>LimitedOperation</c> does not exist yet, as every prompt since RP.0.8 has
/// recorded (<c>.claude/rules/backend.md</c>, "Limits"). The allowance is
/// <c>Community:MadeIts:MaxCheckInsADay</c>, counted from the account's own queue rows, over the gateway's
/// <c>account</c> policy at the edge.
/// </para>
/// </remarks>
[ApiController]
[Route("api/v1/me/made-its")]
public sealed class MyMadeItsController(IMyMadeItFacade madeIts) : ControllerBase
{
    /// <summary>
    /// This account's check-in of one recipe for today: the note and the photographs as it last named them, where
    /// that content is and why, how many days it has made this recipe, and the recipe's own figures beside them.
    /// </summary>
    /// <remarks>
    /// A recipe this account has not checked in on today answers <c>id: null</c> rather than a 404: a read of your
    /// own check-in is a question with an answer either way, and the panel draws "I made this" from it.
    /// <c>timesMade</c> still counts every earlier day.
    /// </remarks>
    [HttpGet("{recipeId:guid}")]
    [ProducesResponseType<MyMadeItServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Read(Guid recipeId, CancellationToken cancellationToken) =>
        Respond(await madeIts.ReadAsync(recipeId, cancellationToken));

    /// <summary>
    /// Replaces this account's check-in of one recipe for today: a note or none, and photographs or none.
    /// </summary>
    /// <remarks>
    /// A new note or a new set of photographs is sent to a moderator and answers <c>pending</c>; clearing both takes
    /// what was published down, which needs no decision because it is the author's own hand, and the check-in still
    /// counts. A recipe that is not public answers <c>community.made-it.recipe.not_found</c> — the same answer as one
    /// that does not exist. An account that has shared as many check-ins today as PantryCooks takes answers
    /// <c>community.made-it.too_many.unprocessable</c>, with its own figures and nobody else's.
    /// </remarks>
    [HttpPut("{recipeId:guid}")]
    [ProducesResponseType<MyMadeItServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Write(
        Guid recipeId, WriteMadeItViewModel input, CancellationToken cancellationToken) =>
        Respond(await madeIts.WriteAsync(recipeId, input, cancellationToken));

    private IActionResult Respond(OperationResult<MyMadeItServiceModel> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
