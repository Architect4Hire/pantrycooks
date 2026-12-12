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
    /// <summary>One page of recipes matching <paramref name="q"/>; an empty <paramref name="q"/> is every recipe.</summary>
    /// <param name="q">The words to search for, typos and all.</param>
    /// <param name="include">
    /// An ingredient every recipe has, repeated for each (RP.1.15): "chicken", "courgette". One of Catalog's words means
    /// its ingredient and every other word for it. At most 10 ingredients in all, each at most 60 characters and four words.
    /// </param>
    /// <param name="exclude">An ingredient no recipe has, repeated for each; leaving one out leaves out its synonyms too.</param>
    /// <param name="sort"><c>relevance</c> (the default), <c>quickest</c> or <c>newest</c>.</param>
    /// <param name="cursor">The previous page's <c>nextCursor</c>, or nothing for the first page.</param>
    /// <param name="limit">How many recipes a page holds: 1 to 48, 24 by default.</param>
    /// <param name="cancellationToken">The request's token.</param>
    [HttpGet]
    [ProducesResponseType<RecipeSearchServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> Search(
        [FromQuery] string? q,
        [FromQuery] string? sort,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        [FromQuery] string[]? include,
        [FromQuery] string[]? exclude,
        CancellationToken cancellationToken)
    {
        var result = await search.SearchAsync(q, sort, cursor, limit, include, exclude, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }
}
