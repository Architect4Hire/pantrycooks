using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Commerce.Domain.Facade;
using PantryCooks.Commerce.Domain.Managers.Ads;

namespace PantryCooks.Commerce.Api.Controllers;

/// <summary>
/// The display-ad slots a public page draws (<c>/api/v1/ads</c>, MN-01, RP.4.7): anonymous, and the same for every
/// visitor. A page draws the slots it is given and no others, so the budget is this answer.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/v1/ads")]
public sealed class AdsController(IAdSlotFacade ads) : ControllerBase
{
    /// <summary>
    /// The slots of a <c>recipe</c> or an <c>article</c>, in page order; none where the deployment has no ads. Cook mode,
    /// print and the signed-in app never ask.
    /// </summary>
    [HttpGet("slots")]
    [ProducesResponseType<AdSlotsServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public IActionResult Slots([FromQuery] string? page)
    {
        var result = ads.ForPage(page);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }
}
