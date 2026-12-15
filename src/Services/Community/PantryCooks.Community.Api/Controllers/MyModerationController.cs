using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Community.Domain.Managers.Moderation;

namespace PantryCooks.Community.Api.Controllers;

/// <summary>
/// What moderation has decided about the signed-in account's own submissions
/// (<c>/api/v1/me/moderation</c>, routed to Community by the gateway on the account limit; CM-01, RP.3.5).
/// </summary>
/// <remarks>
/// <para>
/// The author's half of "why was my recipe not published" (PC-305). The recipe's own state — waiting, published,
/// refused, and whether its author may still change it — is Recipes' (<c>/api/v1/me/submissions</c>); the
/// <b>reason</b> is here, because a decision carries none on the wire (PC-257) and the words stay in the service
/// where a moderator wrote them. Neither service calls the other; the author's page reads both.
/// </para>
/// <para>
/// Every row is this account's own, by the author key the queue was written with. A <c>subject</c> narrows those
/// rows and can never widen them, so naming someone else's recipe answers nothing rather than something.
/// </para>
/// <para>
/// No <c>[OperationLimit]</c>: <c>LimitedOperation</c> does not exist yet, as every prompt since RP.0.8 has
/// recorded (<c>.claude/rules/backend.md</c>, "Limits"). The gateway's <c>account</c> policy bounds this route.
/// </para>
/// </remarks>
[ApiController]
[Route("api/v1/me/moderation")]
public sealed class MyModerationController(IAuthorModerationFacade decisions) : ControllerBase
{
    /// <summary>
    /// What has been decided about this account's own submissions, the most recently queued first, a page at a time.
    /// <c>service</c> and <c>subject</c> narrow it to one service's things or to one of them; <c>cursor</c> is the
    /// <c>nextCursor</c> of the page before.
    /// </summary>
    /// <remarks>
    /// A row carries what was decided, the moderator's words and when, and every decision ever taken on it — a
    /// recipe sent back, fixed and sent again keeps the first decision as well as the second (PC-256). It carries no
    /// moderator: the platform decided, and a person is not answerable to the author of what they refused. It
    /// carries no model's score either: what a model read in an item is advice to a moderator.
    /// </remarks>
    [HttpGet("decisions")]
    [ProducesResponseType<AuthorModerationPageServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Decisions(
        [FromQuery] string? service,
        [FromQuery] Guid? subject,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        var result = await decisions.ListAsync(service, subject, cursor, limit, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }
}
