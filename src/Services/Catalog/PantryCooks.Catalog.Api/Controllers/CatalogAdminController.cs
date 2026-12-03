using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Catalog.Domain.Facade;
using PantryCooks.Catalog.Domain.Managers.Ingredients;

namespace PantryCooks.Catalog.Api.Controllers;

/// <summary>
/// The catalogue editors' routes (<c>/api/v1/admin/catalog/ingredients</c>, AD-03): a signed-in person holding the
/// <c>Editor</c> platform role, and no one else (PC-58). Every change names the version it was read at. There is no
/// delete: an ingredient is retired, or merged into the one it duplicates.
/// </summary>
[ApiController]
[Authorize(Roles = PlatformRoleNames.Editor)]
[Route("api/v1/admin/catalog/ingredients")]
public sealed class CatalogAdminController(IIngredientAdminFacade ingredients) : ControllerBase
{
    /// <summary>
    /// Ingredients in key order, a page at a time. <c>status</c> is <c>active</c> (the default), <c>retired</c>,
    /// <c>merged</c> or <c>all</c>; <c>q</c> matches the start of any word, or part of the key.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<AdminIngredientPageServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> List(
        [FromQuery] string? q, [FromQuery] string? status, [FromQuery] string? cursor, [FromQuery] int? limit, CancellationToken cancellationToken) =>
        Respond(await ingredients.ListAsync(q, status, cursor, limit, cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<AdminIngredientServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        Respond(await ingredients.GetAsync(id, cancellationToken));

    /// <summary>A new ingredient. Its key is chosen now and never changes.</summary>
    [HttpPost]
    [ProducesResponseType<AdminIngredientServiceModel>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Create(CreateIngredientViewModel input, CancellationToken cancellationToken)
    {
        var result = await ingredients.CreateAsync(input, cancellationToken);
        return result.Succeeded
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : this.ProblemFor(result.Error);
    }

    /// <summary>
    /// Replaces the ingredient, from the version it was read at. A save from an older one is refused with
    /// <c>catalog.ingredient.stale.conflict</c>; a word another ingredient has, with <c>catalog.ingredient.term_taken.conflict</c>.
    /// </summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<AdminIngredientServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Save(Guid id, SaveIngredientViewModel input, CancellationToken cancellationToken) =>
        Respond(await ingredients.SaveAsync(id, input, cancellationToken));

    /// <summary>
    /// Merges the ingredient into another, which then answers for it: its words become the other's synonyms, and what
    /// the other lacks (an allergen flag, a density, a link) is taken from it. Refused when the two disagree about an
    /// allergen.
    /// </summary>
    [HttpPost("{id:guid}/merge")]
    [ProducesResponseType<AdminIngredientServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Merge(Guid id, MergeIngredientViewModel input, CancellationToken cancellationToken) =>
        Respond(await ingredients.MergeAsync(id, input, cancellationToken));

    /// <summary>Stops offering the ingredient to lookups and suggestions; its words stay reserved, and it can be reinstated.</summary>
    [HttpPost("{id:guid}/retire")]
    [ProducesResponseType<AdminIngredientServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Retire(Guid id, IngredientStateViewModel input, CancellationToken cancellationToken) =>
        Respond(await ingredients.RetireAsync(id, input, cancellationToken));

    [HttpPost("{id:guid}/reinstate")]
    [ProducesResponseType<AdminIngredientServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Reinstate(Guid id, IngredientStateViewModel input, CancellationToken cancellationToken) =>
        Respond(await ingredients.ReinstateAsync(id, input, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
