using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Editorial.Domain.Facade;
using PantryCooks.Editorial.Domain.Managers.Contributors;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Api.Controllers;

/// <summary>
/// The desk's contributors (<c>/api/v1/admin/cms/contributors</c>, ED-09, RP.4.3): the pages whose names go under a
/// piece's title, and whose addresses a byline links to.
/// </summary>
/// <remarks>
/// <para>
/// A contributor's page is a piece of editorial content of kind <c>contributor</c>, so this controller makes one and
/// changes its fields, and <b>every move through the workflow is taken on the desk's own transitions route</b>
/// (<c>POST /api/v1/admin/cms/items/{id}/transitions</c>): there is one state machine on this desk, and a second
/// route for taking a profile through it would be a second answer to "what may happen to this next" (PC-363).
/// </para>
/// <para>
/// So a profile becomes public the way everything else does — an editor passes it, a publisher publishes it — and
/// because <c>approve</c> is refused to a piece's own writer, nobody publishes their own bio.
/// </para>
/// </remarks>
[ApiController]
[Authorize(Roles = EditorialRoles.DeskPolicy)]
[Route("api/v1/admin/cms/contributors")]
public sealed class ContributorsDeskController(IContributorDeskFacade contributors) : ControllerBase
{
    /// <summary>
    /// The desk's contributors, a page at a time, newest change first. <c>state</c> is one of
    /// <c>draft · in-review · approved · scheduled · published · archived</c>, or left out for every state.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<ContributorDeskServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> List(
        [FromQuery] string? state,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken) =>
        Respond(await contributors.ListAsync(state, cursor, limit, cancellationToken));

    /// <summary>One contributor, whatever state their page is in.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<ContributorServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        Respond(await contributors.GetAsync(id, cancellationToken));

    /// <summary>
    /// Creates a contributor's page as a draft. Its writer is the session's account, and <c>mine</c> says whether
    /// this is that account's own byline — an account id is never a request field. An address another contributor
    /// holds is <c>editorial.item.slug.conflict</c>.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<ContributorServiceModel>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Create(
        CreateContributorViewModel input, CancellationToken cancellationToken)
    {
        var result = await contributors.CreateAsync(input, cancellationToken);

        return result.Succeeded
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Item.Id }, result.Value)
            : this.ProblemFor(result.Error);
    }

    /// <summary>
    /// Saves a contributor's page, from the version the caller read. A page that is no longer a draft is
    /// <c>editorial.item.state.conflict</c>; one that changed underneath is <c>editorial.item.stale.conflict</c>. An
    /// omitted <c>slug</c> keeps the current one, because an omission must not destroy a URL.
    /// </summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<ContributorServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Save(
        Guid id, SaveContributorViewModel input, CancellationToken cancellationToken) =>
        Respond(await contributors.SaveAsync(id, input, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
