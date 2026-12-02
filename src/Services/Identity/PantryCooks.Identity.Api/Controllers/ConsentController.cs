using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Identity.Domain.Facade;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Api.Controllers;

/// <summary>
/// The signed-in account's privacy choices (<c>/api/v1/me/consent</c>, routed to Identity by the gateway):
/// analytics, advertising and product email (AC-05, NF-09).
/// </summary>
/// <remarks>
/// <para>
/// Both routes need a session, and the account is the token's. Neither takes a query string: a privacy choice
/// never travels in a URL, because a URL is written to a proxy log, a browser history and a referrer header.
/// </para>
/// <para>
/// Every answer is <c>no-store</c>, so no shared or browser cache keeps a copy of one person's choices
/// (<c>.claude/rules/tenancy.md</c>, "Caching, search and AI").
/// </para>
/// <para>
/// A visitor with no account has no row here at all: the banner keeps an anonymous answer in the browser, and
/// nothing is recorded against a person who has not signed up. When they do sign in, the page offers to save it.
/// </para>
/// </remarks>
[ApiController]
[Route("api/v1/me/consent")]
public sealed class ConsentController(IConsentFacade consent) : ControllerBase
{
    /// <summary>
    /// The account's choices, with the purposes it may answer. A purpose never answered — or answered under an
    /// older policy version — reads as refused and undecided.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<ConsentServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        Respond(await consent.GetOwnConsentAsync(cancellationToken));

    /// <summary>
    /// Replaces every optional purpose's answer. One left out is refused, not read as a refusal; an answer that
    /// repeats the one standing records nothing new.
    /// </summary>
    [HttpPut]
    [ProducesResponseType<ConsentServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Save(SaveConsentViewModel input, CancellationToken cancellationToken) =>
        Respond(await consent.SaveOwnConsentAsync(input, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result)
    {
        Response.Headers[HeaderNames.CacheControl] = "no-store";
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }
}
