using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Identity.Domain.Facade;
using PantryCooks.Identity.Domain.Managers.Preferences;

namespace PantryCooks.Identity.Api.Controllers;

/// <summary>
/// The signed-in account's own preferences (<c>/api/v1/me/preferences</c>, routed to Identity by the gateway):
/// diets, allergens, dislikes, skill level, units, household size and default store (AC-03).
/// </summary>
/// <remarks>
/// <para>
/// Both routes need a session, and the account is the token's. Neither takes a query string: a diet or an
/// allergen never travels in a URL, because a URL is written to a proxy log, a browser history and a referrer
/// header (NF-09).
/// </para>
/// <para>
/// Every answer is <c>no-store</c>. The record is one account's sensitive data, so no shared cache and no
/// browser cache keeps a copy of it (<c>.claude/rules/tenancy.md</c>, "Caching, search and AI").
/// </para>
/// </remarks>
[ApiController]
[Route("api/v1/me/preferences")]
public sealed class PreferencesController(IPreferencesFacade preferences) : ControllerBase
{
    /// <summary>The account's preferences, with the terms it may pick from. The defaults until it saves any.</summary>
    [HttpGet]
    [ProducesResponseType<PreferencesServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        Respond(await preferences.GetOwnPreferencesAsync(cancellationToken));

    /// <summary>
    /// Replaces the whole record: the page shows all of it and submits all of it. The <c>version</c> it read must
    /// still be the stored one, or the save is refused as stale and nothing is written.
    /// </summary>
    [HttpPut]
    [ProducesResponseType<PreferencesServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Save(SavePreferencesViewModel input, CancellationToken cancellationToken) =>
        Respond(await preferences.SaveOwnPreferencesAsync(input, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result)
    {
        Response.Headers[HeaderNames.CacheControl] = "no-store";
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }
}
