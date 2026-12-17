using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Profiles;
using PantryCooks.Community.Domain.Managers.Reviews;
using AiContracts = PantryCooks.Ai.Contracts;

namespace PantryCooks.Community.Domain.Data;

/// <summary>
/// The reviews' complete persistence operations, and the transactions they belong in (CM-03, RP.3.7).
/// </summary>
/// <remarks>
/// A rating writes as many as four things at once — the rating row, the recipe's figures, the queue item its words
/// are judged as, and the command asking for that item to be scored — and announces the recipe's figures in the same
/// transaction. All of it or none of it: a figure moved without its event would leave every card wrong until the
/// nightly pass, and a queue item written without its rating would be words about nothing.
/// </remarks>
internal interface IReviewDataLayer
{
    /// <summary>Community's copy of one recipe, or null when it holds none.</summary>
    Task<CommunityRecipe?> FindRecipeAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>
    /// A recipe's figures, one page of its published reviews and the published profile of each author on that page,
    /// or nothing at all when the recipe is not public.
    /// </summary>
    /// <remarks>
    /// The bylines are read in one query for the whole page, never one per review (CM-08, RP.3.9), and only for an
    /// author who has a published profile — a page of reviews by cooks with none carries no name at all, exactly as
    /// every page did before profiles existed (PC-329).
    /// </remarks>
    Task<(RecipeRatingSummary? Summary, List<RecipeReview> Reviews,
        Dictionary<Guid, CommunityProfile> Bylines)> ReadPublishedAsync(
            Guid recipeId, (DateTimeOffset PublishedAt, Guid Id)? after, int take, Guid? viewerAccountId,
            CancellationToken cancellationToken);

    /// <summary>One account's own rating of one recipe, with the recipe's figures beside it.</summary>
    Task<(RecipeReview? Review, RecipeRatingSummary? Summary)> ReadForAccountAsync(
        Guid recipeId, Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Writes one account's rating of one recipe, replacing whatever it had: the row, the figures, and — when the
    /// words changed — the queue item a moderator judges them as and the command to score it.
    /// </summary>
    Task<RatingWriteResult> WriteRatingAsync(RatingWrite write, CancellationToken cancellationToken);

    /// <summary>How many reviews with words this account has sent since <paramref name="since"/>.</summary>
    Task<int> ReviewsSentSinceAsync(Guid accountId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Writes Community's copy of a published recipe; false when the copy held one at least as new.</summary>
    Task<bool> ApplyRecipeAsync(CommunityRecipeUpdate update, CancellationToken cancellationToken);

    /// <summary>Marks a recipe hidden in the copy; false when the copy knew of something at least as new.</summary>
    Task<bool> ApplyRecipeRemovalAsync(CommunityRecipeRemoval removal, CancellationToken cancellationToken);

    /// <summary>How far the fill of the copy has read, or null before it starts.</summary>
    Task<CommunityBackfill?> RecipesBackfillAsync(CancellationToken cancellationToken);

    /// <summary>One page of the fill: the copies and how far it has read, in one transaction.</summary>
    Task<int> ApplyBackfillPageAsync(
        IReadOnlyList<CommunityRecipeUpdate> updates, Guid? resumeAfter, bool completed,
        CancellationToken cancellationToken);

    /// <summary>
    /// One pass of the nightly reconciliation: the recipes read least recently, each recomputed from its own rows,
    /// corrected where it had drifted and announced again.
    /// </summary>
    Task<ReconcilePass> ReconcileAsync(int take, CancellationToken cancellationToken);
}

internal sealed class ReviewDataLayer(
    CommunityDbContext context,
    IReviewRepository reviews,
    IMadeItRepository madeIts,
    IProfileRepository profiles,
    IBlockRepository blocks,
    IModerationRepository items,
    IOutbox outbox,
    IOptions<CommunityModerationOptions> moderation,
    IOptions<CommunityReviewOptions> options,
    IClock clock) : IReviewDataLayer
{
    public Task<CommunityRecipe?> FindRecipeAsync(Guid recipeId, CancellationToken cancellationToken) =>
        reviews.FindRecipeAsync(recipeId, cancellationToken);

    public async Task<(RecipeRatingSummary? Summary, List<RecipeReview> Reviews,
        Dictionary<Guid, CommunityProfile> Bylines)> ReadPublishedAsync(
            Guid recipeId, (DateTimeOffset PublishedAt, Guid Id)? after, int take, Guid? viewerAccountId,
            CancellationToken cancellationToken)
    {
        // A recipe that has left the public takes its reviews with it: hidden content answers nothing publicly
        // (.claude/rules/community.md), and its own page is a 404, so its words and its figures are not a way round
        // that. They are not deleted — a recipe published again has its reviews rather than having lost them.
        if (await reviews.FindRecipeAsync(recipeId, cancellationToken).ConfigureAwait(false) is { Hidden: true })
        {
            return (null, [], []);
        }

        var summary = await reviews.FindSummaryAsync(recipeId, cancellationToken).ConfigureAwait(false);

        // Whose words this reader is not shown, asked once for the page (CM-13, RP.3.10). Empty for an anonymous
        // reader, which is every server-rendered page: the SSR host renders without a session, which is what keeps a
        // public page identical for every visitor (.claude/rules/gateway.md). A signed-in browser re-reads it.
        var hidden = viewerAccountId is { } viewer
            ? await blocks.HiddenFromAsync(viewer, cancellationToken).ConfigureAwait(false)
            : [];

        var page = await reviews
            .PublishedPageAsync(recipeId, after, take, hidden, cancellationToken)
            .ConfigureAwait(false);

        // One query for every byline on the page, rather than one per review.
        var bylines = await profiles
            .BylinesAsync(
                [.. page.Where(review => review.AuthorAccountId != null)
                    .Select(review => review.AuthorAccountId!.Value)
                    .Distinct()],
                cancellationToken)
            .ConfigureAwait(false);

        return (summary, page, bylines);
    }

    public async Task<(RecipeReview? Review, RecipeRatingSummary? Summary)> ReadForAccountAsync(
        Guid recipeId, Guid accountId, CancellationToken cancellationToken) =>
        (await reviews.FindForAccountAsync(recipeId, accountId, cancellationToken).ConfigureAwait(false),
            await reviews.FindSummaryAsync(recipeId, cancellationToken).ConfigureAwait(false));

    public Task<int> ReviewsSentSinceAsync(Guid accountId, DateTimeOffset since, CancellationToken cancellationToken) =>
        reviews.ReviewsSentSinceAsync(accountId, since, cancellationToken);

    public async Task<RatingWriteResult> WriteRatingAsync(RatingWrite write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);

        try
        {
            return await WriteOnceAsync(write, cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Two requests raced to write this account's first rating of this recipe, and the unique index refused
            // the second — which is exactly what it is for (one rating per account per recipe, in the database). The
            // loser is not an error: run the whole write again, and this time it finds the row and replaces it.
            context.ChangeTracker.Clear();
            return await WriteOnceAsync(write, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<RatingWriteResult> WriteOnceAsync(RatingWrite write, CancellationToken cancellationToken)
    {
        var result = new RatingWriteResult(RatingWriteOutcome.UnknownRecipe, false);

        await InTransactionAsync(async ct =>
        {
            var recipe = await reviews.FindRecipeAsync(write.RecipeId, ct).ConfigureAwait(false);
            if (recipe is null || recipe.Hidden)
            {
                // A recipe that is not public takes no rating: without this, words about any id at all would reach
                // the moderators' queue.
                result = new RatingWriteResult(RatingWriteOutcome.UnknownRecipe, false);
                return false;
            }

            var now = clock.UtcNow;
            var held = await reviews.FindForWriteAsync(write.RecipeId, write.AccountId, ct).ConfigureAwait(false);
            var words = write.Body;
            var wordsChanged = !string.Equals(held?.Body, words, StringComparison.Ordinal);

            // Only words that are new to the moderators count against the allowance, and the count is read inside the
            // write so two requests cannot each see the last one free (PC-307's rule).
            if (wordsChanged && words is not null)
            {
                var sent = await reviews
                    .ReviewsSentSinceAsync(write.AccountId, now.AddDays(-1), ct)
                    .ConfigureAwait(false);

                if (sent >= Math.Max(1, options.Value.MaxReviewsADay))
                {
                    result = new RatingWriteResult(RatingWriteOutcome.TooManyReviews, false);
                    return false;
                }
            }

            var starsBefore = held?.Stars ?? 0;
            var publishedBefore = held?.PublishedBody is not null;

            var review = held;
            if (review is null)
            {
                review = new RecipeReview
                {
                    Id = Guid.CreateVersion7(now),
                    RecipeId = write.RecipeId,
                    AuthorAccountId = write.AccountId,
                    Stars = write.Stars,
                    BodyState = ReviewBodyStates.None,
                    CreatedAt = now,
                    UpdatedAt = now,
                    Version = 1,
                };

                reviews.Add(review);
            }
            else
            {
                review.Stars = write.Stars;
                review.UpdatedAt = now;
                review.Version++;
            }

            if (wordsChanged)
            {
                review.Body = words;
                review.BodyReason = null;

                if (words is null)
                {
                    // The author cleared their own words. Nothing is waiting and nothing is public: taking down what
                    // you wrote yourself needs no moderator, and the stars stay.
                    review.BodyVersion++;
                    review.BodyState = ReviewBodyStates.None;
                    review.PublishedBody = null;
                    review.PublishedBodyVersion = null;
                    review.PublishedAt = null;
                }
                else
                {
                    // A new reading of the words, which is what the queue item is about. The words a moderator
                    // already passed stay public meanwhile (RC-11's rule, RP.3.7): an edit is never a way to take
                    // approved words down without a decision.
                    review.BodyVersion++;
                    review.BodyState = ReviewBodyStates.Pending;
                }
            }

            await context.SaveChangesAsync(ct).ConfigureAwait(false);

            if (wordsChanged)
            {
                // Whatever is waiting is waiting on words that no longer exist. One review is never two rows a
                // moderator has to judge, and a decision about an older reading would publish nothing and say so to
                // nobody (RP.3.7).
                await items.WithdrawPendingAsync(ModerationKinds.Review, review.Id, ct).ConfigureAwait(false);

                if (words is not null)
                {
                    await QueueWordsAsync(review, words, now, ct).ConfigureAwait(false);
                }
            }

            var publishedAfter = review.PublishedBody is not null;
            var ratingDelta = held is null ? 1 : 0;
            var starsDelta = write.Stars - starsBefore;
            var reviewDelta = (publishedAfter ? 1 : 0) - (publishedBefore ? 1 : 0);
            var moved = ratingDelta != 0 || starsDelta != 0 || reviewDelta != 0;

            if (moved)
            {
                await MoveAndAnnounceAsync(
                    write.RecipeId, starsDelta, ratingDelta, reviewDelta, now, ct).ConfigureAwait(false);
            }

            result = new RatingWriteResult(RatingWriteOutcome.Written, moved);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return result;
    }

    /// <summary>
    /// Puts a review's words in the moderation queue and, where this deployment scores, asks the AI service to read
    /// them — in the rating's own transaction, as a submitted recipe's intake is (RP.3.2, RP.3.4).
    /// </summary>
    /// <remarks>
    /// Community owns both the review and the queue, so the item is written here rather than announced and consumed:
    /// a service that owns the thing writes its own item, and an event is what another service has instead
    /// (<c>.claude/rules/community.md</c>, "Moderation").
    /// </remarks>
    private async Task QueueWordsAsync(
        RecipeReview review, string words, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var scoring = ModerationScoring.RequestFor(moderation.Value, now);

        var intake = new ModerationIntake(
            ModerationKinds.Review,
            ModerationSubjectServices.Community,
            review.Id,
            review.BodyVersion,
            review.AuthorAccountId,

            // What the queue's row shows. A review has no title of its own, so its opening stands in for one,
            // bounded by the queue's own column; the moderators' detail read carries the whole of it, because
            // Community owns the review and reads it without calling anybody (PC-259).
            ModerationReviewTitles.Opening(words),
            now);

        var written = await items
            .QueueAsync(intake, scoring?.TaskId, now, cancellationToken)
            .ConfigureAwait(false);

        if (written.Scoring is { } asked && scoring is { } request)
        {
            outbox.Enqueue(new AiContracts.RunAiTaskV1(
                asked.TaskId,
                AiContracts.AiTaskKinds.ModerationScore,
                request.Account.ToString(),
                asked.ItemId,
                now));

            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Moves a recipe's figures by a delta and announces them, in the caller's transaction. The announcement is read
    /// back from the row the arithmetic wrote, never from the figures the caller had in hand, so what the event says
    /// is what the database holds.
    /// </summary>
    private async Task MoveAndAnnounceAsync(
        Guid recipeId, long starsDelta, int ratingDelta, int reviewDelta, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!await reviews
                .MoveSummaryAsync(recipeId, starsDelta, ratingDelta, reviewDelta, now, cancellationToken)
                .ConfigureAwait(false))
        {
            // The recipe's first rating: there is no row to move, so this is the row.
            reviews.AddSummary(new RecipeRatingSummary
            {
                RecipeId = recipeId,
                RatingCount = Math.Max(ratingDelta, 0),
                RatingSum = Math.Max(starsDelta, 0),
                ReviewCount = Math.Max(reviewDelta, 0),
                Revision = 1,
                UpdatedAt = now,
            });

            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        var summary = await reviews.FindSummaryAsync(recipeId, cancellationToken).ConfigureAwait(false);
        if (summary is null)
        {
            return;
        }

        outbox.Enqueue(RatingAnnouncements.For(summary, now));
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> ApplyRecipeAsync(CommunityRecipeUpdate update, CancellationToken cancellationToken) =>
        InTransactionAsync(async ct =>
        {
            var written = await reviews.UpsertRecipeAsync(update, clock.UtcNow, ct).ConfigureAwait(false);
            if (written)
            {
                await context.SaveChangesAsync(ct).ConfigureAwait(false);
            }

            return written;
        }, cancellationToken);

    public Task<bool> ApplyRecipeRemovalAsync(CommunityRecipeRemoval removal, CancellationToken cancellationToken) =>
        InTransactionAsync(async ct =>
        {
            var written = await reviews.HideRecipeAsync(removal, clock.UtcNow, ct).ConfigureAwait(false);
            if (written)
            {
                await context.SaveChangesAsync(ct).ConfigureAwait(false);
            }

            return written;
        }, cancellationToken);

    public Task<CommunityBackfill?> RecipesBackfillAsync(CancellationToken cancellationToken) =>
        reviews.BackfillAsync(CommunityBackfill.PublishedRecipes, cancellationToken);

    public async Task<int> ApplyBackfillPageAsync(
        IReadOnlyList<CommunityRecipeUpdate> updates, Guid? resumeAfter, bool completed,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(updates);

        var written = 0;

        await InTransactionAsync(async ct =>
        {
            var now = clock.UtcNow;
            foreach (var update in updates)
            {
                if (await reviews.UpsertRecipeAsync(update, now, ct).ConfigureAwait(false))
                {
                    written++;
                }
            }

            await reviews.RecordBackfillAsync(
                CommunityBackfill.PublishedRecipes, resumeAfter, completed, now, ct).ConfigureAwait(false);

            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return written;
    }

    public async Task<ReconcilePass> ReconcileAsync(int take, CancellationToken cancellationToken)
    {
        var recipeIds = await reviews.RecipesToReconcileAsync(take, cancellationToken).ConfigureAwait(false);
        var corrected = 0;

        foreach (var recipeId in recipeIds)
        {
            // One short transaction per recipe, so a long-neglected table is put right in steps and a failure costs
            // one recipe rather than the pass (the retention sweep's rule, RP.0.11).
            await InTransactionAsync(async ct =>
            {
                var summary = await reviews.FindSummaryForWriteAsync(recipeId, ct).ConfigureAwait(false);
                if (summary is null)
                {
                    return false;
                }

                var (ratingCount, ratingSum, reviewCount) = await reviews
                    .CountFromRowsAsync(recipeId, ct).ConfigureAwait(false);

                // The made-it figures are on the same row and are put right by the same pass (CM-04, RP.3.8): they
                // are moved by the same incremental arithmetic and are open to the same drift.
                var (madeItCount, galleryCount) = await madeIts
                    .CountMadeItsFromRowsAsync(recipeId, ct).ConfigureAwait(false);

                var now = clock.UtcNow;
                var ratingsDrifted = summary.RatingCount != ratingCount
                    || summary.RatingSum != ratingSum
                    || summary.ReviewCount != reviewCount;

                var drifted = ratingsDrifted
                    || summary.MadeItCount != madeItCount
                    || summary.MadeItGalleryCount != galleryCount;

                summary.RatingCount = ratingCount;
                summary.RatingSum = ratingSum;
                summary.ReviewCount = reviewCount;
                summary.MadeItCount = madeItCount;
                summary.MadeItGalleryCount = galleryCount;
                summary.ReconciledAt = now;

                if (drifted)
                {
                    summary.Revision++;
                    summary.UpdatedAt = now;
                    corrected++;
                }

                if (ratingsDrifted)
                {
                    // Announced again, because every consumer has been drawing the figure that had drifted. Only for
                    // the rating figures: a made-it count has no consumer to tell, and the event carries none of it
                    // (MadeItDataLayer.MoveFiguresAsync).
                    outbox.Enqueue(RatingAnnouncements.For(summary, now));
                }

                await context.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            }, cancellationToken).ConfigureAwait(false);
        }

        return new ReconcilePass(recipeIds.Count, corrected);
    }

    /// <summary>
    /// Runs <paramref name="work"/> in one transaction, rolling back and clearing what it tracked when it answers
    /// false — which is what makes a refused write write nothing and publish nothing.
    /// </summary>
    /// <remarks>
    /// A consumer host has already opened one when it runs a handler, and the handler's inbox row belongs in it, so
    /// the work joins that transaction rather than starting a second (<c>ModerationDataLayer</c>'s own rule).
    /// </remarks>
    private Task<bool> InTransactionAsync(Func<CancellationToken, Task<bool>> work, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is not null)
        {
            return work(cancellationToken);
        }

        var strategy = context.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(async ct =>
        {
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
