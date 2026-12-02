using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain.Facade;

namespace PantryCooks.Identity.Api.Internal;

/// <summary>
/// The internal session API (<c>/api/v1/internal/sessions</c>): the gateway signs a browser in with
/// <see cref="Verify"/> and revalidates its session with <see cref="Validate"/>. The route takes only service tokens
/// (BuildingBlocks), the facade only the gateway's, and the gateway never routes the path from a browser.
/// </summary>
[ApiController]
public sealed class InternalSessionsController(ISessionFacade sessions) : ControllerBase
{
    /// <summary>
    /// Checks a password. Unknown address, wrong password and locked account are one answer; an unconfirmed address
    /// is said only after the right password.
    /// </summary>
    [HttpPost(IdentitySessionRoutes.VerifyCredentials)]
    [ProducesResponseType<SessionAccount>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Verify(VerifyCredentialsRequest input, CancellationToken cancellationToken) =>
        Answer(await sessions.VerifyCredentialsAsync(input, cancellationToken));

    /// <summary>Whether a session may go on: the account exists, may sign in, and its security stamp is unchanged.</summary>
    [HttpPost(IdentitySessionRoutes.ValidateSession)]
    [ProducesResponseType<SessionAccount>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Validate(ValidateSessionRequest input, CancellationToken cancellationToken) =>
        Answer(await sessions.ValidateSessionAsync(input, cancellationToken));

    private IActionResult Answer(OperationResult<SessionAccount> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
