using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Community.Domain.Managers.Moderation;

namespace PantryCooks.Community.Api.Controllers;

/// <summary>
/// The moderation queue (<c>/api/v1/admin/moderation</c>, AD-02): a signed-in person holding the <c>Moderator</c>
/// platform role, and no one else. One queue for submissions, reviews, photographs and reports
/// (<c>.claude/rules/community.md</c>, "Moderation").
/// </summary>
/// <remarks>
/// <para>
/// There is no route that puts something in the queue. A service submits an item by publishing its own event, so
/// nothing can be queued in another account's name, and nothing user-generated reaches the public without passing
/// here.
/// </para>
/// <para>
/// Every decision names the version the item was read at, and is written to the append-only admin audit log in the
/// transaction that records it (RP.3.1, AD-09). A refusal and a request for changes say why, in the moderator's own
/// words.
/// </para>
/// </remarks>
[ApiController]
[Authorize(Roles = PlatformRoleNames.Moderator)]
[Route("api/v1/admin/moderation/items")]
public sealed class ModerationController(IModerationFacade moderation) : ControllerBase
{
    /// <summary>
    /// The queue, a page at a time. <c>state</c> is <c>pending</c> (the default), <c>approved</c>, <c>rejected</c>,
    /// <c>changes-requested</c> or <c>all</c>; <c>kind</c> narrows it to one kind of thing; <c>sort</c> is
    /// <c>queued</c> (the default, oldest first) or <c>risk</c>, which puts what a model scored highest first and
    /// every unscored item after it. A cursor carries the order it was written in, and is refused by the other.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<ModerationQueueServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> List(
        [FromQuery] string? state,
        [FromQuery] string? kind,
        [FromQuery] string? sort,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken) =>
        Respond(await moderation.ListAsync(state, kind, sort, cursor, limit, cancellationToken));

    /// <summary>One item and every decision ever taken on it, oldest first.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<ModerationItemDetailServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        Respond(await moderation.GetAsync(id, cancellationToken));

    /// <summary>
    /// Decides the item, from the version it was read at: <c>approved</c>, <c>rejected</c> or
    /// <c>changes-requested</c>. A refusal and a request for changes are refused without a reason; a decision from an
    /// older version is <c>community.moderation-item.stale.conflict</c>, and one already taken is
    /// <c>community.moderation-item.decided.conflict</c>.
    /// </summary>
    [HttpPost("{id:guid}/decisions")]
    [ProducesResponseType<ModerationItemDetailServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Decide(
        Guid id, DecideModerationItemViewModel input, CancellationToken cancellationToken) =>
        Respond(await moderation.DecideAsync(id, input, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
