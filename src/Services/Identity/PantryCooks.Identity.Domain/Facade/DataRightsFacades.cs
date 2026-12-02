using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Identity.Domain.Business;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Domain.Facade;

/// <summary>
/// The consent routes' boundary (<c>/api/v1/me/consent</c>). The account comes from the session's token and from
/// nowhere else — not a body, not a query string, not a header (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </summary>
public interface IConsentFacade
{
    /// <summary>
    /// The policy itself: its version and its purposes. No account, no session, no I/O — it is a constant, so it
    /// is the one operation here that is not asynchronous and takes no cancellation token.
    /// </summary>
    ConsentPolicyServiceModel GetPolicy();

    Task<OperationResult<ConsentServiceModel>> GetOwnConsentAsync(CancellationToken cancellationToken);

    Task<OperationResult<ConsentServiceModel>> SaveOwnConsentAsync(
        SaveConsentViewModel input, CancellationToken cancellationToken);
}

internal sealed class ConsentFacade(IConsentBusiness business, ICurrentCaller caller) : IConsentFacade
{
    public ConsentPolicyServiceModel GetPolicy() => ConsentPolicyServiceModel.Current;

    public async Task<OperationResult<ConsentServiceModel>> GetOwnConsentAsync(CancellationToken cancellationToken) =>
        caller.OwnAccount() is { } accountId
            ? await business.GetAsync(accountId, cancellationToken).ConfigureAwait(false)
            : CallerAccount.NotFound();

    public async Task<OperationResult<ConsentServiceModel>> SaveOwnConsentAsync(
        SaveConsentViewModel input, CancellationToken cancellationToken) =>
        caller.OwnAccount() is { } accountId
            ? await business.SaveAsync(accountId, input, cancellationToken).ConfigureAwait(false)
            : CallerAccount.NotFound();
}

/// <summary>
/// The export and deletion routes' boundary (<c>/api/v1/me/exports…</c>, <c>/api/v1/account/deletions</c>). Every
/// one acts for the session's own account; there is no route by which one account reaches another's export or
/// deletes another's account.
/// </summary>
public interface IDataRightsFacade
{
    Task<OperationResult<AccountExportServiceModel>> RequestOwnExportAsync(CancellationToken cancellationToken);

    Task<OperationResult<AccountExportServiceModel>> GetOwnExportAsync(string exportId, CancellationToken cancellationToken);

    Task<OperationResult<AccountExportArchiveServiceModel>> DownloadOwnExportAsync(
        string exportId, CancellationToken cancellationToken);

    Task<OperationResult<AccountDeletedServiceModel>> DeleteOwnAccountAsync(
        DeleteAccountViewModel input, CancellationToken cancellationToken);
}

internal sealed class DataRightsFacade(IDataRightsBusiness business, ICurrentCaller caller) : IDataRightsFacade
{
    public async Task<OperationResult<AccountExportServiceModel>> RequestOwnExportAsync(CancellationToken cancellationToken) =>
        caller.OwnAccount() is { } accountId
            ? await business.RequestExportAsync(accountId, cancellationToken).ConfigureAwait(false)
            : CallerAccount.NotFound();

    public async Task<OperationResult<AccountExportServiceModel>> GetOwnExportAsync(
        string exportId, CancellationToken cancellationToken) =>
        caller.OwnAccount() is { } accountId
            ? await business.GetExportAsync(accountId, exportId, cancellationToken).ConfigureAwait(false)
            : CallerAccount.NotFound();

    public async Task<OperationResult<AccountExportArchiveServiceModel>> DownloadOwnExportAsync(
        string exportId, CancellationToken cancellationToken) =>
        caller.OwnAccount() is { } accountId
            ? await business.DownloadExportAsync(accountId, exportId, cancellationToken).ConfigureAwait(false)
            : CallerAccount.NotFound();

    public async Task<OperationResult<AccountDeletedServiceModel>> DeleteOwnAccountAsync(
        DeleteAccountViewModel input, CancellationToken cancellationToken) =>
        caller.OwnAccount() is { } accountId
            ? await business.DeleteAccountAsync(accountId, input, cancellationToken).ConfigureAwait(false)
            : CallerAccount.NotFound();
}

/// <summary>
/// The session's account, as every <c>/api/v1/me/…</c> facade reads it. A user token always carries one; a service
/// token, a machine key and an anonymous caller are each answered as not found, because the route does not exist
/// for them.
/// </summary>
internal static class CallerAccount
{
    public static Guid? OwnAccount(this ICurrentCaller caller)
    {
        ArgumentNullException.ThrowIfNull(caller);
        return caller.IsUser && Guid.TryParse(caller.AccountId, out var accountId) ? accountId : null;
    }

    public static OperationError NotFound() =>
        OperationError.Of(AccountErrorCodes.AccountNotFound, "This account no longer exists.");
}
