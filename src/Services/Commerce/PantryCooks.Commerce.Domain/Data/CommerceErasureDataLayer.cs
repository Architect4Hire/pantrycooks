using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Commerce.Contracts;

namespace PantryCooks.Commerce.Domain.Data;

/// <summary>Commerce's part of an account's deletion (PC-53).</summary>
internal interface ICommerceErasureDataLayer
{
    /// <summary>
    /// Clears the account from every action it took and from Commerce's transport rows, and publishes Commerce's
    /// answer in the consumer host's transaction, so Identity is told only if the erasure committed.
    /// </summary>
    /// <returns>How many recorded actions lost their actor.</returns>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class CommerceErasureDataLayer(
    CommerceDbContext context, IOutbox outbox, IClock clock) : ICommerceErasureDataLayer
{
    public async Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var anonymised = await AdminAuditDataErasure.EraseAccountAsync(context, accountId, cancellationToken).ConfigureAwait(false);
        await TransportDataErasure.EraseAccountAsync(context, accountId.ToString(), cancellationToken).ConfigureAwait(false);

        // Commerce records anonymous counts only (PC-82), so there is nothing of the account's in its funnel. Called
        // all the same: the day it declares otherwise, this is already here.
        await AnalyticsDataErasure.EraseAccountAsync(context, accountId, cancellationToken).ConfigureAwait(false);

        outbox.Enqueue(new AccountDataErasedV1(accountId.ToString(), clock.UtcNow));
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return anonymised;
    }
}
