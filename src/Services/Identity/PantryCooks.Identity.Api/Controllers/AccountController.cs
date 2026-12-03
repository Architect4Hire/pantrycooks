using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Identity.Domain.Facade;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Api.Controllers;

/// <summary>
/// A person's own account (<c>/api/v1/account</c>, routed to Identity by the gateway). Signing up, confirming an
/// address and resetting a forgotten password happen before there is a session, so those routes are anonymous;
/// the gateway still requires an antiforgery token on every one and limits how often an address may ask. Signing
/// in and out are the gateway's own routes (<c>/bff/…</c>), because the gateway owns the session.
/// </summary>
[ApiController]
[Route("api/v1/account")]
public sealed class AccountController(IAccountFacade accounts, IDataRightsFacade dataRights) : ControllerBase
{
    /// <summary>
    /// Signs up. Always 202 with the same body for a valid request, whether or not the address already has an
    /// account; a new account is sent a confirmation link.
    /// </summary>
    [HttpPost("registrations")]
    [AllowAnonymous]
    [ProducesResponseType<AccountRequestAcceptedServiceModel>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Register(RegisterAccountViewModel input, CancellationToken cancellationToken) =>
        RespondAccepted(await accounts.RegisterAsync(input, cancellationToken));

    /// <summary>Confirms an address with the token its link carried.</summary>
    [HttpPost("email-confirmations")]
    [AllowAnonymous]
    [ProducesResponseType<AccountChangeServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ConfirmEmail(ConfirmEmailViewModel input, CancellationToken cancellationToken) =>
        Respond(await accounts.ConfirmEmailAsync(input, cancellationToken));

    /// <summary>Sends an unconfirmed address another link. The same 202 for any well-formed address.</summary>
    [HttpPost("email-confirmation-requests")]
    [AllowAnonymous]
    [ProducesResponseType<AccountRequestAcceptedServiceModel>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> RequestEmailConfirmation(AccountEmailViewModel input, CancellationToken cancellationToken) =>
        RespondAccepted(await accounts.ResendConfirmationAsync(input, cancellationToken));

    /// <summary>Sends a confirmed address a reset link. The same 202 for any well-formed address.</summary>
    [HttpPost("password-reset-requests")]
    [AllowAnonymous]
    [ProducesResponseType<AccountRequestAcceptedServiceModel>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> RequestPasswordReset(AccountEmailViewModel input, CancellationToken cancellationToken) =>
        RespondAccepted(await accounts.RequestPasswordResetAsync(input, cancellationToken));

    /// <summary>
    /// Sets a new password with the token a reset link carried. Every session signed in under the old password ends.
    /// </summary>
    [HttpPost("password-resets")]
    [AllowAnonymous]
    [ProducesResponseType<AccountChangeServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ResetPassword(CompletePasswordResetViewModel input, CancellationToken cancellationToken) =>
        Respond(await accounts.CompletePasswordResetAsync(input, cancellationToken));

    /// <summary>Changes the signed-in account's password. Every session, this one included, ends.</summary>
    [HttpPost("password-changes")]
    [ProducesResponseType<AccountChangeServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel input, CancellationToken cancellationToken) =>
        Respond(await accounts.ChangePasswordAsync(input, cancellationToken));

    /// <summary>
    /// Deletes the signed-in account, confirmed with its password (RP.0.8, AC-05): every row Identity holds about it is
    /// erased at once and every session ends. A wrong password counts toward lockout and deletes nothing.
    /// </summary>
    [HttpPost("deletions")]
    [ProducesResponseType<AccountChangeServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Delete(DeleteAccountViewModel input, CancellationToken cancellationToken) =>
        Respond(await dataRights.DeleteAccountAsync(input, cancellationToken));

    /// <summary>The signed-in account: its address, its name and its platform roles.</summary>
    [HttpGet]
    [ProducesResponseType<AccountServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        Respond(await accounts.GetOwnAccountAsync(cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);

    private IActionResult RespondAccepted<T>(OperationResult<T> result) =>
        result.Succeeded ? StatusCode(StatusCodes.Status202Accepted, result.Value) : this.ProblemFor(result.Error);
}
