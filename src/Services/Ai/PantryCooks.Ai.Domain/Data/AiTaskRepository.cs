using Microsoft.EntityFrameworkCore;
using PantryCooks.Ai.Domain.Managers.Metering;
using PantryCooks.Ai.Domain.Managers.Tasks;
using PantryCooks.BuildingBlocks.Persistence;

namespace PantryCooks.Ai.Domain.Data;

/// <summary>The task tables' EF Core queries, and nothing else.</summary>
internal interface IAiTaskRepository
{
    Task<AiTask?> FindAsync(Guid id, CancellationToken cancellationToken);

    void Add(AiTask task);

    void AddCall(AiCallRecord record);

    /// <summary>
    /// Deletes every row the <c>ai</c> schema holds about one account.
    /// </summary>
    /// <remarks>
    /// The one write path that steps around the query filter, and a documented erasure path
    /// (<c>.claude/rules/tenancy.md</c>, "Persistence"): the handler for Identity's deletion acts as the service and
    /// has no account of its own, so the filter would answer nothing and the account's allowance, holds and
    /// provenance would outlive it. Every row read is named by the account being erased, and nothing is read for any
    /// other.
    /// </remarks>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class AiTaskRepository(AiDbContext context) : IAiTaskRepository
{
    public Task<AiTask?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        context.Tasks.FirstOrDefaultAsync(task => task.Id == id, cancellationToken);

    public void Add(AiTask task) => context.Tasks.Add(task);

    public void AddCall(AiCallRecord record) => context.CallRecords.Add(record);

    public async Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        // Tasks first: the call records cascade with them, so the provenance of every call made for this account goes
        // with the work it was made for rather than being deleted separately and possibly half-way.
        var tasks = await context.Tasks.IgnoreQueryFilters()
            .Where(task => task.AccountId == accountId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var calls = await context.CallRecords.IgnoreQueryFilters()
            .Where(record => record.AccountId == accountId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var holds = await context.Holds.IgnoreQueryFilters()
            .Where(hold => hold.AccountId == accountId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var periods = await context.AllowancePeriods.IgnoreQueryFilters()
            .Where(period => period.AccountId == accountId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var allowances = await context.Allowances.IgnoreQueryFilters()
            .Where(allowance => allowance.AccountId == accountId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        context.CallRecords.RemoveRange(calls);
        context.Tasks.RemoveRange(tasks);
        context.Holds.RemoveRange(holds);
        context.AllowancePeriods.RemoveRange(periods);
        context.Allowances.RemoveRange(allowances);

        return calls.Count + tasks.Count + holds.Count + periods.Count + allowances.Count;
    }
}

/// <summary>What a claim attempt found.</summary>
internal enum AiClaimOutcome
{
    /// <summary>The task is this worker's to run, under the lease it just took.</summary>
    Claimed,

    /// <summary>No task of that id exists for this account.</summary>
    NotFound,

    /// <summary>It has already completed or failed, so there is nothing to run.</summary>
    AlreadyFinished,

    /// <summary>Another worker's lease is still live.</summary>
    HeldByAnother,

    /// <summary>It has been claimed and abandoned more often than the bound allows.</summary>
    Abandoned,

    /// <summary>Another worker won the same claim at the same instant.</summary>
    Contended,
}

/// <summary>How many times one task may be claimed before it is called abandoned.</summary>
internal static class AiTaskClaims
{
    /// <summary>
    /// Three. A worker that dies mid-run leaves a lease to lapse, and the task is claimable again; a task that has
    /// died three times is dying for a reason another attempt will not cure, and failing it tells the asking service
    /// rather than leaving a cook waiting
    /// (<see cref="Managers.Output.AiFailureCategory.LeaseAbandoned"/>).
    /// </summary>
    public const int MaxClaims = 3;

    /// <summary>How long a claim's lease runs before the sweep may release its hold.</summary>
    /// <remarks>
    /// Longer than any single provider call plus its correction, and well inside
    /// <see cref="AiQuotaPolicy.MaxHoldDuration"/>. A run that has not finished in it has not finished.
    /// </remarks>
    public static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(10);
}
