using Microsoft.EntityFrameworkCore;

namespace PantryCooks.Identity.Domain.Data;

/// <summary>
/// One transaction around several repository calls, for a DataLayer that owns it (<c>.claude/rules/backend.md</c>,
/// "Validation and transactions"). Run under the context's execution strategy, so a transient SQL Server failure
/// retries the whole unit rather than half of it.
/// </summary>
internal interface IIdentityTransactions
{
    /// <summary>
    /// Runs <paramref name="work"/> in one transaction, committed only when it answers true; on false, or on a throw,
    /// nothing it wrote is kept.
    /// </summary>
    Task<bool> RunAsync(Func<CancellationToken, Task<bool>> work, CancellationToken cancellationToken);
}

internal sealed class IdentityTransactions(IdentityDbContext context) : IIdentityTransactions
{
    public Task<bool> RunAsync(Func<CancellationToken, Task<bool>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        var strategy = context.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(async ct =>
        {
            // A retried attempt starts from what the database holds, not from what the failed one left tracked.
            context.ChangeTracker.Clear();
            await using var transaction = await context.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            if (!await work(ct).ConfigureAwait(false))
            {
                await transaction.RollbackAsync(ct).ConfigureAwait(false);
                context.ChangeTracker.Clear();
                return false;
            }

            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken);
    }
}
