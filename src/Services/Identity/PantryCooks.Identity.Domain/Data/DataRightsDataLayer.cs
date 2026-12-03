using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Domain.Data;

/// <summary>
/// Data exports and account deletion (RP.0.8, AC-05). The erasure is one transaction over every table
/// <see cref="IdentityAccountData.Tables"/> lists as deleted, with the tombstone it leaves.
/// </summary>
/// <remarks>
/// The erasure publishes <c>Identity.AccountDeletionRequested.v1</c> in that same transaction and leaves
/// <see cref="AccountDeletion.CompletedAt"/> unset; each participating service erases its own data and answers with
/// its <c>AccountDataErased</c>, which <see cref="IDataRightsDataLayer.RecordErasureAnswerAsync"/> records and which
/// completes the deletion once they all have (PC-53).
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

    /// <summary>Records one service's erasure answer; true when it completed the deletion (PC-53).</summary>
    Task<bool> RecordErasureAnswerAsync(Guid accountId, string service, DateTimeOffset now, CancellationToken cancellationToken);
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

    // No transaction of its own: the consumer host already holds one with the inbox row in it, so the answer and
    // the record that the message was handled commit together or not at all (.claude/rules/messaging.md).
    public Task<bool> RecordErasureAnswerAsync(Guid accountId, string service, DateTimeOffset now, CancellationToken cancellationToken) =>
        dataRights.RecordErasureAnswerAsync(accountId, service, now, cancellationToken);
}
