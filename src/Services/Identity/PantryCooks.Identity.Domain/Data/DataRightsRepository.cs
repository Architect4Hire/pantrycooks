using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Domain.Data;

/// <summary>
/// The account's exports, everything an export archive is read from, and the erasure that deletes it all. Reads and
/// writes run under the account query filter, for the session's account.
/// </summary>
internal interface IDataRightsRepository
{
    Task<DataExportRecord?> FindExportAsync(Guid accountId, Guid exportId, CancellationToken cancellationToken);

    Task<DataExportRecord?> LatestExportAsync(Guid accountId, CancellationToken cancellationToken);

    Task<IReadOnlyList<DataExportRecord>> ListExportsAsync(Guid accountId, int count, CancellationToken cancellationToken);

    /// <summary>Records a new export and deletes the account's exports that expired before <paramref name="now"/>.</summary>
    Task AddExportAsync(Guid accountId, DataExportRecord export, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Everything the account holds in Identity, or null when the account no longer exists.</summary>
    Task<AccountDataSnapshot?> SnapshotAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes every row <see cref="IdentityAccountData.Tables"/> lists as deleted for the account, writes its
    /// tombstone, and publishes <c>AccountDeletionRequested</c> for the services that hold its data too (PC-53).
    /// False, having deleted nothing that matters, when the account no longer exists. The caller owns the
    /// transaction.
    /// </summary>
    Task<bool> EraseAccountAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Records that one service has erased everything it held about a deleted account, and completes the deletion
    /// once every participant has (PC-53). Idempotent: a second answer from the same service changes nothing.
    /// </summary>
    /// <returns>Whether this answer completed the deletion.</returns>
    Task<bool> RecordErasureAnswerAsync(Guid accountId, string service, DateTimeOffset now, CancellationToken cancellationToken);
}

internal sealed class DataRightsRepository(IdentityDbContext context, IOutbox outbox) : IDataRightsRepository
{
    public async Task<DataExportRecord?> FindExportAsync(Guid accountId, Guid exportId, CancellationToken cancellationToken) =>
        await context.DataExports.AsNoTracking()
            .Where(export => export.AccountId == accountId && export.Id == exportId)
            .Select(export => new DataExportRecord(export.Id, export.RequestedAt, export.ExpiresAt))
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<DataExportRecord?> LatestExportAsync(Guid accountId, CancellationToken cancellationToken) =>
        (await ListExportsAsync(accountId, 1, cancellationToken).ConfigureAwait(false)).SingleOrDefault();

    public async Task<IReadOnlyList<DataExportRecord>> ListExportsAsync(Guid accountId, int count, CancellationToken cancellationToken) =>
        await context.DataExports.AsNoTracking()
            .Where(export => export.AccountId == accountId)
            .OrderByDescending(export => export.RequestedAt).ThenByDescending(export => export.Id)
            .Take(count)
            .Select(export => new DataExportRecord(export.Id, export.RequestedAt, export.ExpiresAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task AddExportAsync(Guid accountId, DataExportRecord export, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await context.DataExports
            .Where(existing => existing.AccountId == accountId && existing.ExpiresAt <= now)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        context.DataExports.Add(new DataExport
        {
            Id = export.Id,
            AccountId = accountId,
            RequestedAt = export.RequestedAt,
            ExpiresAt = export.ExpiresAt,
        });
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<AccountDataSnapshot?> SnapshotAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var account = await context.Accounts.AsNoTracking()
            .Where(row => row.Id == accountId)
            .Select(row => new AccountExportRecord(row.Email!, row.DisplayName, row.EmailConfirmed, row.CreatedAt))
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return null;
        }

        var roles = await (
                from held in context.AccountRoles.AsNoTracking()
                join role in context.Roles.AsNoTracking() on held.RoleId equals role.Id
                where held.UserId == accountId
                select role.Name!)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var preferences = await context.AccountPreferences.AsNoTracking()
            .SingleOrDefaultAsync(row => row.AccountId == accountId, cancellationToken).ConfigureAwait(false);

        var consent = await context.ConsentRecords.AsNoTracking()
            .Where(row => row.AccountId == accountId)
            .OrderBy(row => row.Id)
            .Select(row => new ConsentExportRecord(row.Purpose, row.Version, row.Granted, row.Source, row.RecordedAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var exports = await context.DataExports.AsNoTracking()
            .Where(row => row.AccountId == accountId)
            .OrderBy(row => row.RequestedAt)
            .Select(row => new DataExportExportRecord(row.RequestedAt, row.ExpiresAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return new AccountDataSnapshot(
            account,
            [.. roles.Order(StringComparer.Ordinal)],
            preferences is null
                ? null
                : new PreferencesExportRecord(preferences.Diets, preferences.Allergens, preferences.Dislikes, preferences.SkillLevel,
                    preferences.UnitSystem, preferences.HouseholdSize, preferences.UpdatedAt),
            consent,
            exports);
    }

    public async Task<bool> RecordErasureAnswerAsync(
        Guid accountId, string service, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var answered = await context.AccountDeletionAcknowledgements
            .Where(answer => answer.AccountId == accountId)
            .Select(answer => answer.Service)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        if (!answered.Contains(service, StringComparer.Ordinal))
        {
            context.AccountDeletionAcknowledgements.Add(new AccountDeletionAcknowledgement
            {
                AccountId = accountId,
                Service = service,
                AcknowledgedAt = now,
            });
            answered.Add(service);
        }

        // The tombstone may be missing: an answer can only follow Identity's own erasure, but a replayed message
        // from a long-purged deletion would find nothing, and inventing a tombstone for it would be a lie.
        var deletion = await context.AccountDeletions
            .SingleOrDefaultAsync(row => row.AccountId == accountId, cancellationToken).ConfigureAwait(false);

        var complete = deletion is { CompletedAt: null }
            && AccountDeletionParticipants.All.All(participant => answered.Contains(participant, StringComparer.Ordinal));

        if (complete)
        {
            deletion!.CompletedAt = now;
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return complete;
    }

    public async Task<bool> EraseAccountAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // What the account owns first, then the account. Each table's own delete, rather than the cascades alone, so
        // the erasure says what it touches in the order IdentityAccountData lists it.
        await context.ConsentRecords.Where(row => row.AccountId == accountId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await context.DataExports.Where(row => row.AccountId == accountId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await context.AccountPreferences.Where(row => row.AccountId == accountId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await context.AccountRoles.Where(row => row.UserId == accountId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        if (await context.Accounts.Where(row => row.Id == accountId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false) == 0)
        {
            return false;
        }

        // Complete only when nobody else holds the account's data. A participant leaves it null until it answers
        // (PC-53); its AccountDataErased is what sets it.
        var participants = AccountDeletionParticipants.All.Count;
        context.AccountDeletions.Add(new AccountDeletion
        {
            AccountId = accountId,
            RequestedAt = now,
            CompletedAt = participants == 0 ? now : null,
        });

        // In the erasure's own transaction, so a service is told to erase only if Identity's own erasure committed
        // (.claude/rules/messaging.md, "Publishing").
        if (participants > 0)
        {
            outbox.Enqueue(new AccountDeletionRequestedV1(accountId.ToString(), now));
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Sent messages about the account go; one not yet sent is left to go, which is what carries the erasure
        // event out to the other services (TransportDataErasure).
        await TransportDataErasure.EraseAccountAsync(context, accountId.ToString(), cancellationToken).ConfigureAwait(false);

        // Every funnel row that named the account (RP.0.11). A row that never named anyone is an anonymous count
        // and is not this account's to delete.
        await AnalyticsDataErasure.EraseAccountAsync(context, accountId, cancellationToken).ConfigureAwait(false);
        return true;
    }
}
