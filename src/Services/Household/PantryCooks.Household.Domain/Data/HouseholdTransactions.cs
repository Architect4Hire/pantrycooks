using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace PantryCooks.Household.Domain.Data;

/// <summary>
/// One transaction around several writes, for a DataLayer that owns it (<c>.claude/rules/backend.md</c>, "Validation and
/// transactions"). Run under the context's execution strategy, so a transient failure, a deadlock included, retries the
/// whole unit rather than half of it.
/// </summary>
internal interface IHouseholdTransactions
{
    /// <summary>
    /// Runs <paramref name="work"/> in one transaction, kept only when it answers true; on false, or on a throw, nothing
    /// it wrote is kept. Inside the consumer host's own transaction it is a savepoint of that one.
    /// </summary>
    Task<bool> RunAsync(Func<CancellationToken, Task<bool>> work, CancellationToken cancellationToken);
}

internal sealed class HouseholdTransactions(HouseholdDbContext context) : IHouseholdTransactions
{
    private const string Savepoint = "HouseholdWork";

    public async Task<bool> RunAsync(Func<CancellationToken, Task<bool>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);

        if (context.Database.CurrentTransaction is { } outer)
        {
            await outer.CreateSavepointAsync(Savepoint, cancellationToken).ConfigureAwait(false);
            try
            {
                if (await work(cancellationToken).ConfigureAwait(false))
                {
                    return true;
                }
            }
            catch (Exception) when (outer.GetDbTransaction().Connection is not null)
            {
                // Not when the database has ended the transaction itself, as it does a deadlock's victim: there is no
                // savepoint left, and the error that says so is the one the caller retries on.
                await UndoAsync(outer).ConfigureAwait(false);
                throw;
            }

            await UndoAsync(outer).ConfigureAwait(false);
            return false;
        }

        var strategy = context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async ct =>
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
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task UndoAsync(IDbContextTransaction outer)
    {
        await outer.RollbackToSavepointAsync(Savepoint, CancellationToken.None).ConfigureAwait(false);
        context.ChangeTracker.Clear();
    }
}
