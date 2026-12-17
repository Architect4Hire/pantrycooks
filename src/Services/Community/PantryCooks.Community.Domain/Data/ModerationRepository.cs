using Microsoft.EntityFrameworkCore;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Reports;

namespace PantryCooks.Community.Domain.Data;

/// <summary>The queue's EF Core queries and writes, and nothing else (<c>.claude/rules/backend.md</c>).</summary>
internal interface IModerationRepository
{
    /// <summary>One item with every decision ever taken on it, untracked, or null when there is none.</summary>
    Task<ModerationItem?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>One page of the queue in <paramref name="query"/>'s order: oldest first, by when it was queued.</summary>
    Task<List<ModerationItem>> ListAsync(ModerationQuery query, CancellationToken cancellationToken);

    /// <summary>How many items are waiting for a moderator, whatever a page shows.</summary>
    Task<int> WaitingCountAsync(CancellationToken cancellationToken);

    /// <summary>
    /// What this account submitted, newest in the queue first and then by id, after <paramref name="after"/>; one
    /// more than asked for, with every decision ever taken on each (CM-01, RP.3.5). Only this account's: the author
    /// key is the filter, and a subject it did not submit is simply not among the rows.
    /// </summary>
    Task<List<ModerationItem>> ListForAuthorAsync(
        Guid accountId, string? subjectService, Guid? subjectId, (DateTimeOffset QueuedAt, Guid Id)? after, int take,
        CancellationToken cancellationToken);

    /// <summary>
    /// Puts <paramref name="intake"/> in the queue: a new item, or an existing one that changes were asked for coming
    /// back. Nothing is written for an item already waiting or already judged.
    /// </summary>
    /// <param name="intake">The submission, as its own service's event described it.</param>
    /// <param name="scoringTaskId">
    /// The task id to ask the AI service for a score under, or null where this deployment scores nothing. Chosen
    /// above rather than here, because the asking service chooses a task's id (<c>Ai.RunAiTask</c>).
    /// </param>
    /// <param name="now">The instant it entered the queue.</param>
    /// <param name="cancellationToken">The token.</param>
    Task<ModerationIntakeWrite> QueueAsync(
        ModerationIntake intake, Guid? scoringTaskId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Takes out of the queue the item waiting on an earlier reading of one of Community's own things — a review's
    /// words (CM-03, RP.3.7) or a check-in's content (CM-04, RP.3.8) — so one thing is never two rows a moderator has
    /// to judge. Answers whether there was one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Only an item still <c>pending</c>, and only for one of Community's own kinds: a decided item is the record of a
    /// decision and is never removed (PC-256). A pending item has no decisions by definition, so nothing of what
    /// moderation did is lost — what goes is a question about content that no longer exists, which a moderator would
    /// otherwise answer to no effect.
    /// </para>
    /// <para>
    /// Its score row goes with it, which the database does.
    /// </para>
    /// </remarks>
    /// <param name="kind">One of <c>ModerationKinds</c>: the kind of Community's own thing.</param>
    /// <param name="subjectId">Community's id for it.</param>
    /// <param name="cancellationToken">The token.</param>
    Task<bool> WithdrawPendingAsync(string kind, Guid subjectId, CancellationToken cancellationToken);

    /// <summary>
    /// Puts the thing a member reported back in front of a moderator, and counts the report on it (CM-13, RP.3.10).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A report is not an item of its own (PC-357): what it does is reopen the thing's own item — the review's, the
    /// check-in's, the profile's — so the decision keeps the meaning it has everywhere else and the apply path that
    /// takes the thing down is the one already written for it.
    /// </para>
    /// <para>
    /// An item still waiting keeps its place in the queue: a report must not push the oldest submissions behind it,
    /// which is the same reason a score never reorders the queue on its own (PC-298). One already refused or sent
    /// back is counted and left: the decision that refused it, or asked its author for changes, took down whatever
    /// reading it was about (PC-358, PC-362), so nothing of it is public and there is nothing to take down. Only one
    /// a moderator <em>passed</em> is reopened.
    /// </para>
    /// <para>
    /// The score is left exactly as it is, unlike a resubmission's (which resets it): the words have not changed, so
    /// a model asked again would read the same title and answer the same thing on the platform's allowance.
    /// </para>
    /// </remarks>
    /// <param name="kind">One of <c>ModerationKinds</c>: the thing's own kind, never <c>report</c>.</param>
    /// <param name="subjectId">Community's id for it.</param>
    /// <param name="version">The reading reported: the one the public reads, or the one waiting.</param>
    /// <param name="now">When the report arrived.</param>
    /// <param name="cancellationToken">The token.</param>
    Task<ReportRequeue> RequeueForReportAsync(
        string kind, Guid subjectId, int version, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Writes what a model found onto the item it was asked about (AI-07, RP.3.4). It changes no item's state.
    /// </summary>
    Task<ScoreWrite> ScoreAsync(ModerationScoreUpdate update, CancellationToken cancellationToken);

    /// <summary>
    /// Records that the AI service could not answer, so the moderator is told rather than shown an absence that
    /// reads like a clean score.
    /// </summary>
    Task<ScoreWrite> ScoreUnavailableAsync(Guid taskId, string reason, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the decision Business decided, from the version the moderator read: the item's state and the row in its
    /// history. Nothing is written unless the answer is <see cref="DecisionWrite.Written"/>.
    /// </summary>
    Task<DecisionWrite> DecideAsync(
        Guid id, int version, string decision, string? reason, Guid? moderatorAccountId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Clears <paramref name="accountId"/> from everything it wrote and everything it decided, keeping every row
    /// (<c>AccountErasure.Anonymize</c>). Answers how many rows lost the account.
    /// </summary>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class ModerationRepository(CommunityDbContext context) : IModerationRepository
{
    public Task<ModerationItem?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        context.ModerationItems
            .AsNoTracking()
            .Include(item => item.Decisions)
            .Include(item => item.Score!.Flags)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

    public Task<List<ModerationItem>> ListAsync(ModerationQuery query, CancellationToken cancellationToken)
    {
        IQueryable<ModerationItem> rows = context.ModerationItems.AsNoTracking().Include(item => item.Score!.Flags);

        if (query.State is { } state)
        {
            rows = rows.Where(item => item.State == state);
        }

        if (query.Kind is { } kind)
        {
            rows = rows.Where(item => item.Kind == kind);
        }

        return query.Sort == ModerationQueueSorts.Risk
            ? ByRisk(rows, query, cancellationToken)
            : ByQueuedAt(rows, query, cancellationToken);
    }

    /// <summary>Oldest first: the queue's own order, and the one its index covers.</summary>
    private static Task<List<ModerationItem>> ByQueuedAt(
        IQueryable<ModerationItem> rows, ModerationQuery query, CancellationToken cancellationToken)
    {
        if (query.After is { } after)
        {
            // Seek by the same pair the order is on, so a row added while the moderator reads cannot repeat one.
            rows = rows.Where(item =>
                item.QueuedAt > after.QueuedAt || (item.QueuedAt == after.QueuedAt && item.Id.CompareTo(after.Id) > 0));
        }

        return rows
            .OrderBy(item => item.QueuedAt)
            .ThenBy(item => item.Id)
            .Take(query.Take)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Riskiest first, then oldest, with every unscored item after every scored one.
    /// </summary>
    /// <remarks>
    /// An unscored row orders as <see cref="ModerationQueueCursor.Unscored"/> rather than as a second pass over
    /// nulls, so one comparison decides the whole order and the cursor's seek is the same expression as the sort.
    /// The seek crosses to the score row, which the queue's index does not cover — an acceptable join at a queue's
    /// size, and the first thing to denormalise if a deployment's queue ever outgrows it.
    /// </remarks>
    private static Task<List<ModerationItem>> ByRisk(
        IQueryable<ModerationItem> rows, ModerationQuery query, CancellationToken cancellationToken)
    {
        if (query.After is { Risk: { } risk } after)
        {
            rows = rows.Where(item =>
                (item.Score == null ? ModerationQueueCursor.Unscored : item.Score.RiskScore ?? ModerationQueueCursor.Unscored) < risk
                || ((item.Score == null ? ModerationQueueCursor.Unscored : item.Score.RiskScore ?? ModerationQueueCursor.Unscored) == risk
                    && (item.QueuedAt > after.QueuedAt
                        || (item.QueuedAt == after.QueuedAt && item.Id.CompareTo(after.Id) > 0))));
        }

        return rows
            .OrderByDescending(item =>
                item.Score == null ? ModerationQueueCursor.Unscored : item.Score.RiskScore ?? ModerationQueueCursor.Unscored)
            .ThenBy(item => item.QueuedAt)
            .ThenBy(item => item.Id)
            .Take(query.Take)
            .ToListAsync(cancellationToken);
    }

    public Task<List<ModerationItem>> ListForAuthorAsync(
        Guid accountId, string? subjectService, Guid? subjectId, (DateTimeOffset QueuedAt, Guid Id)? after, int take,
        CancellationToken cancellationToken)
    {
        var rows = context.ModerationItems.AsNoTracking()
            .Include(item => item.Decisions)

            // The author key, never a subject the caller named on its own: an account reads what it submitted and
            // nothing else, whatever ids a request carries (`.claude/rules/tenancy.md`, "Resolution"). The score is
            // deliberately not included — what a model read is a moderator's advice, not the author's report (PC-305).
            .Where(item => item.AuthorAccountId == accountId);

        if (subjectService is { } service)
        {
            rows = rows.Where(item => item.SubjectService == service);
        }

        if (subjectId is { } subject)
        {
            rows = rows.Where(item => item.SubjectId == subject);
        }

        if (after is { } cursor)
        {
            // Newest first, with the id breaking a tie, so a resubmission while the author reads cannot repeat a row.
            rows = rows.Where(item =>
                item.QueuedAt < cursor.QueuedAt
                || (item.QueuedAt == cursor.QueuedAt && item.Id.CompareTo(cursor.Id) > 0));
        }

        return rows
            .OrderByDescending(item => item.QueuedAt)
            .ThenBy(item => item.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public Task<int> WaitingCountAsync(CancellationToken cancellationToken) =>
        context.ModerationItems.CountAsync(item => item.State == ModerationStates.Pending, cancellationToken);

    public async Task<ReportRequeue> RequeueForReportAsync(
        string kind, Guid subjectId, int version, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var item = await context.ModerationItems
            .SingleOrDefaultAsync(
                row => row.SubjectService == ModerationSubjectServices.Community
                    && row.Kind == kind
                    && row.SubjectId == subjectId
                    && row.SubjectVersion == version,
                cancellationToken)
            .ConfigureAwait(false);

        if (item is null)
        {
            return ReportRequeue.NoItem;
        }

        item.ReportCount++;
        item.Version++;

        if (item.State != ModerationStates.Approved)
        {
            // Waiting, refused or sent back. Counted, and left exactly where it is: a waiting item keeps its place in
            // the oldest-first queue, and a refused one has nothing public left — the decision that refused it took
            // down whatever reading it was about (PC-358, PC-362), so there is nothing a second look could remove.
            return ReportRequeue.Counted;
        }

        // Passed, and reported. It waits again, and the decision in force is cleared so the queue's one state column
        // cannot say both; every decision ever taken on it stays in its history (PC-256).
        item.State = ModerationStates.Pending;
        item.Decision = null;
        item.Reason = null;
        item.DecidedByAccountId = null;
        item.DecidedAt = null;
        item.QueuedAt = now;

        return ReportRequeue.Requeued;
    }

    public async Task<ModerationIntakeWrite> QueueAsync(
        ModerationIntake intake, Guid? scoringTaskId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var normalized = ModerationTitles.Normalize(intake.Title);

        var existing = await context.ModerationItems
            .Include(item => item.Score!.Flags)
            .SingleOrDefaultAsync(
                item => item.SubjectService == intake.SubjectService
                    && item.SubjectId == intake.SubjectId
                    && item.SubjectVersion == intake.SubjectVersion,
                cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
        {
            if (existing.State == ModerationStates.Pending)
            {
                return new ModerationIntakeWrite(IntakeOutcome.AlreadyQueued, null);
            }

            if (existing.State != ModerationStates.ChangesRequested)
            {
                // Approved or refused: this version has been judged, and a producer saying so again changes nothing.
                return new ModerationIntakeWrite(IntakeOutcome.AlreadyDecided, null);
            }

            // The author sent it back. The decision in force is cleared — it is waiting again — and its row in the
            // history stays, so what was asked for is still readable beside what happens next.
            existing.State = ModerationStates.Pending;
            existing.Decision = null;
            existing.Reason = null;
            existing.DecidedByAccountId = null;
            existing.DecidedAt = null;
            existing.Title = intake.Title;
            existing.NormalizedTitle = normalized;
            existing.QueuedAt = now;
            existing.Version++;

            // The title may have changed with the author's fix, so both findings are made again from scratch: a
            // stale duplicate match or a stale score read as facts about words nobody submitted.
            existing.DuplicateOfItemId = await DuplicateOfAsync(
                existing.Id, normalized, intake.AuthorAccountId, cancellationToken).ConfigureAwait(false);

            ResetScore(existing, scoringTaskId, now);

            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return new ModerationIntakeWrite(IntakeOutcome.Requeued, ScoreRequestOf(existing));
        }

        var item = new ModerationItem
        {
            Id = Guid.CreateVersion7(now),
            Kind = intake.Kind,
            SubjectService = intake.SubjectService,
            SubjectId = intake.SubjectId,
            SubjectVersion = intake.SubjectVersion,
            AuthorAccountId = intake.AuthorAccountId,
            Title = intake.Title,
            NormalizedTitle = normalized,
            SubmittedAt = intake.SubmittedAt,
            QueuedAt = now,
            State = ModerationStates.Pending,
            Version = 1,
        };

        item.DuplicateOfItemId = await DuplicateOfAsync(
            item.Id, normalized, intake.AuthorAccountId, cancellationToken).ConfigureAwait(false);

        ResetScore(item, scoringTaskId, now);

        context.ModerationItems.Add(item);

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new ModerationIntakeWrite(IntakeOutcome.Queued, ScoreRequestOf(item));
    }

    /// <summary>What the data layer needs to ask for a score, or null where this deployment asks for none.</summary>
    private static ModerationScoreRequest? ScoreRequestOf(ModerationItem item) =>
        item.Score?.TaskId is { } taskId ? new ModerationScoreRequest(taskId, item.Id, item.Kind) : null;

    /// <summary>
    /// An earlier item with the same reduced title from a different author, or null.
    /// </summary>
    /// <remarks>
    /// <para>
    /// From <em>another</em> author on purpose. One cook submitting two versions of their own soda bread is a cook
    /// working, and flagging it would train a moderator to ignore the flag.
    /// </para>
    /// <para>
    /// An empty reduction — a title that was punctuation or emoji — matches nothing. Those titles are not duplicates
    /// of one another; they are producers that sent nothing worth comparing.
    /// </para>
    /// </remarks>
    private async Task<Guid?> DuplicateOfAsync(
        Guid itemId, string normalizedTitle, Guid? authorAccountId, CancellationToken cancellationToken)
    {
        if (normalizedTitle.Length == 0)
        {
            return null;
        }

        var match = await context.ModerationItems
            .AsNoTracking()
            .Where(other => other.Id != itemId
                && other.NormalizedTitle == normalizedTitle
                && (authorAccountId == null || other.AuthorAccountId != authorAccountId))
            .OrderBy(other => other.QueuedAt)
            .ThenBy(other => other.Id)
            .Select(other => (Guid?)other.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return match;
    }

    /// <summary>
    /// Puts the item's score row back to waiting, or to "never asked for" where this deployment scores nothing.
    /// </summary>
    /// <remarks>
    /// A new task id each time it is queued, so an answer to the previous ask arriving late is recognisably about a
    /// reading of words that have since changed, and is ignored rather than written over the new one.
    /// </remarks>
    private static void ResetScore(ModerationItem item, Guid? scoringTaskId, DateTimeOffset now)
    {
        var score = item.Score ??= new ModerationScore { ItemId = item.Id, State = ModerationScoreStates.NotRequested };

        score.Flags.Clear();
        score.Spam = null;
        score.Toxicity = null;
        score.RiskScore = null;
        score.Note = null;
        score.FailureReason = null;
        score.ModelName = null;
        score.PromptTemplateId = null;
        score.PromptTemplateVersion = null;
        score.ScoredAt = null;
        score.Version++;

        if (scoringTaskId is { } taskId)
        {
            score.State = ModerationScoreStates.Pending;
            score.TaskId = taskId;
            score.RequestedAt = now;
        }
        else
        {
            score.State = ModerationScoreStates.NotRequested;
            score.TaskId = null;
            score.RequestedAt = null;
        }
    }

    public async Task<bool> WithdrawPendingAsync(
        string kind, Guid subjectId, CancellationToken cancellationToken)
    {
        var waiting = await context.ModerationItems
            .Where(item => item.SubjectService == ModerationSubjectServices.Community
                && item.Kind == kind
                && item.SubjectId == subjectId
                && item.State == ModerationStates.Pending)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (waiting.Count == 0)
        {
            return false;
        }

        context.ModerationItems.RemoveRange(waiting);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<ScoreWrite> ScoreAsync(
        ModerationScoreUpdate update, CancellationToken cancellationToken)
    {
        var score = await context.ModerationScores
            .Include(row => row.Flags)
            .SingleOrDefaultAsync(row => row.ItemId == update.ItemId, cancellationToken)
            .ConfigureAwait(false);

        if (score is null)
        {
            return ScoreWrite.Unknown;
        }

        if (score.TaskId != update.TaskId)
        {
            // The item was queued again since this was asked for. An older reading of older words must not overwrite
            // the newer one, and the newer answer is still coming.
            return ScoreWrite.Superseded;
        }

        score.State = ModerationScoreStates.Scored;
        score.Spam = update.Spam;
        score.Toxicity = update.Toxicity;
        score.RiskScore = Math.Max(update.Spam, update.Toxicity);
        score.Note = update.Note;
        score.FailureReason = null;
        score.ModelName = update.ModelName;
        score.PromptTemplateId = update.PromptTemplateId;
        score.PromptTemplateVersion = update.PromptTemplateVersion;
        score.ScoredAt = update.ScoredAt;
        score.Version++;

        score.Flags.Clear();
        foreach (var flag in update.Flags.Distinct(StringComparer.Ordinal))
        {
            score.Flags.Add(new ModerationScoreFlagRow { ItemId = score.ItemId, Flag = flag });
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ScoreWrite.Written;
    }

    public async Task<ScoreWrite> ScoreUnavailableAsync(
        Guid taskId, string reason, CancellationToken cancellationToken)
    {
        var score = await context.ModerationScores
            .SingleOrDefaultAsync(row => row.TaskId == taskId, cancellationToken)
            .ConfigureAwait(false);

        if (score is null)
        {
            // A failure about a task this service never asked for, or asked for and has since replaced. Nothing to
            // say about it, and nothing to retry.
            return ScoreWrite.Unknown;
        }

        if (score.State != ModerationScoreStates.Pending)
        {
            return ScoreWrite.Superseded;
        }

        score.State = ModerationScoreStates.Unavailable;
        score.FailureReason = reason;
        score.Version++;

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ScoreWrite.Written;
    }

    public async Task<DecisionWrite> DecideAsync(
        Guid id, int version, string decision, string? reason, Guid? moderatorAccountId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var item = await context.ModerationItems
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken).ConfigureAwait(false);

        if (item is null)
        {
            return DecisionWrite.Unknown;
        }

        if (item.Version != version)
        {
            return DecisionWrite.Stale;
        }

        if (item.State != ModerationStates.Pending)
        {
            return DecisionWrite.AlreadyDecided;
        }

        item.State = ModerationStates.For(decision);
        item.Decision = decision;
        item.Reason = reason;
        item.DecidedByAccountId = moderatorAccountId;
        item.DecidedAt = now;
        item.Version++;

        context.ModerationDecisions.Add(new ModerationDecisionRow
        {
            Id = Guid.CreateVersion7(now),
            ItemId = item.Id,
            Decision = decision,
            Reason = reason,
            DecidedByAccountId = moderatorAccountId,
            DecidedAt = now,
        });

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return DecisionWrite.Written;
    }

    public async Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        // The rows stay and lose whom they name: what moderation did outlives the people in it.
        var authored = await context.ModerationItems
            .Where(item => item.AuthorAccountId == accountId)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.AuthorAccountId, (Guid?)null), cancellationToken)
            .ConfigureAwait(false);

        var decided = await context.ModerationItems
            .Where(item => item.DecidedByAccountId == accountId)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.DecidedByAccountId, (Guid?)null), cancellationToken)
            .ConfigureAwait(false);

        var history = await context.ModerationDecisions
            .Where(decision => decision.DecidedByAccountId == accountId)
            .ExecuteUpdateAsync(set => set.SetProperty(decision => decision.DecidedByAccountId, (Guid?)null), cancellationToken)
            .ConfigureAwait(false);

        return authored + decided + history;
    }
}
