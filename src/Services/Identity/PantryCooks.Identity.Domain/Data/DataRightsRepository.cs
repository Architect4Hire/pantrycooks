using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Domain.Data;

/// <summary>
/// Export requests, the rows an export is built from, and the erasure itself. Every method is keyed by the
/// account the session named.
/// </summary>
/// <remarks>
/// Logs carry the account id, how many rows were erased and nothing else: never an address, a diet, an allergen
/// or a privacy choice (NF-09). The erasure is logged, because it is the one operation here that cannot be
/// undone.
/// </remarks>
internal interface IDataRightsRepository
{
    Task<AccountExport> AddExportAsync(AccountExport export, CancellationToken cancellationToken);

    /// <summary>
    /// How many exports the account has asked for since an instant, and when the oldest of them was asked for,
    /// for its own daily cap and the instant that cap resolves at.
    /// </summary>
    Task<ExportWindowUse> ExportsSinceAsync(Guid accountId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>One export of this account's. Null for an id that is unknown or belongs to another account.</summary>
    Task<AccountExport?> FindExportAsync(Guid accountId, Guid exportId, CancellationToken cancellationToken);

    /// <summary>Removes the account's exports that have expired, so nothing accumulates unread.</summary>
    Task<int> RemoveExpiredExportsAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken);

    Task RecordDownloadAsync(Guid exportId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Everything the account owns in this service, for its archive. Null when the account is gone.</summary>
    Task<AccountExportData?> ReadExportDataAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Erases the account: every row it owns deleted, its transport rows cleared, and its <c>Accounts</c> row left
    /// as a tombstone that holds nothing but its id (<see cref="AccountDataMap"/>). One transaction. False when
    /// there was no living account to erase.
    /// </summary>
    Task<bool> EraseAccountAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken);
}

internal sealed class DataRightsRepository(IdentityDbContext context, ILogger<DataRightsRepository> logger) : IDataRightsRepository
{
    public async Task<AccountExport> AddExportAsync(AccountExport export, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(export);

        context.AccountExports.Add(export);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return export;
    }

    public async Task<ExportWindowUse> ExportsSinceAsync(
        Guid accountId, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var window = context.AccountExports
            .Where(export => export.AccountId == accountId && export.RequestedAt >= since);

        var count = await window.CountAsync(cancellationToken).ConfigureAwait(false);
        var oldest = count == 0
            ? (DateTimeOffset?)null
            : await window.MinAsync(export => export.RequestedAt, cancellationToken).ConfigureAwait(false);

        return new ExportWindowUse(count, oldest);
    }

    public Task<AccountExport?> FindExportAsync(Guid accountId, Guid exportId, CancellationToken cancellationToken) =>
        context.AccountExports
            .AsNoTracking()
            .FirstOrDefaultAsync(export => export.ExportId == exportId && export.AccountId == accountId, cancellationToken);

    public Task<int> RemoveExpiredExportsAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken) =>
        context.AccountExports
            .Where(export => export.AccountId == accountId && export.ExpiresAt <= now)
            .ExecuteDeleteAsync(cancellationToken);

    public Task RecordDownloadAsync(Guid exportId, DateTimeOffset now, CancellationToken cancellationToken) =>
        context.AccountExports
            .Where(export => export.ExportId == exportId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(export => export.LastDownloadedAt, now)
                    .SetProperty(export => export.Downloads, export => export.Downloads + 1),
                cancellationToken);

    public async Task<AccountExportData?> ReadExportDataAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var account = await context.Accounts
            .AsNoTracking()
            .Living()
            .FirstOrDefaultAsync(row => row.Id == accountId, cancellationToken)
            .ConfigureAwait(false);

        if (account is null)
        {
            return null;
        }

        var roles = await (
            from held in context.AccountRoles.AsNoTracking()
            join role in context.Roles.AsNoTracking() on held.RoleId equals role.Id
            where held.UserId == accountId
            orderby role.Name
            select role.Name!).ToListAsync(cancellationToken).ConfigureAwait(false);

        var preferences = await context.AccountPreferences
            .AsNoTracking()
            .FirstOrDefaultAsync(row => row.AccountId == accountId, cancellationToken)
            .ConfigureAwait(false);

        var consent = await context.AccountConsentDecisions
            .AsNoTracking()
            .Where(row => row.AccountId == accountId)
            .OrderBy(row => row.DecidedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new AccountExportData(
            account.Email ?? string.Empty, account.DisplayName, account.CreatedAt, account.EmailConfirmed,
            roles, preferences, consent);
    }

    public async Task<bool> EraseAccountAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Through the execution strategy, because the connection retries on a transient failure and a retrying
        // strategy refuses a transaction the application opened itself. The whole erasure is retried from the
        // start, so the change tracker is cleared each time round: a tombstoned account held from a failed
        // attempt would otherwise be saved over the row read by the next one.
        var strategy = context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            context.ChangeTracker.Clear();
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            var account = await context.Accounts
                .Living()
                .FirstOrDefaultAsync(row => row.Id == accountId, cancellationToken)
                .ConfigureAwait(false);

            if (account is null)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return false;
            }

            // Every table AccountDataMap marks Erased, by name, so the map and the erasure cannot drift:
            // AccountDataMapTests holds these keys to the map's own list, and a table added to one without the
            // other fails the build.
            var erased = 0;
            foreach (var erase in ErasersFor(accountId).Values)
            {
                erased += await erase(cancellationToken).ConfigureAwait(false);
            }

            // The transport tables the building blocks own, including every sent outbox message about this account.
            erased += await TransportDataErasure
                .EraseAccountAsync(context, accountId.ToString(), cancellationToken).ConfigureAwait(false);

            Tombstone(account, now);
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

            logger.LogInformation("Erased account {AccountId}: {RowCount} rows deleted, the account row kept as a tombstone.",
                accountId, erased);
            return true;
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// One delete per table <see cref="AccountDataMap"/> marks <see cref="AccountDataDisposition.Erased"/>, keyed
    /// by the table's own name. The dictionary is what ties the erasure to the map: a table classified as erased
    /// with no entry here, or an entry for a table the map does not classify, fails
    /// <c>AccountDataMapTests</c>.
    /// </summary>
    internal IReadOnlyDictionary<string, Func<CancellationToken, Task<int>>> ErasersFor(Guid accountId) =>
        new Dictionary<string, Func<CancellationToken, Task<int>>>(StringComparer.Ordinal)
        {
            ["AccountRoles"] = token => context.AccountRoles
                .Where(held => held.UserId == accountId)
                .ExecuteDeleteAsync(token),

            ["AccountPreferences"] = token => context.AccountPreferences
                .Where(row => row.AccountId == accountId)
                .ExecuteDeleteAsync(token),

            ["AccountConsentDecisions"] = token => context.AccountConsentDecisions
                .Where(row => row.AccountId == accountId)
                .ExecuteDeleteAsync(token),

            ["AccountExports"] = token => context.AccountExports
                .Where(row => row.AccountId == accountId)
                .ExecuteDeleteAsync(token),
        };

    /// <summary>
    /// Clears every personal column and keeps the row. The id stays because it is the account's Pantry family
    /// subject and must never be issued to another person (PC-40); both normalized columns are freed, so the
    /// address can be used to sign up again — as a new account, with a new id.
    /// </summary>
    private static void Tombstone(Account account, DateTimeOffset now)
    {
        account.UserName = null;
        account.NormalizedUserName = null;
        account.Email = null;
        account.NormalizedEmail = null;
        account.EmailConfirmed = false;
        account.PasswordHash = null;
        account.PhoneNumber = null;
        account.PhoneNumberConfirmed = false;
        account.TwoFactorEnabled = false;
        account.DisplayName = string.Empty;
        account.ConfirmationLinkSentAt = null;
        account.ResetLinkSentAt = null;
        account.AccessFailedCount = 0;
        account.DeletedAt = now;

        // When the person joined is their data too, and AccountDataMap says deletion erases it. The column is
        // required, so it is overwritten rather than cleared: the epoch says "no date", and the only instant
        // the row still carries is the one the deletion happened at.
        account.CreatedAt = DateTimeOffset.UnixEpoch;

        // A new stamp ends every session signed in as this account at the gateway's next revalidation, and spends
        // every confirmation and reset token outstanding.
        account.SecurityStamp = Guid.NewGuid().ToString("N");
        account.ConcurrencyStamp = Guid.NewGuid().ToString("N");

        // Belt and braces: nothing can sign in as a tombstone anyway — there is no address and no password hash.
        account.LockoutEnabled = true;
        account.LockoutEnd = DateTimeOffset.MaxValue;
    }
}
