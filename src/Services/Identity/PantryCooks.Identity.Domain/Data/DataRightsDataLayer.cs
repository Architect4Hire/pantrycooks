using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Domain.Data;

/// <summary>
/// Data exports and account deletion (RP.0.8, AC-05). The erasure is one transaction over every table
/// <see cref="IdentityAccountData.Tables"/> lists as deleted, with the tombstone it leaves.
/// </summary>
/// <remarks>
/// No event is published yet: no other service holds account data, and the emulator refuses <c>identity-events</c>
/// until a service subscribes to it (PC-18). The first service that stores account data publishes
/// <c>AccountDeletionRequested</c> here, in this transaction, and leaves <see cref="AccountDeletion.CompletedAt"/>
/// unset until every service has answered (<c>docs/architecture-decisions/rp-0-8-data-rights.md</c>).
/// </remarks>
internal interface IDataRightsDataLayer
{
    Task<bool> AccountExistsAsync(Guid accountId, CancellationToken cancellationToken);

    Task<DataExportRecord?> FindExportAsync(Guid accountId, Guid exportId, CancellationToken cancellationToken);

    Task<DataExportRecord?> LatestExportAsync(Guid accountId, CancellationToken cancellationToken);

    Task<IReadOnlyList<DataExportRecord>> ListExportsAsync(Guid accountId, int count, CancellationToken cancellationToken);

    Task AddExportAsync(Guid accountId, DataExportRecord export, DateTimeOffset now, CancellationToken cancellationToken);

    Task<AccountDataSnapshot?> SnapshotAsync(Guid accountId, CancellationToken cancellationToken);

    Task<PasswordCheckStatus> VerifyPasswordAsync(Guid accountId, string password, CancellationToken cancellationToken);

    /// <summary>False, and nothing erased, when the account no longer exists.</summary>
    Task<bool> EraseAccountAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken);
}

internal sealed class DataRightsDataLayer(
    IDataRightsRepository dataRights,
    IAccountRepository accounts,
    IPreferencesRepository preferences,
    IIdentityTransactions transactions) : IDataRightsDataLayer
{
    public Task<bool> AccountExistsAsync(Guid accountId, CancellationToken cancellationToken) =>
        preferences.AccountExistsAsync(accountId, cancellationToken);

    public Task<DataExportRecord?> FindExportAsync(Guid accountId, Guid exportId, CancellationToken cancellationToken) =>
        dataRights.FindExportAsync(accountId, exportId, cancellationToken);

    public Task<DataExportRecord?> LatestExportAsync(Guid accountId, CancellationToken cancellationToken) =>
        dataRights.LatestExportAsync(accountId, cancellationToken);

    public Task<IReadOnlyList<DataExportRecord>> ListExportsAsync(Guid accountId, int count, CancellationToken cancellationToken) =>
        dataRights.ListExportsAsync(accountId, count, cancellationToken);

    public Task AddExportAsync(Guid accountId, DataExportRecord export, DateTimeOffset now, CancellationToken cancellationToken) =>
        transactions.RunAsync(async ct =>
        {
            await dataRights.AddExportAsync(accountId, export, now, ct).ConfigureAwait(false);
            return true;
        }, cancellationToken);

    public Task<AccountDataSnapshot?> SnapshotAsync(Guid accountId, CancellationToken cancellationToken) =>
        dataRights.SnapshotAsync(accountId, cancellationToken);

    public Task<PasswordCheckStatus> VerifyPasswordAsync(Guid accountId, string password, CancellationToken cancellationToken) =>
        accounts.VerifyPasswordAsync(accountId, password, cancellationToken);

    public Task<bool> EraseAccountAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken) =>
        transactions.RunAsync(ct => dataRights.EraseAccountAsync(accountId, now, ct), cancellationToken);
}
