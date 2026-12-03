using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain.Data;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Domain.Business;

/// <summary>
/// A person's data rights over their account (RP.0.8, AC-05, NF-09): a copy of everything it holds, and its erasure.
/// </summary>
/// <remarks>
/// An export is an operation that holds no copy of the data: its archive is built from what the account holds when it
/// is downloaded, so nothing personal sits at rest twice. Nothing here logs what an archive contains.
/// </remarks>
internal interface IDataRightsBusiness
{
    Task<OperationResult<DataExportServiceModel>> RequestExportAsync(Guid accountId, CancellationToken cancellationToken);

    Task<OperationResult<DataExportServiceModel>> GetExportAsync(Guid accountId, Guid exportId, CancellationToken cancellationToken);

    Task<OperationResult<IReadOnlyList<DataExportServiceModel>>> ListExportsAsync(Guid accountId, CancellationToken cancellationToken);

    Task<OperationResult<DataExportArchiveServiceModel>> DownloadAsync(Guid accountId, Guid exportId, CancellationToken cancellationToken);

    Task<OperationResult<AccountChangeServiceModel>> DeleteAccountAsync(Guid accountId, DeleteAccountViewModel input, CancellationToken cancellationToken);

    /// <summary>
    /// Records another service's answer to an account's deletion (PC-53). It names a service, not a person: the
    /// account it is about has already been erased here, so there is nothing of it left to authorise against.
    /// </summary>
    /// <returns>Whether this answer completed the deletion.</returns>
    Task<bool> RecordErasureAnswerAsync(string accountId, string service, CancellationToken cancellationToken);
}

internal sealed class DataRightsBusiness(IDataRightsDataLayer data, IClock clock, ILogger<DataRightsBusiness> logger) : IDataRightsBusiness
{
    public async Task<bool> RecordErasureAnswerAsync(string accountId, string service, CancellationToken cancellationToken)
    {
        // An id a producer's outbox wrote is still checked to be one, and a service name is checked to be a
        // participant: an answer from a service Identity is not waiting for would otherwise be recorded and could
        // never complete anything (.claude/rules/messaging.md, "Consuming").
        if (!Guid.TryParse(accountId, out var account))
        {
            throw new ArgumentException("Not an account id.", nameof(accountId));
        }

        if (!AccountDeletionParticipants.All.Contains(service, StringComparer.Ordinal))
        {
            throw new ArgumentException($"'{service}' is not a service the deletion waits for.", nameof(service));
        }

        var completed = await data.RecordErasureAnswerAsync(account, service, clock.UtcNow, cancellationToken).ConfigureAwait(false);

        if (completed)
        {
            logger.LogInformation("An account's deletion is complete: every service has erased its data.");
        }

        return completed;
    }

    public async Task<OperationResult<DataExportServiceModel>> RequestExportAsync(Guid accountId, CancellationToken cancellationToken)
    {
        if (!await data.AccountExistsAsync(accountId, cancellationToken).ConfigureAwait(false))
        {
            return AccountNotFound();
        }

        var now = clock.UtcNow;
        if (await data.LatestExportAsync(accountId, cancellationToken).ConfigureAwait(false) is { } recent
            && now - recent.RequestedAt < DataRightsPolicy.ExportReuseWindow
            && now < recent.ExpiresAt)
        {
            return ToServiceModel(recent, now);
        }

        var export = new DataExportRecord(Guid.CreateVersion7(now), now, now + DataRightsPolicy.ExportLifetime);
        await data.AddExportAsync(accountId, export, now, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Data export {ExportId} requested for account {AccountId}.", export.Id, accountId);
        return ToServiceModel(export, now);
    }

    public async Task<OperationResult<DataExportServiceModel>> GetExportAsync(
        Guid accountId, Guid exportId, CancellationToken cancellationToken) =>
        await data.FindExportAsync(accountId, exportId, cancellationToken).ConfigureAwait(false) is { } export
            ? ToServiceModel(export, clock.UtcNow)
            : ExportNotFound();

    public async Task<OperationResult<IReadOnlyList<DataExportServiceModel>>> ListExportsAsync(
        Guid accountId, CancellationToken cancellationToken)
    {
        if (!await data.AccountExistsAsync(accountId, cancellationToken).ConfigureAwait(false))
        {
            return AccountNotFound();
        }

        var now = clock.UtcNow;
        var exports = await data.ListExportsAsync(accountId, DataRightsPolicy.ExportsListed, cancellationToken).ConfigureAwait(false);
        return OperationResult<IReadOnlyList<DataExportServiceModel>>.Success([.. exports.Select(export => ToServiceModel(export, now))]);
    }

    public async Task<OperationResult<DataExportArchiveServiceModel>> DownloadAsync(
        Guid accountId, Guid exportId, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        if (await data.FindExportAsync(accountId, exportId, cancellationToken).ConfigureAwait(false) is not { } export)
        {
            return ExportNotFound();
        }

        if (now >= export.ExpiresAt)
        {
            return OperationError.Of(DataRightsErrorCodes.ExportExpired, "This copy of your data has expired. Ask for a new one.");
        }

        if (await data.SnapshotAsync(accountId, cancellationToken).ConfigureAwait(false) is not { } snapshot)
        {
            return AccountNotFound();
        }

        logger.LogInformation("Built the archive for data export {ExportId} of account {AccountId}.", export.Id, accountId);
        return new DataExportArchiveServiceModel(AccountDataArchive.FileNameFor(now), AccountDataArchive.Write(snapshot, now));
    }

    public async Task<OperationResult<AccountChangeServiceModel>> DeleteAccountAsync(
        Guid accountId, DeleteAccountViewModel input, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(input.CurrentPassword))
        {
            return DeletionRefused("Enter your password to delete your account.");
        }

        switch (await data.VerifyPasswordAsync(accountId, input.CurrentPassword, cancellationToken).ConfigureAwait(false))
        {
            case PasswordCheckStatus.NotFound:
                return AccountNotFound();
            case PasswordCheckStatus.Incorrect:
                return DeletionRefused("Your password is not right. Nothing was deleted.");
        }

        if (!await data.EraseAccountAsync(accountId, clock.UtcNow, cancellationToken).ConfigureAwait(false))
        {
            return AccountNotFound();
        }

        logger.LogInformation("Account {AccountId} erased at its owner's request.", accountId);
        return AccountChangeServiceModel.AccountDeleted;
    }

    private static DataExportServiceModel ToServiceModel(DataExportRecord export, DateTimeOffset now) =>
        new(export.Id, now < export.ExpiresAt ? DataExportStatuses.Ready : DataExportStatuses.Expired, export.RequestedAt, export.ExpiresAt);

    private static OperationError DeletionRefused(string message) =>
        new(DataRightsErrorCodes.DeletionInvalid, message, new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["currentPassword"] = [message],
        });

    private static OperationError ExportNotFound() =>
        OperationError.Of(DataRightsErrorCodes.ExportNotFound, "There is no such copy of your data.");

    private static OperationError AccountNotFound() =>
        OperationError.Of(AccountErrorCodes.AccountNotFound, "This account no longer exists.");
}
