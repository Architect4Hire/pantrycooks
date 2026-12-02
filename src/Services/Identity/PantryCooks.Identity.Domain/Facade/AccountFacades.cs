using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain.Business;
using PantryCooks.Identity.Domain.Managers.Accounts;

namespace PantryCooks.Identity.Domain.Facade;

/// <summary>
/// The account routes' boundary (<c>/api/v1/account/…</c>). Sign-up, confirmation and reset are anonymous; changing a
/// password and reading one's own account act for the session's account, read from the gateway token and never from
/// the request (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </summary>
public interface IAccountFacade
{
    Task<OperationResult<AccountRequestAcceptedServiceModel>> RegisterAsync(RegisterAccountViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AccountRequestAcceptedServiceModel>> ResendConfirmationAsync(AccountEmailViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AccountChangeServiceModel>> ConfirmEmailAsync(ConfirmEmailViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AccountRequestAcceptedServiceModel>> RequestPasswordResetAsync(AccountEmailViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AccountChangeServiceModel>> CompletePasswordResetAsync(CompletePasswordResetViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AccountChangeServiceModel>> ChangePasswordAsync(ChangePasswordViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AccountServiceModel>> GetOwnAccountAsync(CancellationToken cancellationToken);
}

internal sealed class AccountFacade(IAccountBusiness business, ICurrentCaller caller) : IAccountFacade
{
    public Task<OperationResult<AccountRequestAcceptedServiceModel>> RegisterAsync(
        RegisterAccountViewModel input, CancellationToken cancellationToken) =>
        business.RegisterAsync(input, cancellationToken);

    public Task<OperationResult<AccountRequestAcceptedServiceModel>> ResendConfirmationAsync(
        AccountEmailViewModel input, CancellationToken cancellationToken) =>
        business.ResendConfirmationAsync(input, cancellationToken);

    public Task<OperationResult<AccountChangeServiceModel>> ConfirmEmailAsync(
        ConfirmEmailViewModel input, CancellationToken cancellationToken) =>
        business.ConfirmEmailAsync(input, cancellationToken);

    public Task<OperationResult<AccountRequestAcceptedServiceModel>> RequestPasswordResetAsync(
        AccountEmailViewModel input, CancellationToken cancellationToken) =>
        business.RequestPasswordResetAsync(input, cancellationToken);

    public Task<OperationResult<AccountChangeServiceModel>> CompletePasswordResetAsync(
        CompletePasswordResetViewModel input, CancellationToken cancellationToken) =>
        business.CompletePasswordResetAsync(input, cancellationToken);

    public async Task<OperationResult<AccountChangeServiceModel>> ChangePasswordAsync(
        ChangePasswordViewModel input, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await business.ChangePasswordAsync(accountId, input, cancellationToken).ConfigureAwait(false)
            : NotFound();

    public async Task<OperationResult<AccountServiceModel>> GetOwnAccountAsync(CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await business.GetAccountAsync(accountId, cancellationToken).ConfigureAwait(false)
            : NotFound();

    /// <summary>The session's account. A user token always carries one; anything else is answered as not found.</summary>
    private Guid? CallerAccount() =>
        caller.IsUser && Guid.TryParse(caller.AccountId, out var accountId) ? accountId : null;

    private static OperationError NotFound() => OperationError.Of(AccountErrorCodes.AccountNotFound, "This account no longer exists.");
}

/// <summary>
/// The internal session routes' boundary: the gateway, and only the gateway, asks whether a password is right and
/// whether a session's stamp still holds (<c>.claude/rules/auth.md</c>, "Gateway-to-service trust").
/// </summary>
public interface ISessionFacade
{
    Task<OperationResult<SessionAccount>> VerifyCredentialsAsync(VerifyCredentialsRequest input, CancellationToken cancellationToken);

    Task<OperationResult<SessionAccount>> ValidateSessionAsync(ValidateSessionRequest input, CancellationToken cancellationToken);
}

internal sealed class SessionFacade(IAccountBusiness business, ICurrentCaller caller) : ISessionFacade
{
    public async Task<OperationResult<SessionAccount>> VerifyCredentialsAsync(
        VerifyCredentialsRequest input, CancellationToken cancellationToken) =>
        IsGateway()
            ? await business.VerifyCredentialsAsync(input, cancellationToken).ConfigureAwait(false)
            : NotFound();

    public async Task<OperationResult<SessionAccount>> ValidateSessionAsync(
        ValidateSessionRequest input, CancellationToken cancellationToken) =>
        IsGateway()
            ? await business.ValidateSessionAsync(input, cancellationToken).ConfigureAwait(false)
            : NotFound();

    /// <summary>
    /// A service token is already required by the route; this narrows it to the gateway's own, acting as itself.
    /// Another service holding a credential cannot check a password or keep a session alive.
    /// </summary>
    private bool IsGateway() =>
        caller.IsService
        && caller.AccountId is null
        && string.Equals(caller.ServiceName, IdentityService.SessionCaller, StringComparison.Ordinal);

    private static OperationError NotFound() => OperationError.Of(AccountErrorCodes.SessionCallerNotFound, "Not found.");
}
