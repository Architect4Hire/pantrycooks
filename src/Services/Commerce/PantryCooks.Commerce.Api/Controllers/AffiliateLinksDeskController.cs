using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Commerce.Domain.Facade;
using PantryCooks.Commerce.Domain.Managers.Affiliates;

namespace PantryCooks.Commerce.Api.Controllers;

/// <summary>
/// The desk's affiliate links (<c>/api/v1/admin/commerce/affiliate-links</c>, GR-09, RP.4.6). Any of the four editorial
/// roles reads them, because an article's writer picks one; only an <c>Editor</c> changes one. Every change names the
/// version it was read at and is written to the admin audit log in the save that makes it. There is no delete: a link
/// is turned off, because an article may hold its id.
/// </summary>
[ApiController]
[Authorize(Roles = AffiliateRoles.DeskPolicy)]
[Route("api/v1/admin/commerce/affiliate-links")]
public sealed class AffiliateLinksDeskController(IAffiliateDeskFacade desk) : ControllerBase
{
    /// <summary>
    /// The links, newest change first, a page at a time. <c>state</c> is <c>active</c>, <c>off</c> or <c>all</c> (the
    /// default); <c>kind</c> is <c>equipment</c> or <c>ingredient</c>; <c>q</c> matches a product, a retailer or what
    /// the link is for.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<AffiliateDeskPageServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> List(
        [FromQuery] string? state, [FromQuery] string? kind, [FromQuery] string? q, [FromQuery] string? cursor, [FromQuery] int? limit,
        CancellationToken cancellationToken) =>
        Respond(await desk.ListAsync(state, kind, q, cursor, limit, cancellationToken));

    /// <summary>What a link may be for: up to 20 of Catalog's offered equipment or ingredients, by name.</summary>
    [HttpGet("subjects")]
    [ProducesResponseType<AffiliateSubjectsServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Subjects(
        [FromQuery] string? kind, [FromQuery] string? q, CancellationToken cancellationToken) =>
        Respond(await desk.SubjectsAsync(kind, q, cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<AffiliateLinkDeskServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        Respond(await desk.GetAsync(id, cancellationToken));

    /// <summary>Adds a link, active at once: every recipe that uses what it is for shows it from the next read.</summary>
    [HttpPost]
    [Authorize(Roles = AffiliateRoles.Keeper)]
    [ProducesResponseType<AffiliateLinkDeskServiceModel>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Create(CreateAffiliateLinkViewModel input, CancellationToken cancellationToken)
    {
        var result = await desk.CreateAsync(input, cancellationToken);
        return result.Succeeded
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : this.ProblemFor(result.Error);
    }

    /// <summary>Replaces what a link says, from the version the caller read. Whether it is on is the two routes below's.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Roles = AffiliateRoles.Keeper)]
    [ProducesResponseType<AffiliateLinkDeskServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Save(Guid id, SaveAffiliateLinkViewModel input, CancellationToken cancellationToken) =>
        Respond(await desk.SaveAsync(id, input, cancellationToken));

    /// <summary>Stops showing a link everywhere. It is kept, and an article that names it draws nothing in its place.</summary>
    [HttpPost("{id:guid}/turn-off")]
    [Authorize(Roles = AffiliateRoles.Keeper)]
    [ProducesResponseType<AffiliateLinkDeskServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> TurnOff(Guid id, AffiliateLinkStateViewModel input, CancellationToken cancellationToken) =>
        Respond(await desk.TurnOffAsync(id, input, cancellationToken));

    [HttpPost("{id:guid}/turn-on")]
    [Authorize(Roles = AffiliateRoles.Keeper)]
    [ProducesResponseType<AffiliateLinkDeskServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> TurnOn(Guid id, AffiliateLinkStateViewModel input, CancellationToken cancellationToken) =>
        Respond(await desk.TurnOnAsync(id, input, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
