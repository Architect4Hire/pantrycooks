using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence.Outbox;

namespace PantryCooks.BuildingBlocks.Persistence;

/// <summary>
/// The account's rows in a service's transport tables, for its <c>AccountDeletionRequested</c> handler
/// (<c>.claude/rules/tenancy.md</c>, "Ownership across services"): every idempotency record the account made, whose
/// stored results may be its data, and every sent outbox message about it. A message not yet sent is left to be
/// sent — it may be the very event that tells others to erase. The inbox holds no account data.
/// </summary>
public static class TransportDataErasure
{
    /// <summary>
    /// The transport tables every service's context maps, as its account-data list names them (RP.0.8). A service
    /// adds these to its own tables, so its coverage guard sees every table it has.
    /// </summary>
    public static IReadOnlyList<AccountDataTable> Tables { get; } =
    [
        new("OutboxMessages", AccountErasure.Delete,
            "Sent messages about the account are deleted; one not yet sent is left to go, since it may be the event that tells others to erase.")
        {
            NotExportedBecause = "Transport: copies of events the service published, not something the person gave or made.",
        },
        new("InboxMessages", AccountErasure.NotAccountData,
            "Message ids and handler names only, so a delivery is handled once."),
        new("IdempotencyRecords", AccountErasure.Delete,
            "The account's idempotency records, whose stored results may be its data.")
        {
            NotExportedBecause = "Transport: short-lived replays of answers the person already received.",
        },
    ];

    /// <returns>How many rows were deleted.</returns>
    public static async Task<int> EraseAccountAsync(ServiceDbContext context, string accountId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);

        var deleted = await context.IdempotencyRecords
            .Where(record => record.AccountId == accountId)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        deleted += await context.OutboxMessages
            .Where(message => message.AccountId == accountId && message.Status == OutboxMessageStatus.Sent)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        return deleted;
    }
}
