using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using PantryCooks.Identity.Domain.Facade;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Api.Controllers;

/// <summary>
/// The consent policy (<c>/api/v1/consent-policy</c>): which purposes a visitor may be asked about, and which
/// version of the policy they belong to (AC-05, NF-09).
/// </summary>
/// <remarks>
/// <para>
/// Anonymous, because the banner has to ask a visitor who has no account — and because the answer is the same
/// for everyone: platform reference data, personal to nobody. The one route in this service a visitor with no
/// session may read.
/// </para>
/// <para>
/// Cacheable for the same reason, and the only Identity route that is: nothing in the answer varies by caller,
/// so a shared cache holds one copy for everyone (<c>.claude/rules/gateway.md</c>, "Edge policy").
/// </para>
/// </remarks>
[ApiController]
[Route("api/v1/consent-policy")]
public sealed class ConsentPolicyController(IConsentFacade consent) : ControllerBase
{
    /// <summary>How long a shared cache may hold the policy. Short: raising the version has to take effect.</summary>
    private const int MaxAgeSeconds = 300;

    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType<ConsentPolicyServiceModel>(StatusCodes.Status200OK)]
    public IActionResult Get()
    {
        Response.Headers[HeaderNames.CacheControl] = $"public, max-age={MaxAgeSeconds}";
        return Ok(consent.GetPolicy());
    }
}
