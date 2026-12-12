using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Api.Controllers;

/// <summary>
/// The recipes' sitemap (<c>/api/v1/sitemaps/recipes</c>, routed to Recipes by the gateway on its public-read limit):
/// which recipes a crawler is told about, a page at a time, for the SSR host to write as <c>/sitemap.xml</c> and its
/// pages (RP.1.12, NF-06). Not under <c>/api/v1/recipes</c>, where <c>sitemap</c> would shadow a recipe of that slug.
/// </summary>
/// <remarks>
/// It lists published recipes whose canonical page is PantryCooks' own: never a draft, a submission, a hidden or a
/// retired recipe, a private copy (imported or AI-adapted), or a syndicated recipe, whose canonical URL is its
/// source's. Each recipe appears once, under its current slug.
/// </remarks>
[ApiController]
[AllowAnonymous]
[Route("api/v1/sitemaps/recipes")]
public sealed class RecipeSitemapsController(IRecipeSitemapFacade sitemap) : ControllerBase
{
    /// <summary>How the sitemap is paged, and each page's latest change; no pages when no recipe is listed.</summary>
    [HttpGet]
    [ProducesResponseType<RecipeSitemapIndexServiceModel>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetIndex(CancellationToken cancellationToken) =>
        Respond(await sitemap.GetIndexAsync(cancellationToken));

    /// <summary>One page of the sitemap, numbered from 1, in publication order.</summary>
    /// <remarks>A page past the last one, or below the first, is not found.</remarks>
    [HttpGet("{page:int}")]
    [ProducesResponseType<RecipeSitemapPageServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetPage(int page, CancellationToken cancellationToken) =>
        Respond(await sitemap.GetPageAsync(page, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
