using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Identity.Domain.Facade;
using PantryCooks.Identity.Domain.Managers.Consent;

namespace PantryCooks.Identity.Api.Controllers;

/// <summary>
/// Consent (RP.0.8, NF-09): what is asked and in which words, which anyone may read — the banner asks visitors who
/// are not signed in — and the signed-in account's own record of answers (<c>/api/v1/me/consent</c>).
/// </summary>
[ApiController]
public sealed class ConsentController(IConsentFacade consent) : ControllerBase
{
    /// <summary>Every purpose consent is asked for, with its current wording and version. The same for everyone.</summary>
    [HttpGet("api/v1/account/consent-policy")]
    [AllowAnonymous]
    [ProducesResponseType<ConsentPolicyServiceModel>(StatusCodes.Status200OK)]
    public IActionResult Policy() => Ok(consent.Policy());

    /// <summary>The account's current answer to every purpose: unset, granted or denied, and since when.</summary>
    [HttpGet("api/v1/me/consent")]
    [ProducesResponseType<ConsentServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        Respond(await consent.GetOwnAsync(cancellationToken));

    /// <summary>
    /// Records decisions, each naming the version of the wording the person saw; one to older wording is refused with
    /// <c>account.consent.outdated.conflict</c> and nothing is recorded. Withdrawing <c>sensitive-preferences</c>
    /// erases the account's diets and allergens.
    /// </summary>
    [HttpPut("api/v1/me/consent")]
    [ProducesResponseType<ConsentServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Record(RecordConsentViewModel input, CancellationToken cancellationToken) =>
        Respond(await consent.RecordOwnAsync(input, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
