using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Catalog.Contracts;

namespace PantryCooks.Catalog.Domain.Data;

/// <summary>
/// Catalog's part of an account's deletion (PC-53), which it joined in RP.3.1 because that is when it first held
/// anything about anyone: the actor of every recorded admin action.
/// </summary>
internal interface ICatalogErasureDataLayer
{
    /// <summary>
    /// Clears the account from every action it took and from Catalog's transport rows, and publishes Catalog's answer
    /// in the same transaction, so Identity is told only if the erasure committed.
    /// </summary>
    /// <returns>How many recorded actions lost their actor.</returns>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class CatalogErasureDataLayer(
    CatalogDbContext context, IOutbox outbox, IClock clock) : ICatalogErasureDataLayer
{
    public async Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        // The actions stay and lose whom they name: an audit of what was done to the catalogue outlives the editor
        // who did it (AccountErasure.Anonymize, RP.3.1).
        var anonymised = await AdminAuditDataErasure.EraseAccountAsync(context, accountId, cancellationToken)
            .ConfigureAwait(false);

        await TransportDataErasure.EraseAccountAsync(context, accountId.ToString(), cancellationToken).ConfigureAwait(false);

        // Catalog records anonymous counts only, having never declared ErasesAnalyticsAccounts (PC-82), so there is
        // nothing of the account's in its funnel. Called all the same: the day it does declare it, this is already here.
        await AnalyticsDataErasure.EraseAccountAsync(context, accountId, cancellationToken).ConfigureAwait(false);

        outbox.Enqueue(new AccountDataErasedV1(accountId.ToString(), clock.UtcNow));
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return anonymised;
    }
}
