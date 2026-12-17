using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Community.Domain.Managers.Reports;

namespace PantryCooks.Community.Api.Controllers;

/// <summary>
/// What this account has reported (<c>/api/v1/me/reports</c>, routed to Community by the gateway on the account
/// limit; CM-13, RP.3.10).
/// </summary>
/// <remarks>
/// <para>
/// The account is the session's. It is never a field, a query parameter or a header, and a service token is refused:
/// no service reports anything (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </para>
/// <para>
/// <b>What a report does.</b> It puts the thing it is about back in front of a moderator, with what the member said
/// beside it, and it decides nothing: a person makes every moderation decision
/// (<c>.claude/rules/community.md</c>, "Moderation"). A refusal then takes down the reading the public was reading,
/// which is what "reported content leaves the site" means here (PC-358).
/// </para>
/// <para>
/// <b>The answer says nothing about moderation.</b> A thing already refused, one that was never public and one
/// somebody else reported first all answer alike, so the button is never a way to ask what the queue holds. A thing
/// that does not exist and one nobody may read answer alike too
/// (<c>.claude/rules/api-contract.md</c>, "Shapes").
/// </para>
/// <para>
/// <b>Reporting the same thing twice replaces what was said</b> and makes no second row, so a retry whose first
/// answer was lost costs nothing and the figure a moderator reads is how many people objected.
/// </para>
/// <para>
/// No <c>[OperationLimit]</c>: <c>LimitedOperation</c> does not exist yet, as every prompt since RP.0.8 has recorded
/// (<c>.claude/rules/backend.md</c>, "Limits"). The allowance is <c>Community:Reports:MaxReportsADay</c>, counted
/// from the account's own rows, over the gateway's <c>account</c> policy at the edge.
/// </para>
/// </remarks>
[ApiController]
[Route("api/v1/me/reports")]
public sealed class MyReportsController(IMyReportFacade reports) : ControllerBase
{
    /// <summary>One page of what this account has reported, newest first.</summary>
    /// <remarks>
    /// What it reported and what it said, and nothing of what was decided: a decision about somebody else's content
    /// is between the moderators and its author.
    /// </remarks>
    [HttpGet]
    [ProducesResponseType<MyReportsPageServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Read(
        [FromQuery] string? cursor, [FromQuery] int? limit, CancellationToken cancellationToken) =>
        Respond(await reports.ReadAsync(cursor, limit, cancellationToken));

    /// <summary>
    /// Reports a review, a check-in or a cook, which asks a moderator to look at it again.
    /// </summary>
    /// <remarks>
    /// A review and a check-in are named by their id; a cook by the handle their profile is read at — the only
    /// public name a cook has (PC-348). An account that has reported as many things today as PantryCooks takes
    /// answers <c>community.report.too_many.unprocessable</c>, with its own figures and nobody else's.
    /// </remarks>
    [HttpPost]
    [ProducesResponseType<MyReportServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(
        StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Write(WriteReportViewModel input, CancellationToken cancellationToken) =>
        Respond(await reports.WriteAsync(input, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
