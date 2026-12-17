using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Managers.MadeIts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Profiles;
using PantryCooks.Community.Domain.Managers.Reports;
using PantryCooks.Community.Domain.Managers.Reviews;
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
        ReviewDecision? review, MadeItDecision? madeIt, ProfileDecision? profile,
        CancellationToken cancellationToken);

    /// <summary>
    /// One of Community's own reviews as a moderator reads it, or null when the id is not one (CM-03, RP.3.7).
    /// </summary>
    Task<ReviewSubject?> FindReviewSubjectAsync(Guid reviewId, CancellationToken cancellationToken);

    /// <summary>
    /// One of Community's own check-ins as a moderator reads it — the note in full and every photograph — or null
    /// when the id is not one (CM-04, RP.3.8).
    /// </summary>
    Task<MadeItSubject?> FindMadeItSubjectAsync(Guid madeItId, CancellationToken cancellationToken);

    /// <summary>
    /// One of Community's own profiles as a moderator reads it — the name, the whole of the bio and the picture
    /// drawn — or null when the id is not one (CM-08, RP.3.9).
    /// </summary>
    Task<ProfileSubject?> FindProfileSubjectAsync(Guid profileId, CancellationToken cancellationToken);

    /// <summary>
    /// What members said is wrong with one queued thing, newest first (CM-13, RP.3.10); empty for a kind nobody can
    /// report and for a thing nobody has.
    /// </summary>
    Task<IReadOnlyList<ContentReport>> ReportsForAsync(
        string kind, Guid subjectId, CancellationToken cancellationToken);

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
    IReviewRepository reviews,
    IMadeItRepository madeIts,
    IMadeItDataLayer madeItData,
    IProfileRepository profiles,
    IProfileDataLayer profileData,
    IReportDataLayer reports,
    IBlockDataLayer blocks,
    IAdminAuditLog audit,
    IOutbox outbox,
    IOptions<CommunityModerationOptions> moderation,
    IClock clock) : IModerationDataLayer
{
    public Task<ModerationItem?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        items.FindAsync(id, cancellationToken);

    public async Task<IReadOnlyList<ContentReport>> ReportsForAsync(
        string kind, Guid subjectId, CancellationToken cancellationToken)
    {
        // Only the three things a member can report. A submitted recipe is Recipes' content and has no report
        // surface at all yet (PC-356), so asking for its reports would be a query that can only answer nothing.
        var reported = ReportSubjectKinds.All
            .FirstOrDefault(subject => string.Equals(
                ReportSubjectKinds.ItemKind(subject), kind, StringComparison.Ordinal));

        return reported is null
            ? []
            : await reports.ForSubjectAsync(reported, subjectId, cancellationToken).ConfigureAwait(false);
    }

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

    public Task<ReviewSubject?> FindReviewSubjectAsync(Guid reviewId, CancellationToken cancellationToken) =>
        reviews.ReviewSubjectAsync(reviewId, cancellationToken);

    public Task<MadeItSubject?> FindMadeItSubjectAsync(Guid madeItId, CancellationToken cancellationToken) =>
        madeIts.MadeItSubjectAsync(madeItId, cancellationToken);

    public Task<ProfileSubject?> FindProfileSubjectAsync(Guid profileId, CancellationToken cancellationToken) =>
        profiles.ProfileSubjectAsync(profileId, cancellationToken);

    public async Task<DecisionWrite> DecideAsync(
        Guid id, int version, string decision, string? reason, Guid? moderatorAccountId, AdminAuditEntryDraft recorded,
        ReviewDecision? review, MadeItDecision? madeIt, ProfileDecision? profile,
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

            // Community owns a review, so a decision about one is applied here, in the transaction that recorded it,
            // rather than announced and consumed: only the service that owns a thing changes its visibility, and for
            // its own things there is nobody to tell (.claude/rules/community.md, "Moderation"). A decision about a
            // submitted recipe is Recipes' to act on, by the event above.
            if (review is not null)
            {
                await ApplyReviewDecisionAsync(review, ct).ConfigureAwait(false);
            }

            // And a check-in's note and photographs, by the same reasoning (CM-04, RP.3.8). At most one of the three
            // is ever set: an item is one kind of thing.
            if (madeIt is not null)
            {
                await ApplyMadeItDecisionAsync(madeIt, ct).ConfigureAwait(false);
            }

            // And a profile's card (CM-08, RP.3.9). Nothing is announced and no figure moves: an approval is what
            // gives the profile a public page at all, and nothing outside Community holds anything about it.
            if (profile is not null)
            {
                await profiles.ApplyDecisionAsync(profile, clock.UtcNow, ct).ConfigureAwait(false);
                await context.SaveChangesAsync(ct).ConfigureAwait(false);
            }

            return true;
        }, cancellationToken).ConfigureAwait(false);

        return outcome;
    }

    /// <summary>
    /// Writes what a decision does to a review's words and, where the public's reading of them changed, moves the
    /// recipe's published-review count and announces its figures again (CM-03, RP.3.7).
    /// </summary>
    private async Task ApplyReviewDecisionAsync(ReviewDecision review, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var applied = await reviews.ApplyDecisionAsync(review, now, cancellationToken).ConfigureAwait(false);

        if (applied is not { } change)
        {
            // The author rewrote the words since the moderator read them. The decision stands in the queue's own
            // record, and the new reading is already waiting for a decision of its own.
            return;
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        if (change.ReviewDelta == 0)
        {
            return;
        }

        if (!await reviews
                .MoveSummaryAsync(change.RecipeId, 0, 0, change.ReviewDelta, now, cancellationToken)
                .ConfigureAwait(false))
        {
            // A review whose recipe has no figures row at all: its rating wrote one, so this cannot happen without
            // the row having been removed by hand. Rebuilt from the rows themselves rather than left for the nightly
            // pass, which walks the figures it holds and would never visit a recipe with no row at all.
            var (ratingCount, ratingSum, reviewCount) = await reviews
                .CountFromRowsAsync(change.RecipeId, cancellationToken).ConfigureAwait(false);

            reviews.AddSummary(new RecipeRatingSummary
            {
                RecipeId = change.RecipeId,
                RatingCount = ratingCount,
                RatingSum = ratingSum,
                ReviewCount = reviewCount,
                Revision = 1,
                UpdatedAt = now,
            });

            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        if (await reviews.FindSummaryAsync(change.RecipeId, cancellationToken).ConfigureAwait(false) is { } summary)
        {
            outbox.Enqueue(RatingAnnouncements.For(summary, now));
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Writes what a decision does to a check-in's note and photographs and, where the gallery changed, moves the
    /// recipe's gallery count (CM-04, RP.3.8).
    /// </summary>
    /// <remarks>
    /// No event: a made-it count has no consumer, so nothing is announced
    /// (<c>MadeItDataLayer.MoveFiguresAsync</c>). The recipe page reads Community's own answer when it renders.
    /// </remarks>
    private async Task ApplyMadeItDecisionAsync(MadeItDecision madeIt, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var applied = await madeIts.ApplyDecisionAsync(madeIt, now, cancellationToken).ConfigureAwait(false);

        if (applied is not { } change)
        {
            // The author changed the note or the photographs since the moderator read them. The decision stands in
            // the queue's own record, and the new reading is already waiting for a decision of its own.
            return;
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        if (change.GalleryDelta == 0)
        {
            return;
        }

        if (!await madeIts
                .MoveMadeItSummaryAsync(change.RecipeId, 0, change.GalleryDelta, now, cancellationToken)
                .ConfigureAwait(false))
        {
            // A check-in whose recipe has no figures row at all: its own write made one, so this cannot happen
            // without the row having been removed by hand. Rebuilt from the rows themselves rather than left for the
            // nightly pass, which walks the figures it holds and would never visit a recipe with no row at all.
            var (ratingCount, ratingSum, reviewCount) = await reviews
                .CountFromRowsAsync(change.RecipeId, cancellationToken).ConfigureAwait(false);

            var (madeItCount, galleryCount) = await madeIts
                .CountMadeItsFromRowsAsync(change.RecipeId, cancellationToken).ConfigureAwait(false);

            reviews.AddSummary(new RecipeRatingSummary
            {
                RecipeId = change.RecipeId,
                RatingCount = ratingCount,
                RatingSum = ratingSum,
                ReviewCount = reviewCount,
                MadeItCount = madeItCount,
                MadeItGalleryCount = galleryCount,
                Revision = 1,
                UpdatedAt = now,
            });

            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var cleared = 0;

        await InTransactionAsync(async ct =>
        {
            cleared = await items.EraseAccountAsync(accountId, ct).ConfigureAwait(false);

            // And everything the account rated: the row stays and loses whom it names, so a recipe's average does
            // not move because a person left (CM-03, RP.3.7).
            cleared += await reviews.EraseAccountAsync(accountId, ct).ConfigureAwait(false);

            // And everything the account said it made, with the photographs it showed: the rows stay and lose whom
            // they name, the unpublished note goes, and the pictures go because Media deletes the bytes (CM-04,
            // RP.3.8). Inside this transaction, so Identity is told Community has finished only once all of it has
            // committed.
            cleared += await madeItData.EraseAccountAsync(accountId, ct).ConfigureAwait(false);

            // And its public profile, which is deleted outright rather than losing whom it names: a profile *is* the
            // person (CM-08, RP.3.9). Its recipes stay public and the copy forgets whose they were, as Recipes
            // itself forgets (PC-137). Every byline of theirs goes with the profile, because a byline is read from
            // it and from nowhere else.
            cleared += await profileData.EraseAccountAsync(accountId, ct).ConfigureAwait(false);

            // And every report it sent, deleted as every record of an account's having sent something is (PC-308's
            // rule): a report is an act of the member's rather than content, and what moderation decided about it
            // stays in the item's own decisions and in the admin audit log. The item's report count does not fall:
            // nobody changed their mind about having objected (CM-13, RP.3.10).
            cleared += await reports.EraseAccountAsync(accountId, ct).ConfigureAwait(false);

            // And every block naming it, whichever side of it: a block is a setting of the blocker's, so it goes
            // with them; and a block against an account that no longer exists would hide content that no longer has
            // an author.
            cleared += await blocks.EraseAccountAsync(accountId, ct).ConfigureAwait(false);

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
