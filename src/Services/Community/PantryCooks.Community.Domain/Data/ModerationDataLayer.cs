using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Managers.Moderation;
using AiContracts = PantryCooks.Ai.Contracts;

namespace PantryCooks.Community.Domain.Data;

/// <summary>
/// The queue's complete persistence operations, and the transactions they belong in (RP.3.2). A decision writes three
/// things at once — the item's state, its row in the history, and <c>Community.ModerationDecided.v1</c> in the outbox
/// — plus the admin audit row, so the record, the message and the change can never disagree.
/// </summary>
internal interface IModerationDataLayer
{
    Task<ModerationItem?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<(IReadOnlyList<ModerationItem> Items, int WaitingCount)> ListAsync(
        ModerationQuery query, CancellationToken cancellationToken);

    /// <summary>What this account submitted, newest in the queue first; one more than asked for (RP.3.5).</summary>
    Task<IReadOnlyList<ModerationItem>> ListForAuthorAsync(
        Guid accountId, string? subjectService, Guid? subjectId, (DateTimeOffset QueuedAt, Guid Id)? after, int take,
        CancellationToken cancellationToken);

    /// <summary>
    /// Puts one submission in the queue and, where this deployment scores, asks the AI service to read it — the
    /// command on <c>ai-requests</c> written to Community's outbox in the item's own transaction, so a score is
    /// never asked for about a row that was rolled back (AI-07, RP.3.4).
    /// </summary>
    Task<IntakeOutcome> QueueAsync(ModerationIntake intake, CancellationToken cancellationToken);

    /// <summary>
    /// Writes what a model found onto the item it was asked about. No event: a score is nobody else's business, and
    /// it changes nothing about the item.
    /// </summary>
    Task<ScoreWrite> ScoreAsync(ModerationScoreUpdate update, CancellationToken cancellationToken);

    /// <summary>Records that the AI service could not answer about <paramref name="taskId"/>.</summary>
    Task<ScoreWrite> ScoreUnavailableAsync(Guid taskId, string reason, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the decision Business decided, with the admin audit row and the event, in one transaction. Nothing of
    /// the three is written unless the answer is <see cref="DecisionWrite.Written"/>.
    /// </summary>
    Task<DecisionWrite> DecideAsync(
        Guid id, int version, string decision, string? reason, Guid? moderatorAccountId, AdminAuditEntryDraft audit,
        CancellationToken cancellationToken);

    /// <summary>
    /// Clears the account from the queue and from Community's transport rows, and publishes Community's answer in the
    /// same transaction, so Identity is told only if the erasure committed.
    /// </summary>
    /// <returns>How many rows lost the account.</returns>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class ModerationDataLayer(
    CommunityDbContext context,
    IModerationRepository items,
    IAdminAuditLog audit,
    IOutbox outbox,
    IOptions<CommunityModerationOptions> moderation,
    IClock clock) : IModerationDataLayer
{
    public Task<ModerationItem?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        items.FindAsync(id, cancellationToken);

    public async Task<IReadOnlyList<ModerationItem>> ListForAuthorAsync(
        Guid accountId, string? subjectService, Guid? subjectId, (DateTimeOffset QueuedAt, Guid Id)? after, int take,
        CancellationToken cancellationToken) =>
        await items.ListForAuthorAsync(accountId, subjectService, subjectId, after, take, cancellationToken)
            .ConfigureAwait(false);

    public async Task<(IReadOnlyList<ModerationItem> Items, int WaitingCount)> ListAsync(
        ModerationQuery query, CancellationToken cancellationToken)
    {
        var page = await items.ListAsync(query, cancellationToken).ConfigureAwait(false);
        var waiting = await items.WaitingCountAsync(cancellationToken).ConfigureAwait(false);
        return (page, waiting);
    }

    public async Task<IntakeOutcome> QueueAsync(ModerationIntake intake, CancellationToken cancellationToken)
    {
        // The account the scoring is metered against, which is the platform's and never the author's: a cook's own
        // allowance does not pay for the platform to moderate them (RP.3.4). A deployment that scores nothing, or
        // whose configured account is empty, asks for nothing at all.
        var scoringAccount = moderation.Value.ScoringEnabled
            ? ModerationScoringAccount.Resolve(moderation.Value)
            : null;

        // Version 7, so the AI service's task rows are made in time order, as it expects of an asker's id.
        var taskId = scoringAccount is null ? (Guid?)null : Guid.CreateVersion7(clock.UtcNow);

        var written = await items
            .QueueAsync(intake, taskId, clock.UtcNow, cancellationToken)
            .ConfigureAwait(false);

        if (written.Scoring is { } scoring && scoringAccount is { } account)
        {
            // In the item's own transaction. A consumer host has one open and writes its inbox row in it, so the
            // item, the score row waiting for an answer and the command asking for it commit together or not at all
            // (.claude/rules/messaging.md, "Publishing"): a command written outside it could ask about a row that
            // never existed, and an item written without it would wait for an answer nobody was ever asked for.
            outbox.Enqueue(new AiContracts.RunAiTaskV1(
                scoring.TaskId,
                AiContracts.AiTaskKinds.ModerationScore,
                account.ToString(),
                scoring.ItemId,
                clock.UtcNow));

            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return written.Outcome;
    }

    public Task<ScoreWrite> ScoreAsync(ModerationScoreUpdate update, CancellationToken cancellationToken) =>
        items.ScoreAsync(update, cancellationToken);

    public Task<ScoreWrite> ScoreUnavailableAsync(Guid taskId, string reason, CancellationToken cancellationToken) =>
        items.ScoreUnavailableAsync(taskId, reason, cancellationToken);

    public async Task<DecisionWrite> DecideAsync(
        Guid id, int version, string decision, string? reason, Guid? moderatorAccountId, AdminAuditEntryDraft recorded,
        CancellationToken cancellationToken)
    {
        var outcome = DecisionWrite.Unknown;

        await InTransactionAsync(async ct =>
        {
            // Recorded immediately before the write and inside its transaction, as IOutbox.Enqueue is (RP.3.1,
            // AD-09): a decision that is refused below rolls the row back with itself, so a refused decision records
            // nothing.
            audit.Record(recorded);

            var item = await items.FindAsync(id, ct).ConfigureAwait(false);
            outcome = await items.DecideAsync(
                id, version, decision, reason, moderatorAccountId, clock.UtcNow, ct).ConfigureAwait(false);

            if (outcome != DecisionWrite.Written || item is null)
            {
                return false;
            }

            // The one message that moves user-generated content into or out of the public. Written here, in the
            // decision's own transaction, so the owning service is told only about a decision that committed.
            outbox.Enqueue(new ModerationDecidedV1(
                item.Id,
                item.Kind,
                item.SubjectService,
                item.SubjectId,
                item.SubjectVersion,
                decision,
                clock.UtcNow));

            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return outcome;
    }

    public async Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var cleared = 0;

        await InTransactionAsync(async ct =>
        {
            cleared = await items.EraseAccountAsync(accountId, ct).ConfigureAwait(false);

            await AdminAuditDataErasure.EraseAccountAsync(context, accountId, ct).ConfigureAwait(false);
            await TransportDataErasure.EraseAccountAsync(context, accountId.ToString(), ct).ConfigureAwait(false);

            // Community records anonymous counts only, having never declared ErasesAnalyticsAccounts (PC-82), so
            // there is nothing of the account's in its funnel. Called all the same: the day it does declare it, this
            // is already here.
            await AnalyticsDataErasure.EraseAccountAsync(context, accountId, ct).ConfigureAwait(false);

            outbox.Enqueue(new AccountDataErasedV1(accountId.ToString(), clock.UtcNow));
            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return cleared;
    }

    /// <summary>
    /// Runs <paramref name="work"/> in one transaction, rolling back and clearing what it tracked when it answers
    /// false — which is what makes a refused write record nothing and publish nothing.
    /// </summary>
    /// <remarks>
    /// A consumer host has already opened one when it runs a handler, and the handler's inbox row belongs in it, so
    /// the work joins that transaction rather than starting a second.
    /// </remarks>
    private Task<bool> InTransactionAsync(Func<CancellationToken, Task<bool>> work, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is not null)
        {
            // Already inside one — a consumer host's, which also writes the inbox row in it. The tracker cannot be
            // cleared and the transaction cannot be rolled back here, both of which belong to whoever opened it, so a
            // refused write takes back only what this call added: the audit row it recorded before trying
            // (RP.3.2, PC-266). Without this, a transition the repository refuses would still be recorded by the
            // handler's own SaveChanges.
            return WithoutRecordingARefusalAsync(work, cancellationToken);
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

        audit.Forget();
        return false;
    }

}
