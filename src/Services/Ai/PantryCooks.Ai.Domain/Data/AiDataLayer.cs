using Microsoft.EntityFrameworkCore;
using PantryCooks.Ai.Contracts;
using PantryCooks.Ai.Domain.Gateways;
using PantryCooks.Ai.Domain.Managers.Metering;
using PantryCooks.Ai.Domain.Managers.Output;
using PantryCooks.Ai.Domain.Managers.Tasks;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.Ai.Domain.Data;

/// <summary>
/// The AI service's complete persistence operations and the transactions they belong in (RP.3.3).
/// </summary>
/// <remarks>
/// Two of these are the whole point of the service's bookkeeping. <see cref="AdmitAsync"/> writes the hold and the
/// period's new total in one transaction against the period's row version, so two runs cannot both read the same
/// remaining balance and both be admitted. <see cref="FinishAsync"/> writes the task's final state, every call
/// record, the settled hold, the period's charge and the answering event together, so a provider call that was paid
/// for can never be missing from the period, and an asking service is never told about a run that did not commit.
/// </remarks>
internal interface IAiDataLayer
{
    Task<AiAllowancePeriod?> FindPeriodAsync(Guid accountId, DateTimeOffset startsAt, CancellationToken cancellationToken);

    Task<AiAllowance?> FindAllowanceAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>Opens a period with the figures Business froze onto it, or answers the one that already exists.</summary>
    Task<AiAllowancePeriod> OpenPeriodAsync(AiAllowancePeriod period, CancellationToken cancellationToken);

    Task<AiTask?> FindTaskAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Records a task from a command. Answers the row, whether it was new or already there.</summary>
    Task<AiTask> RecordTaskAsync(AiTask task, CancellationToken cancellationToken);

    /// <summary>Takes a lease on a task so exactly one worker runs it.</summary>
    Task<AiClaimOutcome> ClaimAsync(
        Guid taskId, Guid leaseToken, DateTimeOffset now, DateTimeOffset leaseExpiresAt,
        CancellationToken cancellationToken);

    /// <summary>
    /// Takes the hold a run is admitted under, against the period's row version. Nothing is written unless the answer
    /// is <see cref="AiAdmissionOutcome.Admitted"/>.
    /// </summary>
    Task<AiAdmission> AdmitAsync(
        AiHold hold, Guid periodId, decimal allowanceFloor, CancellationToken cancellationToken);

    /// <summary>
    /// Writes everything one finished run leaves behind, in one transaction: the task's final state and provenance,
    /// one row per provider call, the hold settled at what those calls cost, the period charged, and
    /// <c>AiTaskCompleted</c> or <c>AiTaskFailed</c> on the outbox.
    /// </summary>
    Task FinishAsync(AiRunCompletion completion, CancellationToken cancellationToken);

    /// <summary>Releases a lapsed hold and gives the period its reservation back.</summary>
    Task<bool> ReleaseHoldAsync(Guid holdId, AiHoldStatus status, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> AccountsWithStaleHoldsAsync(
        DateTimeOffset asAt, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<AiHold>> StaleHoldsAsync(DateTimeOffset asAt, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes everything the schema holds about one account and publishes the AI service's answer in the same
    /// transaction, so Identity is told only if the erasure committed.
    /// </summary>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

/// <summary>What one finished run writes.</summary>
/// <param name="Task">The task row, already moved to its final state by Business.</param>
/// <param name="Calls">One record per provider attempt, in order.</param>
/// <param name="HoldId">The hold to settle, or null when the run never took one.</param>
/// <param name="Charge">What the calls cost the period, in its unit.</param>
/// <param name="Completed">Whether the asking service is told it finished or that it failed.</param>
/// <param name="FailureReason">The stable code a failure carries.</param>
/// <param name="IsRetryable">Whether the asking service may ask again.</param>
/// <param name="Result">
/// The capability's own result event, enqueued beside the lifecycle's own so a result is published only for a run
/// that committed (RP.3.4). Null where the capability reported none, and ignored on a failure.
/// </param>
internal sealed record AiRunCompletion(
    AiTask Task,
    IReadOnlyList<AiCallRecord> Calls,
    Guid? HoldId,
    decimal Charge,
    bool Completed,
    string? FailureReason,
    bool IsRetryable,
    IIntegrationEvent? Result = null);

internal sealed class AiDataLayer(
    AiDbContext context,
    IAiMeteringRepository metering,
    IAiTaskRepository tasks,
    IOutbox outbox,
    IClock clock) : IAiDataLayer
{
    public Task<AiAllowancePeriod?> FindPeriodAsync(
        Guid accountId, DateTimeOffset startsAt, CancellationToken cancellationToken) =>
        metering.FindPeriodAsync(accountId, startsAt, cancellationToken);

    public Task<AiAllowance?> FindAllowanceAsync(Guid accountId, CancellationToken cancellationToken) =>
        metering.FindAllowanceAsync(accountId, cancellationToken);

    public async Task<AiAllowancePeriod> OpenPeriodAsync(
        AiAllowancePeriod period, CancellationToken cancellationToken)
    {
        metering.AddPeriod(period);

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return period;
        }
        catch (DbUpdateException)
        {
            // Two runs opened the first period of a month at the same instant and the unique index refused the
            // second. The one that exists is the one to use: an account gets one allowance per period, not one per
            // racing worker.
            context.ChangeTracker.Clear();

            var existing = await metering
                .FindPeriodAsync(period.AccountId, period.StartsAt, cancellationToken).ConfigureAwait(false);

            if (existing is null)
            {
                // Not the race, then: something else refused the insert, and swallowing it would leave the run with a
                // period that does not exist.
                throw;
            }

            return existing;
        }
    }

    public Task<AiTask?> FindTaskAsync(Guid id, CancellationToken cancellationToken) =>
        tasks.FindAsync(id, cancellationToken);

    public async Task<AiTask> RecordTaskAsync(AiTask task, CancellationToken cancellationToken)
    {
        var existing = await tasks.FindAsync(task.Id, cancellationToken).ConfigureAwait(false);

        if (existing is not null)
        {
            // A redelivery of a command, or a retry by the asking service. One task, however many times it is asked
            // for: the id is the asker's and naming it twice does not buy a second provider call.
            return existing;
        }

        tasks.Add(task);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return task;
    }

    public async Task<AiClaimOutcome> ClaimAsync(
        Guid taskId,
        Guid leaseToken,
        DateTimeOffset now,
        DateTimeOffset leaseExpiresAt,
        CancellationToken cancellationToken)
    {
        var task = await tasks.FindAsync(taskId, cancellationToken).ConfigureAwait(false);

        if (task is null)
        {
            return AiClaimOutcome.NotFound;
        }

        if (task.Status is AiTaskStatus.Completed or AiTaskStatus.Failed)
        {
            return AiClaimOutcome.AlreadyFinished;
        }

        if (task.Status is AiTaskStatus.Running && task.LeaseExpiresAt > now)
        {
            return AiClaimOutcome.HeldByAnother;
        }

        if (task.ClaimCount >= AiTaskClaims.MaxClaims)
        {
            return AiClaimOutcome.Abandoned;
        }

        task.Status = AiTaskStatus.Running;
        task.LeaseToken = leaseToken;
        task.LeaseExpiresAt = leaseExpiresAt;
        task.ClaimCount++;
        task.StartedAt ??= now;
        task.Version++;

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return AiClaimOutcome.Claimed;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another worker took the same task in the same instant. The row version is what stops both running it.
            context.ChangeTracker.Clear();
            return AiClaimOutcome.Contended;
        }
    }

    public async Task<AiAdmission> AdmitAsync(
        AiHold hold, Guid periodId, decimal allowanceFloor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hold);

        var taken = await metering.FindHoldForTaskAsync(hold.TaskId, cancellationToken).ConfigureAwait(false);

        if (taken is not null)
        {
            // A replayed admission finds the hold it already took. The database's unique index on the task is what
            // makes this true rather than hopeful: a second hold for one task cannot exist.
            var held = await metering.FindPeriodByIdAsync(taken.PeriodId, cancellationToken).ConfigureAwait(false);

            return new AiAdmission(
                taken.Status is AiHoldStatus.Held ? AiAdmissionOutcome.Admitted : AiAdmissionOutcome.AllowanceSpent,
                taken.Id,
                held?.Unit ?? AiQuotaUnit.Credits,
                taken.Estimate,
                held?.Remaining ?? 0m,
                held?.EndsAt);
        }

        var current = await metering.FindPeriodByIdAsync(periodId, cancellationToken).ConfigureAwait(false);

        if (current is null)
        {
            // Business opens the period before admitting, so this is a period that went away underneath the run.
            return new AiAdmission(AiAdmissionOutcome.Contended, null, AiQuotaUnit.Credits, hold.Estimate, 0m, null);
        }

        if (current.Remaining - hold.Estimate < allowanceFloor)
        {
            return new AiAdmission(
                AiAdmissionOutcome.AllowanceSpent, null, current.Unit, hold.Estimate, current.Remaining,
                current.EndsAt);
        }

        hold.PeriodId = current.Id;
        hold.Version = 1;
        current.Held += hold.Estimate;

        // Incremented by hand, as every concurrency token in this repository is: two runs reserving for one account
        // must not both read the same remaining balance and both be admitted, and the loser's SaveChanges is what
        // notices.
        current.Version++;
        metering.AddHold(hold);

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return new AiAdmission(
                AiAdmissionOutcome.Admitted, hold.Id, current.Unit, hold.Estimate, current.Remaining, current.EndsAt);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another run reserved against this period first. Business re-reads and tries again, up to
            // AiQuotaPolicy.ContendedWriteAttempts times.
            context.ChangeTracker.Clear();
            return new AiAdmission(
                AiAdmissionOutcome.Contended, null, current.Unit, hold.Estimate, 0m, current.EndsAt);
        }
        catch (DbUpdateException)
        {
            // The unique index on the task refused a second hold: a concurrent delivery of the same command admitted
            // first. Not a refusal of the request — the run the other delivery started is the one that counts.
            context.ChangeTracker.Clear();
            return new AiAdmission(
                AiAdmissionOutcome.Contended, null, current.Unit, hold.Estimate, 0m, current.EndsAt);
        }
    }

    public async Task FinishAsync(AiRunCompletion completion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(completion);

        await InTransactionAsync(async ct =>
        {
            foreach (var call in completion.Calls)
            {
                tasks.AddCall(call);
            }

            if (completion.HoldId is { } holdId
                && await metering.FindHoldAsync(holdId, ct).ConfigureAwait(false) is
                    { Status: AiHoldStatus.Held or AiHoldStatus.Expired } hold)
            {
                var period = await metering.FindPeriodByIdAsync(hold.PeriodId, ct).ConfigureAwait(false);

                // Whether the hold was still standing decides what goes back, never whether the account is charged.
                // A run that outlived its own lease has had its reservation released by the sweep already, and
                // settling only a standing hold dropped the charge for every call that run made — the account spent a
                // provider's money and its allowance recorded nothing (found by the architecture review).
                var standing = hold.Status is AiHoldStatus.Held;

                hold.Status = AiHoldStatus.Settled;
                hold.Settled = completion.Charge;
                hold.ResolvedAt = clock.UtcNow;
                hold.Version++;

                if (period is not null)
                {
                    if (standing)
                    {
                        // The reservation goes back. Only once: a swept hold gave it back when it was swept, and
                        // taking it off twice would credit the account for allowance it never reserved.
                        period.Held = Math.Max(0m, period.Held - hold.Estimate);
                    }

                    period.Spent += completion.Charge;
                    period.Version++;
                }
            }

            // The answering event, in the run's own transaction, so an asking service is told only about a run that
            // committed (.claude/rules/messaging.md, "Publishing").
            if (completion.Completed)
            {
                outbox.Enqueue(new AiTaskCompletedV1(
                    completion.Task.Id,
                    completion.Task.Kind,
                    completion.Task.AccountId.ToString(),
                    clock.UtcNow));

                // And the capability's own result, which says what the work found where the lifecycle event says only
                // that it finished (RP.3.4, answering what PC-270 left open). In this transaction, so an asking
                // service never reads a result for a run the database rolled back.
                if (completion.Result is { } result)
                {
                    outbox.Enqueue(result);
                }
            }
            else
            {
                outbox.Enqueue(new AiTaskFailedV1(
                    completion.Task.Id,
                    completion.Task.Kind,
                    completion.Task.AccountId.ToString(),
                    completion.FailureReason ?? AiOutputReason.EmptyPayload,
                    completion.IsRetryable,
                    clock.UtcNow));
            }

            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> ReleaseHoldAsync(
        Guid holdId, AiHoldStatus status, CancellationToken cancellationToken)
    {
        var hold = await metering.FindHoldAsync(holdId, cancellationToken).ConfigureAwait(false);

        if (hold is not { Status: AiHoldStatus.Held })
        {
            return false;
        }

        var period = await metering.FindPeriodByIdAsync(hold.PeriodId, cancellationToken).ConfigureAwait(false);

        hold.Status = status;
        hold.Settled = 0m;
        hold.ResolvedAt = clock.UtcNow;
        hold.Version++;

        if (period is not null)
        {
            period.Held = Math.Max(0m, period.Held - hold.Estimate);
            period.Version++;
        }

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // The period moved under the sweep. The next pass picks the hold up again; a hold is never lost, only
            // released later.
            context.ChangeTracker.Clear();
            return false;
        }
    }

    public Task<IReadOnlyList<Guid>> AccountsWithStaleHoldsAsync(
        DateTimeOffset asAt, int take, CancellationToken cancellationToken) =>
        metering.AccountsWithStaleHoldsAsync(asAt, take, cancellationToken);

    public Task<IReadOnlyList<AiHold>> StaleHoldsAsync(
        DateTimeOffset asAt, int take, CancellationToken cancellationToken) =>
        metering.StaleHoldsAsync(asAt, take, cancellationToken);

    public async Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var erased = 0;

        await InTransactionAsync(async ct =>
        {
            erased = await tasks.EraseAccountAsync(accountId, ct).ConfigureAwait(false);

            await AdminAuditDataErasure.EraseAccountAsync(context, accountId, ct).ConfigureAwait(false);
            await TransportDataErasure.EraseAccountAsync(context, accountId.ToString(), ct).ConfigureAwait(false);

            // The AI service records anonymous counts only, having never declared ErasesAnalyticsAccounts (PC-82), so
            // there is nothing of the account's in its funnel. Called all the same: the day it does declare it, this
            // is already here.
            await AnalyticsDataErasure.EraseAccountAsync(context, accountId, ct).ConfigureAwait(false);

            outbox.Enqueue(new AccountDataErasedV1(accountId.ToString(), clock.UtcNow));
            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return erased;
    }

    /// <summary>
    /// Runs <paramref name="work"/> in one transaction, rolling back and clearing what it tracked when it answers
    /// false.
    /// </summary>
    /// <remarks>
    /// A consumer host has already opened one when it runs a handler, and the handler's inbox row belongs in it, so
    /// the work joins that transaction rather than starting a second — which is what makes a run's own writes and the
    /// inbox row that says it was handled commit together.
    /// </remarks>
    private Task<bool> InTransactionAsync(
        Func<CancellationToken, Task<bool>> work, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is not null)
        {
            return work(cancellationToken);
        }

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
