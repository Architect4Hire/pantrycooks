using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Identity.Domain.Facade;
using PantryCooks.Identity.Domain.Managers.Preferences;

namespace PantryCooks.Identity.Api.Controllers;

/// <summary>
/// The signed-in account's preferences (<c>/api/v1/me/preferences</c>, routed to Identity by the gateway; AC-03).
/// Diets, allergens and dislikes travel in bodies only, never in a URL (NF-09).
/// </summary>
[ApiController]
[Route("api/v1/me/preferences")]
public sealed class PreferencesController(IPreferencesFacade preferences) : ControllerBase
{
    /// <summary>The account's preferences; version 0 and the defaults when none has been saved.</summary>
    [HttpGet]
    [ProducesResponseType<PreferencesServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        Respond(await preferences.GetOwnAsync(cancellationToken));

    /// <summary>
    /// Replaces the account's preferences. The body names the version it was read at; a save made from an older one
    /// is refused with <c>account.preferences.stale.conflict</c> and nothing is written.
    /// </summary>
    [HttpPut]
    [ProducesResponseType<PreferencesServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Save(SavePreferencesViewModel input, CancellationToken cancellationToken) =>
        Respond(await preferences.SaveOwnAsync(input, cancellationToken));

    /// <summary>Every answer a preference may take, with its label, and the limits a page shows.</summary>
    [HttpGet("choices")]
    [ProducesResponseType<PreferenceChoicesServiceModel>(StatusCodes.Status200OK)]
    public IActionResult Choices() => Ok(preferences.Choices());

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
