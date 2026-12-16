using Microsoft.EntityFrameworkCore;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Managers.Reviews;

namespace PantryCooks.Community.Domain.Data;

/// <summary>
/// The reviews' EF Core queries and writes, and nothing else (<c>.claude/rules/backend.md</c>). Every transaction
/// they belong in is the data layer's.
/// </summary>
internal interface IReviewRepository
{
    /// <summary>Community's copy of one recipe, untracked, or null when it holds none.</summary>
    Task<CommunityRecipe?> FindRecipeAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>One account's rating of one recipe, tracked for a write, or null when it has none.</summary>
    Task<RecipeReview?> FindForWriteAsync(Guid recipeId, Guid accountId, CancellationToken cancellationToken);

    /// <summary>One account's rating of one recipe, untracked, or null.</summary>
    Task<RecipeReview?> FindForAccountAsync(Guid recipeId, Guid accountId, CancellationToken cancellationToken);

    /// <summary>One review by its own id, tracked for a write, or null.</summary>
    Task<RecipeReview?> FindByIdAsync(Guid reviewId, CancellationToken cancellationToken);

    /// <summary>A recipe's figures, untracked, or null before its first rating.</summary>
    Task<RecipeRatingSummary?> FindSummaryAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>
    /// One page of a recipe's published reviews, most recently published first and then by id; one more than asked
    /// for, so the next cursor is written only when there really is a next page.
    /// </summary>
    Task<List<RecipeReview>> PublishedPageAsync(
        Guid recipeId, (DateTimeOffset PublishedAt, Guid Id)? after, int take, CancellationToken cancellationToken);

    /// <summary>Adds a rating this account did not have. The unique index is what refuses a second one.</summary>
    void Add(RecipeReview review);

    /// <summary>
    /// Moves a recipe's figures by a delta, in one arithmetic <c>UPDATE</c>, and raises its revision.
    /// </summary>
    /// <remarks>
    /// Arithmetic in the database rather than a read, an add and a write: two cooks rating one recipe in the same
    /// instant would otherwise each read the same sum and write it back over the other, and one of the two stars
    /// would be gone with nothing to say so (<c>.claude/rules/community.md</c>: aggregates are maintained
    /// incrementally). Answers false when there was no row to move, which the caller takes as "create it".
    /// </remarks>
    Task<bool> MoveSummaryAsync(
        Guid recipeId, long starsDelta, int ratingDelta, int reviewDelta, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Starts a recipe's figures at <paramref name="summary"/>, which its first rating does.</summary>
    void AddSummary(RecipeRatingSummary summary);

    /// <summary>How many reviews with words this account has sent since <paramref name="since"/> (PC-307's rule).</summary>
    Task<int> ReviewsSentSinceAsync(Guid accountId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Writes or replaces Community's copy of a recipe; false when the copy already held one as new.</summary>
    Task<bool> UpsertRecipeAsync(
        CommunityRecipeUpdate update, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Marks a recipe hidden; false when the copy already knew of something at least as new.</summary>
    Task<bool> HideRecipeAsync(
        CommunityRecipeRemoval removal, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>How far the fill of the copy has read, or null before it starts.</summary>
    Task<CommunityBackfill?> BackfillAsync(string name, CancellationToken cancellationToken);

    /// <summary>Records how far that fill has read.</summary>
    Task RecordBackfillAsync(
        string name, Guid? resumeAfter, bool completed, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// The recipes whose figures the nightly pass should read next: those reconciled least recently, the never-read
    /// first.
    /// </summary>
    Task<List<Guid>> RecipesToReconcileAsync(int take, CancellationToken cancellationToken);

    /// <summary>What a recipe's rows really say: the count, the sum and how many carry published words.</summary>
    Task<(int RatingCount, long RatingSum, int ReviewCount)> CountFromRowsAsync(
        Guid recipeId, CancellationToken cancellationToken);

    /// <summary>A recipe's figures, tracked, so the nightly pass can put them right.</summary>
    Task<RecipeRatingSummary?> FindSummaryForWriteAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>
    /// Applies a moderator's decision to a review's words, in the caller's transaction.
    /// </summary>
    /// <remarks>
    /// Answers the recipe and what the decision did to its published-review count, or null when there is nothing to
    /// apply: no such review, or words that have changed since the decision was made about them, which is the same
    /// rule a recipe's decision follows (PC-263).
    /// </remarks>
    Task<(Guid RecipeId, int ReviewDelta)?> ApplyDecisionAsync(
        ReviewDecision decision, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>One review as a moderator reads it, with the recipe it is about, or null when there is no such review.</summary>
    Task<ReviewSubject?> ReviewSubjectAsync(Guid reviewId, CancellationToken cancellationToken);

    /// <summary>
    /// Clears <paramref name="accountId"/> from everything it rated, keeping every row
    /// (<c>AccountErasure.Anonymize</c>), and taking its unpublished words with it. Answers how many rows lost the
    /// account.
    /// </summary>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class ReviewRepository(CommunityDbContext context) : IReviewRepository
{
    public Task<CommunityRecipe?> FindRecipeAsync(Guid recipeId, CancellationToken cancellationToken) =>
        context.Recipes.AsNoTracking().SingleOrDefaultAsync(recipe => recipe.RecipeId == recipeId, cancellationToken);

    public Task<RecipeReview?> FindForWriteAsync(Guid recipeId, Guid accountId, CancellationToken cancellationToken) =>
        context.RecipeReviews.SingleOrDefaultAsync(
            review => review.RecipeId == recipeId && review.AuthorAccountId == accountId, cancellationToken);

    public Task<RecipeReview?> FindForAccountAsync(Guid recipeId, Guid accountId, CancellationToken cancellationToken) =>
        context.RecipeReviews.AsNoTracking().SingleOrDefaultAsync(
            review => review.RecipeId == recipeId && review.AuthorAccountId == accountId, cancellationToken);

    public Task<RecipeReview?> FindByIdAsync(Guid reviewId, CancellationToken cancellationToken) =>
        context.RecipeReviews.SingleOrDefaultAsync(review => review.Id == reviewId, cancellationToken);

    public Task<RecipeRatingSummary?> FindSummaryAsync(Guid recipeId, CancellationToken cancellationToken) =>
        context.RecipeRatingSummaries.AsNoTracking()
            .SingleOrDefaultAsync(summary => summary.RecipeId == recipeId, cancellationToken);

    public Task<RecipeRatingSummary?> FindSummaryForWriteAsync(Guid recipeId, CancellationToken cancellationToken) =>
        context.RecipeRatingSummaries.SingleOrDefaultAsync(summary => summary.RecipeId == recipeId, cancellationToken);

    public Task<List<RecipeReview>> PublishedPageAsync(
        Guid recipeId, (DateTimeOffset PublishedAt, Guid Id)? after, int take, CancellationToken cancellationToken)
    {
        // Published words only: a review waiting for a moderator, one refused and one whose author has never
        // written any are none of the public's business (.claude/rules/community.md).
        var rows = context.RecipeReviews.AsNoTracking()
            .Where(review => review.RecipeId == recipeId && review.PublishedBody != null);

        if (after is { } cursor)
        {
            rows = rows.Where(review =>
                review.PublishedAt < cursor.PublishedAt
                || (review.PublishedAt == cursor.PublishedAt && review.Id.CompareTo(cursor.Id) > 0));
        }

        return rows
            .OrderByDescending(review => review.PublishedAt)
            .ThenBy(review => review.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public void Add(RecipeReview review) => context.RecipeReviews.Add(review);

    public void AddSummary(RecipeRatingSummary summary) => context.RecipeRatingSummaries.Add(summary);

    public async Task<bool> MoveSummaryAsync(
        Guid recipeId, long starsDelta, int ratingDelta, int reviewDelta, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        await context.RecipeRatingSummaries
            .Where(summary => summary.RecipeId == recipeId)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(summary => summary.RatingSum, summary => summary.RatingSum + starsDelta)
                    .SetProperty(summary => summary.RatingCount, summary => summary.RatingCount + ratingDelta)
                    .SetProperty(summary => summary.ReviewCount, summary => summary.ReviewCount + reviewDelta)
                    .SetProperty(summary => summary.Revision, summary => summary.Revision + 1)
                    .SetProperty(summary => summary.UpdatedAt, now),
                cancellationToken)
            .ConfigureAwait(false) > 0;

    public Task<int> ReviewsSentSinceAsync(Guid accountId, DateTimeOffset since, CancellationToken cancellationToken) =>
        // The queue's own rows: one per time this account sent words to be judged, which is what the allowance is
        // about. A rating with no words writes none (PC-307's rule, applied to reviews).
        context.ModerationItems.AsNoTracking().CountAsync(
            item => item.AuthorAccountId == accountId
                && item.Kind == ModerationKinds.Review
                && item.QueuedAt >= since,
            cancellationToken);

    public async Task<bool> UpsertRecipeAsync(
        CommunityRecipeUpdate update, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);

        var held = await context.Recipes
            .SingleOrDefaultAsync(recipe => recipe.RecipeId == update.RecipeId, cancellationToken)
            .ConfigureAwait(false);

        if (held is not null && held.Revision >= update.Revision)
        {
            // Older than, or the same as, what the copy holds. A hidden recipe stays hidden: the removal that hid it
            // carried a revision of its own, so a publication already in flight cannot put it back.
            return false;
        }

        if (held is null)
        {
            context.Recipes.Add(new CommunityRecipe
            {
                RecipeId = update.RecipeId,
                Revision = update.Revision,
                Title = update.Title,
                Slug = update.Slug,
                AuthorAccountId = update.AuthorAccountId,
                PublishedAt = update.PublishedAt,
                ReceivedAt = now,
            });

            return true;
        }

        held.Revision = update.Revision;
        held.Title = update.Title;
        held.Slug = update.Slug;

        // Who wrote it, as the newest message names them (RP.3.9). A message that names nobody clears it: either the
        // author was deleted, or the producer predates the field, and in both cases this copy must not go on saying
        // whose recipe it is.
        held.AuthorAccountId = update.AuthorAccountId;
        held.PublishedAt = update.PublishedAt;
        held.Hidden = false;
        held.ReceivedAt = now;
        return true;
    }

    public async Task<bool> HideRecipeAsync(
        CommunityRecipeRemoval removal, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(removal);

        var held = await context.Recipes
            .SingleOrDefaultAsync(recipe => recipe.RecipeId == removal.RecipeId, cancellationToken)
            .ConfigureAwait(false);

        if (held is null)
        {
            // A recipe the copy never held: the tombstone is the row itself, so a publication delivered after this
            // removal is recognised as older and ignored.
            context.Recipes.Add(new CommunityRecipe
            {
                RecipeId = removal.RecipeId,
                Revision = removal.Revision,
                Title = string.Empty,
                Slug = string.Empty,
                Hidden = true,
                PublishedAt = now,
                ReceivedAt = now,
            });

            return true;
        }

        if (held.Revision >= removal.Revision)
        {
            return false;
        }

        held.Revision = removal.Revision;
        held.Hidden = true;
        held.ReceivedAt = now;
        return true;
    }

    public Task<CommunityBackfill?> BackfillAsync(string name, CancellationToken cancellationToken) =>
        context.Backfills.AsNoTracking().SingleOrDefaultAsync(progress => progress.Name == name, cancellationToken);

    public async Task RecordBackfillAsync(
        string name, Guid? resumeAfter, bool completed, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var progress = await context.Backfills
            .SingleOrDefaultAsync(row => row.Name == name, cancellationToken)
            .ConfigureAwait(false);

        if (progress is null)
        {
            progress = new CommunityBackfill { Name = name };
            context.Backfills.Add(progress);
        }

        progress.ResumeAfter = resumeAfter;
        progress.CompletedAt = completed ? now : null;
        progress.UpdatedAt = now;
    }

    public Task<List<Guid>> RecipesToReconcileAsync(int take, CancellationToken cancellationToken) =>
        context.RecipeRatingSummaries.AsNoTracking()
            .OrderBy(summary => summary.ReconciledAt == null ? 0 : 1)
            .ThenBy(summary => summary.ReconciledAt)
            .ThenBy(summary => summary.RecipeId)
            .Take(take)
            .Select(summary => summary.RecipeId)
            .ToListAsync(cancellationToken);

    public async Task<(int RatingCount, long RatingSum, int ReviewCount)> CountFromRowsAsync(
        Guid recipeId, CancellationToken cancellationToken)
    {
        // One grouped read rather than three, and from the rows themselves: this is the figure the incremental
        // arithmetic is checked against, so it may not be derived from the summary it is checking.
        var counted = await context.RecipeReviews.AsNoTracking()
            .Where(review => review.RecipeId == recipeId)
            .GroupBy(review => 1)
            .Select(group => new
            {
                RatingCount = group.Count(),
                RatingSum = group.Sum(review => (long)review.Stars),
                ReviewCount = group.Count(review => review.PublishedBody != null),
            })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return counted is null ? (0, 0L, 0) : (counted.RatingCount, counted.RatingSum, counted.ReviewCount);
    }

    public async Task<(Guid RecipeId, int ReviewDelta)?> ApplyDecisionAsync(
        ReviewDecision decision, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);

        var review = await context.RecipeReviews
            .SingleOrDefaultAsync(row => row.Id == decision.ReviewId, cancellationToken)
            .ConfigureAwait(false);

        if (review is null || review.BodyVersion != decision.BodyVersion)
        {
            // The author has rewritten the words since: the decision was about a reading of them that is no longer
            // the one in hand, and the new one is already waiting for a moderator of its own.
            return null;
        }

        var publishedBefore = review.PublishedBody is not null;

        review.BodyState = decision.BodyState;
        review.BodyReason = decision.Reason;
        review.UpdatedAt = now;
        review.Version++;

        if (decision.Publish)
        {
            review.PublishedBody = review.Body;
            review.PublishedBodyVersion = review.BodyVersion;
            review.PublishedAt = now;
        }

        // A refusal and a request for changes leave what was already published alone: the decision was about the
        // words waiting, and taking down an earlier reading nobody judged would be a second decision (RC-11's rule).
        var publishedAfter = review.PublishedBody is not null;

        return (review.RecipeId, (publishedAfter ? 1 : 0) - (publishedBefore ? 1 : 0));
    }

    public async Task<ReviewSubject?> ReviewSubjectAsync(Guid reviewId, CancellationToken cancellationToken)
    {
        var found = await context.RecipeReviews.AsNoTracking()
            .Where(review => review.Id == reviewId)
            .Select(review => new
            {
                review.Id,
                review.Stars,
                review.Body,
                review.BodyState,
                review.RecipeId,
            })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (found is null)
        {
            return null;
        }

        var recipe = await context.Recipes.AsNoTracking()
            .Where(recipe => recipe.RecipeId == found.RecipeId)
            .Select(recipe => new { recipe.Title, recipe.Slug })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return new ReviewSubject(
            found.Id,
            found.Stars,
            found.Body ?? string.Empty,
            found.BodyState,
            found.RecipeId,
            string.IsNullOrEmpty(recipe?.Title) ? null : recipe.Title,
            string.IsNullOrEmpty(recipe?.Slug) ? null : recipe.Slug);
    }

    public Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        // The row stays and loses whom it names: a review is published content, and taking a rating out of an
        // average because its author left would move a figure nobody changed their mind about (PC-137's rule).
        //
        // Its **unpublished** words go with the account, as an unpublished community draft goes with its author
        // (PC-308's rule): words nobody has passed are words nobody may ever read, and a review whose author is gone
        // is one nobody can fix or publish. The words a moderator did pass stay, because they are public content and
        // the page they are on outlives its author; the moderator's reason goes with the words it was about.
        context.RecipeReviews
            .Where(review => review.AuthorAccountId == accountId)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(review => review.AuthorAccountId, (Guid?)null)
                    .SetProperty(review => review.Body, review => review.PublishedBody)
                    .SetProperty(review => review.BodyVersion, review => review.PublishedBodyVersion ?? 0)
                    .SetProperty(review => review.BodyReason, (string?)null)
                    .SetProperty(
                        review => review.BodyState,
                        review => review.PublishedBody == null
                            ? ReviewBodyStates.None
                            : ReviewBodyStates.Published),
                cancellationToken);
}
