using PantryCooks.Identity.Domain.Gateways;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Domain.Data;

/// <summary>How much of its export allowance an account has used, and since when.</summary>
/// <param name="Oldest">
/// When the oldest request still inside the window was made, or null when there is none. The allowance resolves
/// one window after that request, not one window from now.
/// </param>
internal sealed record ExportWindowUse(int Count, DateTimeOffset? Oldest);

/// <summary>
/// The persistence and email operations the data-rights rules are composed from. Each one is a complete
/// operation and decides nothing: how many exports an account may have, what the archive holds, whether a
/// deletion may go ahead and who is told about it are all <c>DataRightsBusiness</c>'s.
/// </summary>
/// <remarks>
/// The erasure's transaction is <see cref="IDataRightsRepository.EraseAccountAsync"/>'s, because every statement
/// in it is one EF operation on one context and the retrying execution strategy has to wrap the whole of it.
/// Business calls it once and sends the notice afterwards, so an email nobody could send never undoes a
/// deletion the person asked for and has been told is final.
/// </remarks>
internal interface IDataRightsDataLayer
{
    /// <summary>The account as the flows here need it, or null when it is gone or a tombstone.</summary>
    Task<AccountRecord?> FindLivingAccountAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>Removes the account's expired export requests, so nothing accumulates unread.</summary>
    Task<int> RemoveExpiredExportsAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<ExportWindowUse> ExportsSinceAsync(Guid accountId, DateTimeOffset since, CancellationToken cancellationToken);

    Task<AccountExport> AddExportAsync(AccountExport export, CancellationToken cancellationToken);

    Task<AccountExport?> FindExportAsync(Guid accountId, Guid exportId, CancellationToken cancellationToken);

    /// <summary>Everything the account owns in this service. Null when the account is gone.</summary>
    Task<AccountExportData?> ReadExportDataAsync(Guid accountId, CancellationToken cancellationToken);

    Task RecordDownloadAsync(Guid exportId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Whether this is the account's own password. A wrong one counts toward lockout.</summary>
    Task<bool> CheckPasswordAsync(Guid accountId, string password, CancellationToken cancellationToken);

    /// <summary>Erases the account in one transaction. False when there was no living account to erase.</summary>
    Task<bool> EraseAccountAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Tells the address the account had that it is gone. Called after the erasure has committed.</summary>
    Task SendDeletionNoticeAsync(AccountRecord account, CancellationToken cancellationToken);
}

internal sealed class DataRightsDataLayer(
    IDataRightsRepository dataRights,
    IAccountRepository accounts,
    IAccountMessageGateway messages) : IDataRightsDataLayer
{
    public async Task<AccountRecord?> FindLivingAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        await accounts.FindSessionAccountAsync(accountId, cancellationToken).ConfigureAwait(false) is { } account
            ? new AccountRecord(account.AccountId, account.Email, account.DisplayName, EmailConfirmed: true)
            : null;

    public Task<int> RemoveExpiredExportsAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken) =>
        dataRights.RemoveExpiredExportsAsync(accountId, now, cancellationToken);

    public Task<ExportWindowUse> ExportsSinceAsync(Guid accountId, DateTimeOffset since, CancellationToken cancellationToken) =>
        dataRights.ExportsSinceAsync(accountId, since, cancellationToken);

    public Task<AccountExport> AddExportAsync(AccountExport export, CancellationToken cancellationToken) =>
        dataRights.AddExportAsync(export, cancellationToken);

    public Task<AccountExport?> FindExportAsync(Guid accountId, Guid exportId, CancellationToken cancellationToken) =>
        dataRights.FindExportAsync(accountId, exportId, cancellationToken);

    public Task<AccountExportData?> ReadExportDataAsync(Guid accountId, CancellationToken cancellationToken) =>
        dataRights.ReadExportDataAsync(accountId, cancellationToken);

    public Task RecordDownloadAsync(Guid exportId, DateTimeOffset now, CancellationToken cancellationToken) =>
        dataRights.RecordDownloadAsync(exportId, now, cancellationToken);

    public Task<bool> CheckPasswordAsync(Guid accountId, string password, CancellationToken cancellationToken) =>
        accounts.CheckOwnPasswordAsync(accountId, password, cancellationToken);

    public Task<bool> EraseAccountAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken) =>
        dataRights.EraseAccountAsync(accountId, now, cancellationToken);

    public Task SendDeletionNoticeAsync(AccountRecord account, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        return messages.SendAsync(
            AccountMessage.AccountDeleted(account.AccountId, account.Email, account.DisplayName), cancellationToken);
    }
}
