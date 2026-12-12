using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Search.Domain.Facade;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Api.Controllers;

/// <summary>
/// The recipe search (<c>/api/v1/search/recipes</c>, RP.1.13, SR-01): anyone's, signed in or not, because the index
/// holds published recipes only. The SSR host reads it with no token at all; the browser reads it through the gateway,
/// on the public-read limit.
/// </summary>
/// <remarks>
/// No <c>[OperationLimit]</c>: <c>LimitedOperation</c> does not exist yet, as every prompt since RP.0.8 has recorded.
/// The gateway's public-read limit applies until the prompt that builds it adds the attribute here.
/// </remarks>
[ApiController]
[AllowAnonymous]
[Route("api/v1/search/recipes")]
public sealed class SearchController(IRecipeSearchFacade search) : ControllerBase
{
    /// <summary>One page of recipes matching the words asked for; no words at all is every recipe.</summary>
    /// <remarks>
    /// <para>
    /// The ingredients in and out are repeatable (RP.1.15): "chicken", "courgette". One of Catalog's words means its
    /// ingredient and every other word for it. At most 10 ingredients in all, each at most 60 characters and four words.
    /// </para>
    /// <para>
    /// The facets narrow it further (RP.1.16): a time band, a cuisine, a course, a piece of equipment and a
    /// difficulty each take one value; <c>diet</c> and <c>without</c> are repeatable and every one of them holds.
    /// Leaving out an allergen keeps only the recipes confirmed not to contain it, so one that is not confirmed is
    /// left out too. A value the facet does not offer is refused rather than ignored. The first page of an answer
    /// carries every facet's values with their counts; a later page carries none, because the panel is already drawn.
    /// </para>
    /// </remarks>
    /// <param name="asked">The words, the order, the page, the ingredients and the facets.</param>
    /// <param name="cancellationToken">The request's token.</param>
    [HttpGet]
    [ProducesResponseType<RecipeSearchServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> Search([FromQuery] RecipeSearchViewModel asked, CancellationToken cancellationToken)
    {
        var result = await search.SearchAsync(asked, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }
}
