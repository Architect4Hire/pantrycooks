using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Search.Domain.Facade;
using PantryCooks.Search.Domain.Managers.Home;

namespace PantryCooks.Search.Api.Controllers;

/// <summary>
/// The public home feed (<c>/api/v1/search/home</c>, RP.1.17, BR-01): anyone's, signed in or not, because every row
/// is published recipes out of Search's own copy. The SSR host reads it with no token at all; the browser reads it
/// through the gateway, on the public-read limit.
/// </summary>
/// <remarks>
/// <para>
/// No <c>[OperationLimit]</c>: <c>LimitedOperation</c> does not exist yet, as every prompt since RP.0.8 has
/// recorded. The gateway's public-read limit applies until the prompt that builds it adds the attribute here.
/// </para>
/// <para>
/// The answer asks the search engine nothing (PC-205): a row is a read of Search's own tables, so the home page
/// still draws when the engine is down.
/// </para>
/// </remarks>
[ApiController]
[AllowAnonymous]
[Route("api/v1/search/home")]
public sealed class HomeController(IHomeFeedFacade home) : ControllerBase
{
    /// <summary>The home feed's rows: the week's most popular, the season's, and the test kitchen's.</summary>
    /// <remarks>
    /// Without <c>forYou</c> the answer is identical for every visitor, which is what lets a shared cache hold it.
    /// With it, and only for a request carrying a user token, the first row is headed "For you" and says in words
    /// that it follows the popular recipes until that visitor has saved some (PC-204); the recipes in it are the
    /// same, because Search holds nothing personal it may rank by. A row with nothing to show is left out.
    /// </remarks>
    /// <param name="asked">Whether the first row is to be the visitor's own.</param>
    /// <param name="cancellationToken">The request's token.</param>
    [HttpGet]
    [ProducesResponseType<HomeFeedServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> Get([FromQuery] HomeFeedViewModel asked, CancellationToken cancellationToken)
    {
        var result = await home.GetAsync(asked, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }
}
