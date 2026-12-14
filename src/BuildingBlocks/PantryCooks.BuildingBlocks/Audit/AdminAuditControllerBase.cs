using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.BuildingBlocks.Audit;

/// <summary>
/// The admin audit log's read view (RP.3.1, AD-09), as every service answers it: one page of its own recorded
/// actions, newest first. A service's Api declares the concrete controller with its own route —
/// <c>api/v1/admin/&lt;service&gt;/audit</c> — which the gateway already sends to that service by its existing admin
/// prefix, so no new edge route is added for it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Only <c>PlatformAdmin</c> reads it.</b> No other platform role may, on its own service or any other: a
/// moderator's own actions are not a moderator's to review (<c>.claude/rules/auth.md</c>, "Authorization"). The
/// role is assigned explicitly and audited, and none implies another.
/// </para>
/// <para>
/// The view is the service's own rows only. Nothing joins across a schema
/// (<c>.claude/rules/services.md</c>, "Data ownership"), so an administrator's page reads the services it wants
/// side by side rather than asking one service for all of them.
/// </para>
/// </remarks>
[ApiController]
[Authorize(Roles = PlatformRoleNames.PlatformAdmin)]
public abstract class AdminAuditControllerBase(IAdminAuditFacade audit) : ControllerBase
{
    /// <summary>
    /// This service's recorded admin and moderator actions, newest first: what was done, to what, by which account,
    /// in which role, why, and when.
    /// </summary>
    /// <param name="action">One declared action's name, e.g. <c>recipes.recipe.published</c>.</param>
    /// <param name="subject">One subject kind, e.g. <c>recipe</c>.</param>
    /// <param name="subjectId">One record's id: every action taken on that one thing.</param>
    /// <param name="actor">One account's actions.</param>
    /// <param name="from">The earliest action to answer, inclusive.</param>
    /// <param name="to">The latest, exclusive.</param>
    /// <param name="cursor">The <c>nextCursor</c> of the page before.</param>
    /// <param name="limit">How many rows to answer.</param>
    [HttpGet]
    [ProducesResponseType<AdminAuditPageServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Read(
        [FromQuery] string? action,
        [FromQuery] string? subject,
        [FromQuery] Guid? subjectId,
        [FromQuery] Guid? actor,
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        var result = await audit.ReadAsync(
            new AdminAuditQuery(action, subject, subjectId, actor, from, to, cursor, limit), cancellationToken);

        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }
}
