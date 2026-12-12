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
    /// <remarks>
    /// Given <c>servings</c>, from 1 to 100, each ingredient line also carries <c>scaled</c>: the line at that many
    /// servings, its measure multiplied and rounded to a kitchen measure by the server's rounding table (<c>kitchen-v1</c>,
    /// named in <c>scaling.rounding</c>), so every client shows the same figure (RP.2.1, CK-01). The author's
    /// <c>text</c> and the line's <c>structure</c> stay as written; so do the method, the times and the yield. A recipe
    /// that does not say how many it serves is answered as written, with <c>scaling</c> null, and so is every line
    /// when <c>servings</c> is the count it already serves. A count outside 1–100 is a 400 under <c>servings</c>.
    /// </remarks>
    /// <remarks>
    /// Given <c>units</c> — <c>us</c> or <c>metric</c> — each line written in the other system is shown in that one, by
    /// the conversion rules named in <c>units.conversions</c> (<c>units-v1</c>, RP.2.2, CK-02): in metric, weights become
    /// grams, a cup or more of a weighed ingredient becomes grams by its density — or millilitres, noted
    /// <c>no-weight</c>, when it has none — any other cup becomes millilitres, and spoons stay spoons; in US units,
    /// millilitres become spoons and cups, and grams become cups for an ingredient a recipe measures by the cup, ounces
    /// and pounds otherwise. <c>units.written</c> says which system the recipe is written in, on every read. Anything
    /// else in <c>units</c> is a 400 under <c>units</c>.
    /// </remarks>
    /// <param name="slug">The recipe's slug, current or retired.</param>
    /// <param name="servings">The serving count to scale the ingredients to, or none to read them as written.</param>
    /// <param name="units">The measuring system to show the ingredients in, <c>us</c> or <c>metric</c>, or none.</param>
    /// <param name="cancellationToken">The request's cancellation.</param>
    [HttpGet("{slug}")]
    [ProducesResponseType<RecipeServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(
        string slug, [FromQuery] int? servings, [FromQuery] string? units, CancellationToken cancellationToken) =>
        Respond(await recipes.GetBySlugAsync(slug, servings, units, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
