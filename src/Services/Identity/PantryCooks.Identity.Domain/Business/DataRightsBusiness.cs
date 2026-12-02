using System.Globalization;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Identity.Domain.Data;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Domain.Business;

/// <summary>
/// The data-rights rules (AC-05, NF-09): what an export is, how long it lasts, and what deleting an account
/// means.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Deletion is immediate and final</strong> (the owner's choice for RP.0.8). The current password is the
/// proof the person at the keyboard owns the account; after that every row the account owns is erased in one
/// transaction and the <c>Accounts</c> row is left as a tombstone holding nothing but its id, so the id — the
/// account's Pantry family subject — is never issued to another person (PC-40). The address is freed, so it can
/// be used to sign up again, as a new account.
/// </para>
/// <para>
/// <strong>No <c>AccountDeletionRequested</c> event, yet.</strong> <c>.claude/rules/tenancy.md</c> makes deletion
/// a choreographed workflow: Identity publishes, every service that holds account or household data erases and
/// answers, and Identity completes the deletion when all have. There is no second service that holds any, and the
/// emulator refuses a topic with no subscription (PC-18), so today Identity erases its own and is done. The first
/// service that stores account data joins that workflow in the same change, and this is where it starts.
/// </para>
/// <para>
/// <strong>Nothing here is logged.</strong> The erasure itself is logged by the repository, by account id and row
/// count; this layer writes nothing, because what an export holds is the account's own data.
/// </para>
/// </remarks>
internal interface IDataRightsBusiness
{
    Task<OperationResult<AccountExportServiceModel>> RequestExportAsync(Guid accountId, CancellationToken cancellationToken);

    Task<OperationResult<AccountExportServiceModel>> GetExportAsync(
        Guid accountId, string exportId, CancellationToken cancellationToken);

    Task<OperationResult<AccountExportArchiveServiceModel>> DownloadExportAsync(
        Guid accountId, string exportId, CancellationToken cancellationToken);

    Task<OperationResult<AccountDeletedServiceModel>> DeleteAccountAsync(
        Guid accountId, DeleteAccountViewModel input, CancellationToken cancellationToken);
}

internal sealed class DataRightsBusiness(IDataRightsDataLayer data, IClock clock) : IDataRightsBusiness
{
    public async Task<OperationResult<AccountExportServiceModel>> RequestExportAsync(
        Guid accountId, CancellationToken cancellationToken)
    {
        var result = await data.RequestExportAsync(accountId, cancellationToken).ConfigureAwait(false);

        if (result.AccountMissing)
        {
            return AccountGone();
        }

        if (result.Allowance is { } allowance)
        {
            return Exhausted(allowance);
        }

        return ToServiceModel(result.Export!, clock.UtcNow);
    }

    public async Task<OperationResult<AccountExportServiceModel>> GetExportAsync(
        Guid accountId, string exportId, CancellationToken cancellationToken)
    {
        if (await FindAsync(accountId, exportId, cancellationToken).ConfigureAwait(false) is not { } found)
        {
            return ExportNotFound();
        }

        // An expired export is still readable as an operation resource — that is how the page explains why the
        // download no longer works — so this is the one read that does not refuse one.
        return ToServiceModel(found, clock.UtcNow);
    }

    public async Task<OperationResult<AccountExportArchiveServiceModel>> DownloadExportAsync(
        Guid accountId, string exportId, CancellationToken cancellationToken)
    {
        if (await FindAsync(accountId, exportId, cancellationToken).ConfigureAwait(false) is not { } found)
        {
            return ExportNotFound();
        }

        if (found.ExpiresAt <= clock.UtcNow)
        {
            return OperationError.Of(DataRightsErrorCodes.ExportGone,
                "This export has expired. Ask for a new one and it will be ready straight away.");
        }

        return await data.BuildArchiveAsync(accountId, found, cancellationToken).ConfigureAwait(false) is { } archive
            ? archive
            : AccountGone();
    }

    public async Task<OperationResult<AccountDeletedServiceModel>> DeleteAccountAsync(
        Guid accountId, DeleteAccountViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var password = input.CurrentPassword ?? string.Empty;
        if (password.Length == 0)
        {
            return OperationError.ForField(DataRightsErrorCodes.DeletionInvalid,
                "Check the highlighted fields.", "currentPassword", "Enter your password to confirm.");
        }

        return await data.DeleteAccountAsync(accountId, password, cancellationToken).ConfigureAwait(false) switch
        {
            AccountDeletionStatus.Deleted => new AccountDeletedServiceModel(
                AccountDeletedServiceModel.Deleted, Groups(AccountDataMap.Deleted)),

            // The same answer as a wrong password change: it says nothing beyond "that is not the password".
            AccountDeletionStatus.WrongPassword => OperationError.ForField(DataRightsErrorCodes.DeletionInvalid,
                "That password is not right.", "currentPassword", "That password is not right."),

            AccountDeletionStatus.NotFound => AccountGone(),
            var status => throw new InvalidOperationException($"Unhandled account deletion status {status}."),
        };
    }

    /// <summary>A well-formed id of this account's export, or null — an unreadable id is not found, not a 400.</summary>
    private async Task<AccountExport?> FindAsync(Guid accountId, string exportId, CancellationToken cancellationToken) =>
        Guid.TryParseExact(exportId, "D", out var id)
            ? await data.FindExportAsync(accountId, id, cancellationToken).ConfigureAwait(false)
            : null;

    private static AccountExportServiceModel ToServiceModel(AccountExport export, DateTimeOffset now) => new(
        export.ExportId.ToString("D"),
        export.ExpiresAt <= now ? AccountExportServiceModel.Expired : AccountExportServiceModel.Ready,
        export.RequestedAt,
        export.ReadyAt,
        export.ExpiresAt,
        export.Downloads,
        DataRightsPolicy.ArchiveFileName(export.ExportId),
        Groups(AccountDataMap.Exported));

    private static IReadOnlyList<AccountDataGroupServiceModel> Groups(IReadOnlyList<AccountDataTable> tables) =>
        [.. tables.Select(table => new AccountDataGroupServiceModel(
            table.Table, table.Holds, Wire(table.Disposition), table.ExportFile))];

    private static string Wire(AccountDataDisposition disposition) => disposition switch
    {
        AccountDataDisposition.Tombstoned => "tombstoned",
        AccountDataDisposition.Erased => "erased",
        AccountDataDisposition.TransportCleared => "transport-cleared",
        _ => "not-account-data",
    };

    private static OperationError Exhausted(ExportAllowance allowance) =>
        new(DataRightsErrorCodes.ExportExhausted,
            $"You have asked for {allowance.Used.ToString(CultureInfo.InvariantCulture)} exports today, which is "
            + $"as many as PantryCooks keeps at once. Download one of them, or try again tomorrow.",
            new Dictionary<string, string[]>(),
            new Dictionary<string, object?>
            {
                ["used"] = allowance.Used,
                ["limit"] = allowance.Limit,
                [ProblemResults.RetryAtExtension] = allowance.ResetsAt,
            });

    private static OperationError ExportNotFound() =>
        OperationError.Of(DataRightsErrorCodes.ExportNotFound, "There is no such export.");

    private static OperationError AccountGone() =>
        OperationError.Of(AccountErrorCodes.AccountNotFound, "This account no longer exists.");
}
