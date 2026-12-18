using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Audit;

namespace PantryCooks.Editorial.Domain.Data;

/// <summary>
/// The transaction every Editorial write is made in, and what a refused one takes back with it (RP.4.1, RP.4.2).
/// </summary>
/// <remarks>
/// <para>
/// Two things commit together everywhere in this service: the change, and its row in the append-only admin audit log
/// (RP.3.1, AD-09). A write that refuses must therefore record nothing — which is why the audit row is recorded
/// inside the transaction and forgotten when the work answers false.
/// </para>
/// <para>
/// A consumer host has already opened a transaction of its own, and writes the inbox row in it. There the tracker
/// cannot be cleared and the transaction cannot be rolled back, both belonging to whoever opened it, so a refused
/// write takes back only what this call added (RP.3.2, PC-266).
/// </para>
/// </remarks>
internal abstract class EditorialWrites(EditorialDbContext context, IAdminAuditLog audit)
{
    protected EditorialDbContext Context { get; } = context;

    protected IAdminAuditLog Audit { get; } = audit;

    protected Task<bool> InTransactionAsync(
        Func<CancellationToken, Task<bool>> work, CancellationToken cancellationToken)
    {
        if (Context.Database.CurrentTransaction is not null)
        {
            return WithoutRecordingARefusalAsync(work, cancellationToken);
        }

        var strategy = Context.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(async ct =>
        {
            // A retried attempt starts from what the database holds, not from what the failed one left tracked.
            Context.ChangeTracker.Clear();
            await using var transaction = await Context.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

            if (!await work(ct).ConfigureAwait(false))
            {
                await transaction.RollbackAsync(ct).ConfigureAwait(false);
                Context.ChangeTracker.Clear();
                return false;
            }

            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// Runs <paramref name="work"/> in the transaction already open and, when it refuses, detaches every admin audit
    /// row it added, so a change that did not happen is not recorded (RP.3.2, PC-266).
    /// </summary>
    private async Task<bool> WithoutRecordingARefusalAsync(
        Func<CancellationToken, Task<bool>> work, CancellationToken cancellationToken)
    {
        if (await work(cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        Audit.Forget();
        return false;
    }
}
