using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Catalog.Domain.Facade;
using PantryCooks.Catalog.Domain.Managers.Taxonomy;

namespace PantryCooks.Catalog.Api.Controllers;

/// <summary>
/// The taxonomy editors' routes (<c>/api/v1/admin/catalog/taxonomy</c>, AD-04, RP.4.5): a signed-in person holding the
/// <c>Editor</c> platform role, and no one else, as the ingredients' are (PC-58). Every change names the version it was
/// read at. There is no delete: a term is retired, or merged into the one it duplicates.
/// </summary>
[ApiController]
[Authorize(Roles = PlatformRoleNames.Editor)]
[Route("api/v1/admin/catalog/taxonomy")]
public sealed class TaxonomyAdminController(ITaxonomyAdminFacade taxonomy) : ControllerBase
{
    /// <summary>
    /// Terms by facet and then key, a page at a time. <c>state</c> is <c>active</c> (the default), <c>retired</c>,
    /// <c>merged</c> or <c>all</c>; <c>q</c> matches any part of a name or a key.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<AdminTaxonomyTermPageServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> List(
        [FromQuery] string? facet, [FromQuery] string? state, [FromQuery] string? q, [FromQuery] string? cursor, [FromQuery] int? limit,
        CancellationToken cancellationToken) =>
        Respond(await taxonomy.ListAsync(facet, state, q, cursor, limit, cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<AdminTaxonomyTermServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        Respond(await taxonomy.GetAsync(id, cancellationToken));

    /// <summary>Creates a term. Its key is its hub's address for good, so one any term of the facet ever had is refused.</summary>
    [HttpPost]
    [ProducesResponseType<AdminTaxonomyTermServiceModel>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Create(CreateTaxonomyTermViewModel input, CancellationToken cancellationToken)
    {
        var result = await taxonomy.CreateAsync(input, cancellationToken);
        return result.Succeeded
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : this.ProblemFor(result.Error);
    }

    /// <summary>
    /// Replaces the term's names and, when <c>landing</c> is sent, its hub's copy: left out, the copy is kept; an
    /// empty list clears it. Every recipe and page that shows the term reads the new words without a save of its own.
    /// </summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<AdminTaxonomyTermServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Save(Guid id, SaveTaxonomyTermViewModel input, CancellationToken cancellationToken) =>
        Respond(await taxonomy.SaveAsync(id, input, cancellationToken));

    /// <summary>
    /// Merges the term into another of its facet, <b>for good</b>, and answers the one that is left: every recipe that
    /// has it is given the other instead, and its hub's address redirects. The recipes follow within a minute or so,
    /// because they are another service's.
    /// </summary>
    [HttpPost("{id:guid}/merge")]
    [ProducesResponseType<AdminTaxonomyTermServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Merge(Guid id, MergeTaxonomyTermViewModel input, CancellationToken cancellationToken) =>
        Respond(await taxonomy.MergeAsync(id, input, cancellationToken));

    /// <summary>
    /// Stops offering the term: no recipe may be given it, no visitor is shown it, and its hub is gone. A recipe that
    /// has it keeps it, so reinstating it puts everything back.
    /// </summary>
    [HttpPost("{id:guid}/retire")]
    [ProducesResponseType<AdminTaxonomyTermServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Retire(Guid id, TaxonomyTermStateViewModel input, CancellationToken cancellationToken) =>
        Respond(await taxonomy.RetireAsync(id, input, cancellationToken));

    [HttpPost("{id:guid}/reinstate")]
    [ProducesResponseType<AdminTaxonomyTermServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Reinstate(Guid id, TaxonomyTermStateViewModel input, CancellationToken cancellationToken) =>
        Respond(await taxonomy.ReinstateAsync(id, input, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
