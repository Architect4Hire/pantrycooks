using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Search.Domain.Facade;
using PantryCooks.Search.Domain.Managers.Hubs;

namespace PantryCooks.Search.Api.Controllers;

/// <summary>
/// The category hubs (<c>/api/v1/search/hubs</c>, RP.1.18, BR-02): anyone's, signed in or not, because a hub lists
/// published recipes carrying one of Catalog's terms. The SSR host reads both routes with no token at all — the hub
/// pages it renders, and the directory it writes its sitemap from; the browser reads them through the gateway, on
/// the public-read limit.
/// </summary>
/// <remarks>
/// <para>
/// No <c>[OperationLimit]</c>: <c>LimitedOperation</c> does not exist yet, as every prompt since RP.0.8 has
/// recorded. The gateway's public-read limit applies until the prompt that builds it adds the attribute here.
/// </para>
/// <para>
/// Neither answer asks the search engine (PC-210): every figure and every card is a read of Search's own copy, so a
/// hub still draws when the index is down. These are the pages crawlers come back to, and an outage that turned
/// them all into 503s would cost more than a search that cannot be answered for a minute.
/// </para>
/// </remarks>
[ApiController]
[AllowAnonymous]
[Route("api/v1/search/hubs")]
public sealed class HubsController(IRecipeHubFacade hubs) : ControllerBase
{
    /// <summary>Every hub there is, grouped by kind, each with how many recipes it holds.</summary>
    /// <remarks>
    /// The same for every visitor, so a shared cache may hold it. A hub with no recipes is listed: the browse page
    /// says a category is waiting for its first recipe, and the sitemap leaves it out itself.
    /// </remarks>
    /// <param name="cancellationToken">The request's token.</param>
    [HttpGet]
    [ProducesResponseType<HubDirectoryServiceModel>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Directory(CancellationToken cancellationToken)
    {
        var result = await hubs.DirectoryAsync(cancellationToken);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }

    /// <summary>One hub: its landing copy, its figures, its first page of recipes and the hubs beside it.</summary>
    /// <remarks>
    /// <paramref name="kind"/> is one of <c>cuisines</c>, <c>ingredients</c> or <c>occasions</c> and
    /// <paramref name="key"/> is Catalog's term key, exactly as the hub's own address spells them. Anything else is
    /// a 404, a retired term included: a retired term is offered nowhere a visitor can see it (PC-132).
    /// </remarks>
    /// <param name="kind">The kind of hub.</param>
    /// <param name="key">Catalog's term key.</param>
    /// <param name="cancellationToken">The request's token.</param>
    [HttpGet("{kind}/{key}")]
    [ProducesResponseType<RecipeHubServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(string kind, string key, CancellationToken cancellationToken)
    {
        var result = await hubs.GetAsync(kind, key, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }
}
