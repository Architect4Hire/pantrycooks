using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Editorial.Domain.Facade;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Api.Controllers;

/// <summary>
/// The editorial desk (<c>/api/v1/admin/cms</c>, AD-01): a signed-in person holding one of the four editorial roles —
/// writer, editor, test kitchen or publisher — and nobody else.
/// </summary>
/// <remarks>
/// <para>
/// The role opens the desk; what each role may <em>do</em> to a given piece is the Business's, because it depends on
/// the piece — the state it is in, and whose it is (<c>.claude/rules/tenancy.md</c>, "Authorization"). Every answer
/// carries <c>available</c> and <c>editable</c>, worked out by the server, so no page reasons about states.
/// </para>
/// <para>
/// Every move names the version the caller read the piece at, and is written to the append-only admin audit log in
/// the transaction that makes it (RP.3.1, AD-09). Sending a piece back says why, in the editor's own words, because
/// its writer reads them.
/// </para>
/// </remarks>
[ApiController]
[Authorize(Roles = EditorialRoles.DeskPolicy)]
[Route("api/v1/admin/cms/items")]
public sealed class CmsController(IEditorialDeskFacade desk) : ControllerBase
{
    /// <summary>
    /// The desk, a page at a time, newest change first. <c>state</c> is one of
    /// <c>draft · in-review · approved · scheduled · published · archived</c>, or left out for every state;
    /// <c>kind</c> narrows it to one kind of thing. A cursor carries where the page before ended.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<EditorialDeskServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> List(
        [FromQuery] string? state,
        [FromQuery] string? kind,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken) =>
        Respond(await desk.ListAsync(state, kind, cursor, limit, cancellationToken));

    /// <summary>One piece, and the words an editor last sent it back with.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<EditorialItemDetailServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        Respond(await desk.GetAsync(id, cancellationToken));

    /// <summary>
    /// Creates a draft. Its writer is the session's account and its kind is set here and never changes; a slug
    /// another piece of the same kind already holds is <c>editorial.item.slug.conflict</c>.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<EditorialItemDetailServiceModel>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Create(
        CreateEditorialItemViewModel input, CancellationToken cancellationToken)
    {
        var result = await desk.CreateAsync(input, cancellationToken);

        return result.Succeeded
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Item.Id }, result.Value)
            : this.ProblemFor(result.Error);
    }

    /// <summary>
    /// Saves a draft's own fields, from the version the caller read. A piece that is no longer a draft is
    /// <c>editorial.item.state.conflict</c>; one that changed underneath is <c>editorial.item.stale.conflict</c>. An
    /// omitted <c>slug</c> keeps the current one, because an omission must not destroy a URL.
    /// </summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<EditorialItemDetailServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Save(
        Guid id, SaveEditorialItemViewModel input, CancellationToken cancellationToken) =>
        Respond(await desk.SaveAsync(id, input, cancellationToken));

    /// <summary>
    /// Takes one move through the workflow: <c>submit</c>, <c>approve</c>, <c>request-changes</c>, <c>schedule</c>,
    /// <c>unschedule</c>, <c>publish</c> or <c>archive</c>. A move the caller's roles do not include is
    /// <c>editorial.item.forbidden</c>; one the piece is not in a state for is
    /// <c>editorial.item.state.conflict</c>; one taken from an older version is <c>editorial.item.stale.conflict</c>.
    /// </summary>
    [HttpPost("{id:guid}/transitions")]
    [ProducesResponseType<EditorialItemDetailServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Transition(
        Guid id, TakeEditorialTransitionViewModel input, CancellationToken cancellationToken) =>
        Respond(await desk.TransitionAsync(id, input, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
