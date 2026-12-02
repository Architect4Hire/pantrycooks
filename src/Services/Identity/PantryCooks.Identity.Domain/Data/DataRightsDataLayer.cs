using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Identity.Domain.Gateways;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Domain.Data;

internal enum AccountDeletionStatus
{
    Deleted,

    /// <summary>No password, or not this account's. The attempt counts toward lockout.</summary>
    WrongPassword,

    /// <summary>The account is gone already, or was never there.</summary>
    NotFound,
}

/// <summary>
/// The export and deletion operations, composed: the repositories, the clock, and the email that follows a
/// deletion.
/// </summary>
/// <remarks>
/// The erasure's transaction belongs to <see cref="IDataRightsRepository.EraseAccountAsync"/>, because every
/// statement in it is one EF operation on one context. The notice email is sent after that transaction has
/// committed and is never part of it: an email that cannot be sent must not undo a deletion the person asked for
/// and has been told is final.
/// </remarks>
internal interface IDataRightsDataLayer
{
    /// <summary>
    /// Records a request for an export and returns it. Null when the account is gone; the count of recent
    /// requests when the account has used its allowance up.
    /// </summary>
    Task<ExportRequestResult> RequestExportAsync(Guid accountId, CancellationToken cancellationToken);

    Task<AccountExport?> FindExportAsync(Guid accountId, Guid exportId, CancellationToken cancellationToken);

    /// <summary>
    /// Builds the archive from the account's live rows and records the download. Null when the account is gone.
    /// </summary>
    Task<AccountExportArchiveServiceModel?> BuildArchiveAsync(
        Guid accountId, AccountExport export, CancellationToken cancellationToken);

    Task<AccountDeletionStatus> DeleteAccountAsync(Guid accountId, string currentPassword, CancellationToken cancellationToken);
}

/// <param name="Export">The request, or null when it was refused.</param>
/// <param name="Allowance">
/// How many requests the account has made in the window and when the oldest of them falls out of it, for the
/// refusal that carries the caller's own figures.
/// </param>
internal sealed record ExportRequestResult(AccountExport? Export, ExportAllowance? Allowance, bool AccountMissing)
{
    public static readonly ExportRequestResult Missing = new(null, null, true);

    public static ExportRequestResult Refused(ExportAllowance allowance) => new(null, allowance, false);

    public static ExportRequestResult Accepted(AccountExport export) => new(export, null, false);
}

internal sealed record ExportAllowance(int Used, int Limit, DateTimeOffset ResetsAt);

internal sealed class DataRightsDataLayer(
    IDataRightsRepository dataRights,
    IAccountRepository accounts,
    IAccountMessageGateway messages,
    IClock clock) : IDataRightsDataLayer
{
    public async Task<ExportRequestResult> RequestExportAsync(Guid accountId, CancellationToken cancellationToken)
    {
        if (await accounts.FindSessionAccountAsync(accountId, cancellationToken).ConfigureAwait(false) is null)
        {
            return ExportRequestResult.Missing;
        }

        var now = clock.UtcNow;

        // Expired requests go first, so the cap counts what is still useful and nothing accumulates unread.
        await dataRights.RemoveExpiredExportsAsync(accountId, now, cancellationToken).ConfigureAwait(false);

        var windowStart = now - DataRightsPolicy.ExportWindow;
        var used = await dataRights.CountExportsSinceAsync(accountId, windowStart, cancellationToken).ConfigureAwait(false);
        if (used >= DataRightsPolicy.MaxExportsPerWindow)
        {
            return ExportRequestResult.Refused(
                new ExportAllowance(used, DataRightsPolicy.MaxExportsPerWindow, now + DataRightsPolicy.ExportWindow));
        }

        var export = await dataRights.AddExportAsync(
            new AccountExport
            {
                ExportId = Guid.CreateVersion7(now),
                AccountId = accountId,
                RequestedAt = now,

                // Identity is the only service that holds anything today, so the archive can be built the moment
                // it is asked for. When a second one does, this is the instant the last of them answered.
                ReadyAt = now,
                ExpiresAt = now + DataRightsPolicy.ExportLifetime,
            },
            cancellationToken).ConfigureAwait(false);

        return ExportRequestResult.Accepted(export);
    }

    public Task<AccountExport?> FindExportAsync(Guid accountId, Guid exportId, CancellationToken cancellationToken) =>
        dataRights.FindExportAsync(accountId, exportId, cancellationToken);

    public async Task<AccountExportArchiveServiceModel?> BuildArchiveAsync(
        Guid accountId, AccountExport export, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(export);

        var data = await dataRights.ReadExportDataAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (data is null)
        {
            return null;
        }

        var bytes = ExportArchive.Write(export.ExportId, export.RequestedAt, clock.UtcNow, data);
        await dataRights.RecordDownloadAsync(export.ExportId, clock.UtcNow, cancellationToken).ConfigureAwait(false);
        return new AccountExportArchiveServiceModel(bytes, DataRightsPolicy.ArchiveFileName(export.ExportId));
    }

    public async Task<AccountDeletionStatus> DeleteAccountAsync(
        Guid accountId, string currentPassword, CancellationToken cancellationToken)
    {
        // The address and the name are read before the erasure, because after it there is nothing to address.
        var account = await accounts.FindSessionAccountAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return AccountDeletionStatus.NotFound;
        }

        if (!await accounts.CheckOwnPasswordAsync(accountId, currentPassword, cancellationToken).ConfigureAwait(false))
        {
            return AccountDeletionStatus.WrongPassword;
        }

        if (!await dataRights.EraseAccountAsync(accountId, clock.UtcNow, cancellationToken).ConfigureAwait(false))
        {
            return AccountDeletionStatus.NotFound;
        }

        // After the commit. A mail server that is down leaves the account deleted and the person un-emailed,
        // which is the right way round.
        await messages.SendAsync(
            AccountMessage.AccountDeleted(accountId, account.Email, account.DisplayName), cancellationToken)
            .ConfigureAwait(false);

        return AccountDeletionStatus.Deleted;
    }
}
