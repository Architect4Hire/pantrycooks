using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Catalog.Domain.Facade;
using PantryCooks.Catalog.Domain.Managers.Taxonomy;

namespace PantryCooks.Catalog.Api.Controllers;

/// <summary>
/// The taxonomy manager (<c>/api/v1/admin/catalog/taxonomy</c>, AD-04, RP.4.5): a signed-in person holding the
/// <c>Editor</c> platform role, and no one else, as the ingredient catalogue's routes are (PC-58). Every change names
/// the version it was read at.
/// </summary>
/// <remarks>
/// <para>
/// There is no delete and no route that changes a term's facet or its key. The key is what an editor names the term
/// by on a recipe and what a hub's URL is built from, so a rename is the term's words — its name and the landing
/// copy of the page that browses it — and a key chosen wrongly is put right by creating the term that should have
/// been there and merging this one into it.
/// </para>
/// <para>
/// No <c>[OperationLimit]</c>: <c>LimitedOperation</c> does not exist yet, as every prompt since RP.0.8 has
/// recorded.
/// </para>
/// </remarks>
[ApiController]
[Authorize(Roles = PlatformRoleNames.Editor)]
[Route("api/v1/admin/catalog/taxonomy")]
public sealed class CatalogTaxonomyAdminController(ITaxonomyAdminFacade taxonomy) : ControllerBase
{
    /// <summary>
    /// What a term may be and how far its words may go: the facets, the states, the locales, and the lengths the
    /// editors' form holds itself to before the server refuses.
    /// </summary>
    /// <param name="cancellationToken">The request's token.</param>
    [HttpGet("reference")]
    [ProducesResponseType<TaxonomyReferenceServiceModel>(StatusCodes.Status200OK)]
    public IActionResult Reference(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Ok(taxonomy.Reference());
    }

    /// <summary>
    /// The terms by facet then key, a page at a time. <c>state</c> is <c>active</c> (the default), <c>retired</c>,
    /// <c>merged</c> or <c>all</c>; <c>q</c> matches part of a key or of any locale's name.
    /// </summary>
    /// <param name="facet">One facet, or every facet when it is left out.</param>
    /// <param name="state">Which states to list.</param>
    /// <param name="q">Part of a key or a name.</param>
    /// <param name="cursor">The cursor the previous page answered.</param>
    /// <param name="limit">How many terms one page holds.</param>
    /// <param name="cancellationToken">The request's token.</param>
    [HttpGet("terms")]
    [ProducesResponseType<AdminTaxonomyTermPageServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> List(
        [FromQuery] string? facet,
        [FromQuery] string? state,
        [FromQuery] string? q,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken) =>
        Respond(await taxonomy.ListAsync(facet, state, q, cursor, limit, cancellationToken));

    /// <summary>One term: its facet, its key, every locale's words and its landing copy.</summary>
    /// <param name="id">The term.</param>
    /// <param name="cancellationToken">The request's token.</param>
    [HttpGet("terms/{id:guid}")]
    [ProducesResponseType<AdminTaxonomyTermServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        Respond(await taxonomy.GetAsync(id, cancellationToken));

    /// <summary>A new term. Its facet and its key are chosen now and never change.</summary>
    /// <param name="input">The facet, the key and the words.</param>
    /// <param name="cancellationToken">The request's token.</param>
    [HttpPost("terms")]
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
    /// Replaces the term's words and landing copy, from the version it was read at. A save from an older one is
    /// refused with <c>catalog.taxonomy_term.stale.conflict</c>. The facet and the key are not changed here.
    /// </summary>
    /// <param name="id">The term.</param>
    /// <param name="input">The version and the words.</param>
    /// <param name="cancellationToken">The request's token.</param>
    [HttpPut("terms/{id:guid}")]
    [ProducesResponseType<AdminTaxonomyTermServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Save(Guid id, SaveTaxonomyTermViewModel input, CancellationToken cancellationToken) =>
        Respond(await taxonomy.SaveAsync(id, input, cancellationToken));

    /// <summary>
    /// Merges the term into another of the same facet, which then answers for it: every recipe that carried this term
    /// carries the other, and the page that browsed this term redirects to the other's. Final — there is no unmerge.
    /// Refused across facets, into itself, and into a term that is retired or already merged.
    /// </summary>
    /// <param name="id">The term that goes.</param>
    /// <param name="input">The two versions and the term to merge into.</param>
    /// <param name="cancellationToken">The request's token.</param>
    [HttpPost("terms/{id:guid}/merge")]
    [ProducesResponseType<AdminTaxonomyTermServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Merge(Guid id, MergeTaxonomyTermViewModel input, CancellationToken cancellationToken) =>
        Respond(await taxonomy.MergeAsync(id, input, cancellationToken));

    /// <summary>
    /// Stops offering the term: a recipe that has it keeps it, no visitor is shown it, and its hub answers 404. It can
    /// be reinstated.
    /// </summary>
    /// <param name="id">The term.</param>
    /// <param name="input">The version it was read at.</param>
    /// <param name="cancellationToken">The request's token.</param>
    [HttpPost("terms/{id:guid}/retire")]
    [ProducesResponseType<AdminTaxonomyTermServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Retire(Guid id, TaxonomyTermStateViewModel input, CancellationToken cancellationToken) =>
        Respond(await taxonomy.RetireAsync(id, input, cancellationToken));

    /// <summary>Offers the term again.</summary>
    /// <param name="id">The term.</param>
    /// <param name="input">The version it was read at.</param>
    /// <param name="cancellationToken">The request's token.</param>
    [HttpPost("terms/{id:guid}/reinstate")]
    [ProducesResponseType<AdminTaxonomyTermServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Reinstate(Guid id, TaxonomyTermStateViewModel input, CancellationToken cancellationToken) =>
        Respond(await taxonomy.ReinstateAsync(id, input, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
