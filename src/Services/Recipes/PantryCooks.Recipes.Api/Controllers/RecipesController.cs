using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Api.Controllers;

/// <summary>
/// The recipe library's public read (<c>/api/v1/recipes</c>, routed to Recipes by the gateway on its public-read
/// limit): published content anyone may read, signed in or not (RC-01, NF-12).
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/v1/recipes")]
public sealed class RecipesController(IRecipeFacade recipes) : ControllerBase
{
    /// <summary>
    /// One recipe by its slug, with the pictures a <c>&lt;picture&gt;</c> is written from.
    /// </summary>
    /// <remarks>
    /// Its <c>ingredientGroups</c> and <c>stepGroups</c> are the parts the recipe is divided into, in the author's
    /// order and never empty; each carries the <c>heading</c> to draw, or null when there is none to draw — which
    /// is the case for a recipe with a single group, named or not (RC-03).
    /// </remarks>
    /// <remarks>
    /// A recipe that has been renamed also answers on each slug it used to have, with the canonical slug in
    /// <c>slug</c> and the one that was asked for in <c>redirectedFromSlug</c>; the page turns that into a 301 to
    /// the canonical URL (<c>.claude/rules/seo-ssr.md</c>). A draft, a hidden and a retired recipe all answer
    /// exactly as a recipe that does not exist.
    /// </remarks>
    [HttpGet("{slug}")]
    [ProducesResponseType<RecipeServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(string slug, CancellationToken cancellationToken) =>
        Respond(await recipes.GetBySlugAsync(slug, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
