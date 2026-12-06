using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Catalog.Domain.Facade;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Taxonomy;

namespace PantryCooks.Catalog.Api.Controllers;

/// <summary>
/// The catalogue's public reads (<c>/api/v1/catalog</c>, routed to Catalog by the gateway on its public-read limit):
/// platform reference data anyone may read, signed in or not (AD-03, NF-12).
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/v1/catalog")]
public sealed class CatalogController(ICatalogFacade catalog, ITaxonomyFacade taxonomy) : ControllerBase
{
    /// <summary>
    /// The ingredient one phrase means: a name, a synonym or a stored plural, ignoring case and accents, then the fixed
    /// English plural rules. <c>match</c> is null for a phrase the catalogue does not know; nothing is guessed.
    /// </summary>
    [HttpGet("ingredients/lookup")]
    [ProducesResponseType<IngredientLookupServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Lookup([FromQuery] string? q, [FromQuery] string? locale, CancellationToken cancellationToken) =>
        Respond(await catalog.LookupAsync(q, locale, cancellationToken));

    /// <summary>Active ingredients whose words start with what was typed, best first; at most <c>limit</c> (10, up to 20).</summary>
    [HttpGet("ingredients/suggestions")]
    [ProducesResponseType<IngredientSuggestionsServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Suggestions(
        [FromQuery] string? q, [FromQuery] string? locale, [FromQuery] int? limit, CancellationToken cancellationToken) =>
        Respond(await catalog.SuggestAsync(q, locale, limit, cancellationToken));

    /// <summary>
    /// One ingredient by its key, with all nine major food allergens (<c>not-confirmed</c> where nothing is known). A
    /// merged ingredient's key answers with the one it was merged into, naming the key asked for in
    /// <c>redirectedFromKey</c>.
    /// </summary>
    [HttpGet("ingredients/{key}")]
    [ProducesResponseType<IngredientServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(string key, [FromQuery] string? locale, CancellationToken cancellationToken) =>
        Respond(await catalog.GetIngredientAsync(key, locale, cancellationToken));

    /// <summary>The locales, aisles, allergens, diets, units and nutrition sources an ingredient may refer to.</summary>
    [HttpGet("reference")]
    [ProducesResponseType<CatalogReferenceServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public IActionResult Reference([FromQuery] string? locale) => Respond(catalog.Reference(locale));

    /// <summary>
    /// The managed taxonomy (RP.1.6, RC-06): every term a recipe may be given, by facet — cuisine, course, meal type,
    /// occasion, season, main ingredient, technique and equipment — or one facet's when <c>facet</c> names it. A
    /// retired term is not offered and is not listed.
    /// </summary>
    [HttpGet("taxonomy")]
    [ProducesResponseType<TaxonomyServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Taxonomy([FromQuery] string? facet, [FromQuery] string? locale, CancellationToken cancellationToken) =>
        Respond(await taxonomy.OfferedAsync(facet, locale, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
