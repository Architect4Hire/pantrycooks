using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Identity.Domain.Business;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.Consent;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Domain.Facade;

/// <summary>
/// The consent routes' boundary (RP.0.8): the policy, which anyone may read, and the signed-in account's own answers,
/// read and recorded for the session's account only, never one named by the request.
/// </summary>
public interface IConsentFacade
{
    ConsentPolicyServiceModel Policy();

    Task<OperationResult<ConsentServiceModel>> GetOwnAsync(CancellationToken cancellationToken);

    Task<OperationResult<ConsentServiceModel>> RecordOwnAsync(RecordConsentViewModel input, CancellationToken cancellationToken);
}

internal sealed class ConsentFacade(IConsentBusiness business, ICurrentCaller caller) : IConsentFacade
{
    public ConsentPolicyServiceModel Policy() => business.Policy();

    public async Task<OperationResult<ConsentServiceModel>> GetOwnAsync(CancellationToken cancellationToken) =>
        OwnAccount.Of(caller) is { } accountId
            ? await business.GetAsync(accountId, cancellationToken).ConfigureAwait(false)
            : OwnAccount.NotFound();

    public async Task<OperationResult<ConsentServiceModel>> RecordOwnAsync(RecordConsentViewModel input, CancellationToken cancellationToken) =>
        OwnAccount.Of(caller) is { } accountId
            ? await business.RecordAsync(accountId, input, cancellationToken).ConfigureAwait(false)
            : OwnAccount.NotFound();
}

/// <summary>
/// The data-rights routes' boundary (RP.0.8, AC-05): a person exporting or deleting their own account. Only a user
/// token acts here — a service acting for an account can neither read its archive nor erase it.
/// </summary>
public interface IDataRightsFacade
{
    Task<OperationResult<DataExportServiceModel>> RequestExportAsync(CancellationToken cancellationToken);

    Task<OperationResult<DataExportServiceModel>> GetExportAsync(Guid exportId, CancellationToken cancellationToken);

    Task<OperationResult<IReadOnlyList<DataExportServiceModel>>> ListExportsAsync(CancellationToken cancellationToken);

    Task<OperationResult<DataExportArchiveServiceModel>> DownloadAsync(Guid exportId, CancellationToken cancellationToken);

    Task<OperationResult<AccountChangeServiceModel>> DeleteAccountAsync(DeleteAccountViewModel input, CancellationToken cancellationToken);
}

internal sealed class DataRightsFacade(IDataRightsBusiness business, ICurrentCaller caller) : IDataRightsFacade
{
    public async Task<OperationResult<DataExportServiceModel>> RequestExportAsync(CancellationToken cancellationToken) =>
        OwnAccount.Of(caller) is { } accountId
            ? await business.RequestExportAsync(accountId, cancellationToken).ConfigureAwait(false)
            : OwnAccount.NotFound();

    public async Task<OperationResult<DataExportServiceModel>> GetExportAsync(Guid exportId, CancellationToken cancellationToken) =>
        OwnAccount.Of(caller) is { } accountId
            ? await business.GetExportAsync(accountId, exportId, cancellationToken).ConfigureAwait(false)
            : OwnAccount.NotFound();

    public async Task<OperationResult<IReadOnlyList<DataExportServiceModel>>> ListExportsAsync(CancellationToken cancellationToken) =>
        OwnAccount.Of(caller) is { } accountId
            ? await business.ListExportsAsync(accountId, cancellationToken).ConfigureAwait(false)
            : OwnAccount.NotFound();

    public async Task<OperationResult<DataExportArchiveServiceModel>> DownloadAsync(Guid exportId, CancellationToken cancellationToken) =>
        OwnAccount.Of(caller) is { } accountId
            ? await business.DownloadAsync(accountId, exportId, cancellationToken).ConfigureAwait(false)
            : OwnAccount.NotFound();

    public async Task<OperationResult<AccountChangeServiceModel>> DeleteAccountAsync(
        DeleteAccountViewModel input, CancellationToken cancellationToken) =>
        OwnAccount.Of(caller) is { } accountId
            ? await business.DeleteAccountAsync(accountId, input, cancellationToken).ConfigureAwait(false)
            : OwnAccount.NotFound();
}

/// <summary>The session's own account: a person acting for themselves, from a user token only.</summary>
internal static class OwnAccount
{
    public static Guid? Of(ICurrentCaller caller) =>
        caller.IsUser && Guid.TryParse(caller.AccountId, out var accountId) ? accountId : null;

    public static OperationError NotFound() => OperationError.Of(AccountErrorCodes.AccountNotFound, "This account no longer exists.");
}

/// <summary>
/// The deletion workflow's own boundary (PC-53): called by Identity's handler for another service's
/// <c>AccountDataErased</c>, and by nothing a person reaches. There is no caller here — a consumer acts as the
/// service, not as a user (<c>.claude/rules/auth.md</c>) — and the account in the message is the one that was
/// already erased.
/// </summary>
public interface IAccountDeletionFacade
{
    /// <summary>
    /// Records that <paramref name="service"/> has erased everything it held about the account, and completes the
    /// deletion once every participating service has.
    /// </summary>
    /// <returns>Whether this answer completed the deletion.</returns>
    Task<bool> RecordErasureAnswerAsync(string accountId, string service, CancellationToken cancellationToken);
}

internal sealed class AccountDeletionFacade(IDataRightsBusiness business) : IAccountDeletionFacade
{
    public Task<bool> RecordErasureAnswerAsync(string accountId, string service, CancellationToken cancellationToken) =>
        business.RecordErasureAnswerAsync(accountId, service, cancellationToken);
}
