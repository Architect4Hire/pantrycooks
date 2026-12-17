using Microsoft.EntityFrameworkCore;
using PantryCooks.Community.Domain.Managers.MadeIts;
using PantryCooks.Community.Domain.Managers.Profiles;
using PantryCooks.Community.Domain.Managers.Reports;
using PantryCooks.Community.Domain.Managers.Reviews;

namespace PantryCooks.Community.Domain.Data;

/// <summary>
/// The profiles' EF Core queries and writes, and nothing else (<c>.claude/rules/backend.md</c>). Every transaction
/// they belong in is the data layer's.
/// </summary>
internal interface IProfileRepository
{
    /// <summary>One account's profile, tracked for a write, or null.</summary>
    Task<CommunityProfile?> FindForWriteAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>One account's profile, untracked, or null.</summary>
    Task<CommunityProfile?> FindForAccountAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// The profile a handle names, untracked, <b>whatever state it is in</b>. The caller decides what a waiting or
    /// refused one answers; a read that filtered here could not tell a handle that is taken from one that is free.
    /// </summary>
    Task<CommunityProfile?> FindByHandleAsync(string handle, CancellationToken cancellationToken);

    /// <summary>Whether any account but <paramref name="accountId"/> holds that handle.</summary>
    Task<bool> HandleTakenAsync(string handle, Guid accountId, CancellationToken cancellationToken);

    /// <summary>One profile by its own id, tracked for a write, or null.</summary>
    Task<CommunityProfile?> FindByIdAsync(Guid profileId, CancellationToken cancellationToken);

    /// <summary>Adds a profile this account did not have. The unique index refuses a second.</summary>
    void Add(CommunityProfile profile);

    /// <summary>
    /// The published profiles of <paramref name="accountIds"/>, by account, for the bylines on a page of reviews or
    /// check-ins: one query for as many authors as the page holds, never one per row.
    /// </summary>
    Task<Dictionary<Guid, CommunityProfile>> BylinesAsync(
        IReadOnlyList<Guid> accountIds, CancellationToken cancellationToken);

    /// <summary>
    /// How many readings of its profile this account has sent since <paramref name="since"/> (PC-307's rule),
    /// counted from its own append-only send rows — not from the queue, which holds at most one row for a profile
    /// however many readings have been sent today, because each withdraws the one before it.
    /// </summary>
    Task<int> EditsSentSinceAsync(Guid accountId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Records that a reading was sent, in the caller's transaction.</summary>
    void AddEdit(ProfileEdit edit);

    /// <summary>
    /// Applies a moderator's decision to a profile's card, in the caller's transaction. False when there is nothing
    /// to apply: no such profile, or a card that has changed since the decision was made about it (PC-263's rule).
    /// </summary>
    Task<bool> ApplyDecisionAsync(
        ProfileDecision decision, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>One profile as a moderator reads it, with its picture drawn, or null.</summary>
    Task<ProfileSubject?> ProfileSubjectAsync(Guid profileId, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes <paramref name="accountId"/>'s profile outright. Answers how many rows went (one, or none).
    /// </summary>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>Deletes every record of that account's having sent a reading of its profile.</summary>
    Task<int> EraseEditsAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes every report other members sent <b>about this cook</b> (CM-13, RP.3.10), by the id of the profile they
    /// named. Answers how many rows went.
    /// </summary>
    /// <remarks>
    /// A report about a review or a check-in stays, because the thing it is about stays and only loses whom it names
    /// (PC-137's rule). A report about a <em>cook</em> is strangers' words about a person, naming a profile that this
    /// erasure deletes outright — and a profile *is* the person (PC-350). Keeping those rows would leave the one
    /// thing PC-350 exists to remove, written by somebody else.
    /// </remarks>
    Task<int> EraseCookReportsAsync(Guid profileId, CancellationToken cancellationToken);

    /// <summary>Clears the account from every recipe in Community's copy of the publications.</summary>
    Task<int> EraseRecipeAuthorAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>What a profile has to show, in figures: public recipes, published reviews, gallery check-ins.</summary>
    Task<(int RecipeCount, int ReviewCount, int MadeItCount)> FiguresAsync(
        Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// One page of an account's public recipes, newest first; one more than asked for, so the next cursor is written
    /// only when there really is a next page.
    /// </summary>
    Task<List<ProfileRecipeRecord>> RecipePageAsync(
        Guid accountId, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken);

    /// <summary>One page of an account's published reviews, most recently published first.</summary>
    Task<List<(RecipeReview Review, string Title, string Slug)>> ReviewPageAsync(
        Guid accountId, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken);

    /// <summary>One page of an account's published check-ins, most recently published first.</summary>
    Task<List<(RecipeMadeIt MadeIt, string Title, string Slug)>> MadeItPageAsync(
        Guid accountId, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken);
}

internal sealed class ProfileRepository(CommunityDbContext context) : IProfileRepository
{
    public Task<CommunityProfile?> FindForWriteAsync(Guid accountId, CancellationToken cancellationToken) =>
        context.Profiles.SingleOrDefaultAsync(profile => profile.AccountId == accountId, cancellationToken);

    public Task<CommunityProfile?> FindForAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        context.Profiles.AsNoTracking()
            .SingleOrDefaultAsync(profile => profile.AccountId == accountId, cancellationToken);

    public Task<CommunityProfile?> FindByHandleAsync(string handle, CancellationToken cancellationToken) =>
        context.Profiles.AsNoTracking()
            .SingleOrDefaultAsync(profile => profile.Handle == handle, cancellationToken);

    public Task<bool> HandleTakenAsync(string handle, Guid accountId, CancellationToken cancellationToken) =>
        context.Profiles.AsNoTracking()
            .AnyAsync(profile => profile.Handle == handle && profile.AccountId != accountId, cancellationToken);

    public Task<CommunityProfile?> FindByIdAsync(Guid profileId, CancellationToken cancellationToken) =>
        context.Profiles.SingleOrDefaultAsync(profile => profile.Id == profileId, cancellationToken);

    public void Add(CommunityProfile profile) => context.Profiles.Add(profile);

    public async Task<Dictionary<Guid, CommunityProfile>> BylinesAsync(
        IReadOnlyList<Guid> accountIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accountIds);

        if (accountIds.Count == 0)
        {
            return [];
        }

        // Published only: an account whose profile is waiting, refused or absent is as nameless as one that never
        // made a profile (PC-329's rule, kept).
        var found = await context.Profiles.AsNoTracking()
            .Where(profile => accountIds.Contains(profile.AccountId) && profile.PublishedContentVersion != null)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return found.ToDictionary(profile => profile.AccountId);
    }

    public Task<int> EditsSentSinceAsync(Guid accountId, DateTimeOffset since, CancellationToken cancellationToken) =>
        context.ProfileEdits.AsNoTracking()
            .CountAsync(edit => edit.AccountId == accountId && edit.SentAt >= since, cancellationToken);

    public void AddEdit(ProfileEdit edit) => context.ProfileEdits.Add(edit);

    public async Task<bool> ApplyDecisionAsync(
        ProfileDecision decision, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);

        var profile = await FindByIdAsync(decision.ProfileId, cancellationToken).ConfigureAwait(false);

        // The decision is about one reading of the card: the one in hand, or the one the page is showing, which a
        // report puts in front of a moderator again (CM-13, RP.3.10). Usually they are the same reading.
        var isCurrent = profile is not null && profile.ContentVersion == decision.ContentVersion;
        var isPublished = profile?.PublishedContentVersion == decision.ContentVersion;

        if (profile is null || (!isCurrent && !isPublished))
        {
            // Its owner has changed the name, the bio or the picture since: the decision was about a reading that is
            // no longer either the one in hand or the one on the page, and the new one is already waiting for a
            // decision of its own.
            return false;
        }

        if (isCurrent)
        {
            profile.ContentState = decision.ContentState;
            profile.ContentReason = decision.Reason;
        }

        profile.UpdatedAt = now;
        profile.Version++;

        if (decision.Publish && isCurrent)
        {
            profile.PublishedDisplayName = profile.DisplayName;
            profile.PublishedBio = profile.Bio;
            profile.PublishedPictureAssetId = profile.PictureAssetId;
            profile.PublishedContentVersion = profile.ContentVersion;

            // When it *first* became public, which is what "sharing here since" reads: a second reading passed later
            // does not restart a cook's history here.
            profile.PublishedAt ??= now;
        }

        // Anything but an approval takes down the reading it was taken about, and only that reading: deciding about
        // an edit leaves the passed card on the page (RC-11's rule, PC-325), and deciding against the reading the page
        // is showing — which only a report brings about — leaves no page at all (PC-358, PC-362). Every byline of
        // theirs goes with it, because a byline is read from the published name and from nowhere else (PC-348).
        if (decision.Withdraw && isPublished)
        {
            profile.PublishedDisplayName = null;
            profile.PublishedBio = null;
            profile.PublishedPictureAssetId = null;
            profile.PublishedContentVersion = null;
        }

        return true;
    }

    public async Task<ProfileSubject?> ProfileSubjectAsync(Guid profileId, CancellationToken cancellationToken)
    {
        var found = await context.Profiles.AsNoTracking()
            .SingleOrDefaultAsync(profile => profile.Id == profileId, cancellationToken)
            .ConfigureAwait(false);

        if (found is null)
        {
            return null;
        }

        // The picture of the reading being judged, which is the one in hand and not the one that was passed before
        // it: a moderator decides about what its owner last chose.
        var picture = found.PictureAssetId is { } assetId
            ? await DescribeAsync(assetId, cancellationToken).ConfigureAwait(false)
            : null;

        return new ProfileSubject(
            found.Id, found.Handle, found.DisplayName, found.Bio, found.ContentState, picture);
    }

    public Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        // Deleted outright, unlike a review or a check-in, which stay and lose whom they name (PC-137's rule): a
        // profile *is* the person. A page with a name, a face and a sentence on it, whose owner has asked to be
        // deleted, is not content a recipe keeps — it is the person, and there is nobody left to correct it,
        // answer for it or take it down.
        context.Profiles.Where(profile => profile.AccountId == accountId).ExecuteDeleteAsync(cancellationToken);

    public Task<int> EraseCookReportsAsync(Guid profileId, CancellationToken cancellationToken) =>
        context.ContentReports
            .Where(report => report.SubjectKind == ReportSubjectKinds.Cook && report.SubjectId == profileId)
            .ExecuteDeleteAsync(cancellationToken);

    public Task<int> EraseEditsAsync(Guid accountId, CancellationToken cancellationToken) =>
        // The record of having sent a reading goes with the profile, as every record of an account's having sent a
        // recipe goes with the account (PC-308's rule).
        context.ProfileEdits.Where(edit => edit.AccountId == accountId).ExecuteDeleteAsync(cancellationToken);

    public Task<int> EraseRecipeAuthorAsync(Guid accountId, CancellationToken cancellationToken) =>
        // The copy keeps the recipe and forgets whose it was, as Recipes itself does (PC-137). Cleared here rather
        // than waited for: a publication is written only when what the public reads changes, and an erasure changes
        // nothing a visitor sees on the recipe (RP.3.9).
        context.Recipes
            .Where(recipe => recipe.AuthorAccountId == accountId)
            .ExecuteUpdateAsync(
                set => set.SetProperty(recipe => recipe.AuthorAccountId, (Guid?)null),
                cancellationToken);

    public async Task<(int RecipeCount, int ReviewCount, int MadeItCount)> FiguresAsync(
        Guid accountId, CancellationToken cancellationToken)
    {
        // Public content only, each counted the way its own section is read, so a figure can never disagree with the
        // list it describes.
        var recipes = await context.Recipes.AsNoTracking()
            .CountAsync(recipe => recipe.AuthorAccountId == accountId && !recipe.Hidden, cancellationToken)
            .ConfigureAwait(false);

        var reviews = await context.RecipeReviews.AsNoTracking()
            .CountAsync(
                review => review.AuthorAccountId == accountId
                    && review.PublishedBody != null
                    && context.Recipes.Any(recipe => recipe.RecipeId == review.RecipeId && !recipe.Hidden),
                cancellationToken)
            .ConfigureAwait(false);

        var madeIts = await context.RecipeMadeIts.AsNoTracking()
            .CountAsync(
                madeIt => madeIt.AuthorAccountId == accountId
                    && madeIt.PublishedContentVersion != null
                    && context.Recipes.Any(recipe => recipe.RecipeId == madeIt.RecipeId && !recipe.Hidden),
                cancellationToken)
            .ConfigureAwait(false);

        return (recipes, reviews, madeIts);
    }

    public Task<List<ProfileRecipeRecord>> RecipePageAsync(
        Guid accountId, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken)
    {
        var rows = context.Recipes.AsNoTracking()
            .Where(recipe => recipe.AuthorAccountId == accountId && !recipe.Hidden);

        if (after is { } cursor)
        {
            rows = rows.Where(recipe =>
                recipe.PublishedAt < cursor.At
                || (recipe.PublishedAt == cursor.At && recipe.RecipeId.CompareTo(cursor.Id) > 0));
        }

        return rows
            .OrderByDescending(recipe => recipe.PublishedAt)
            .ThenBy(recipe => recipe.RecipeId)
            .Take(take)

            // The figures are Community's own, and the average is divided from them in one place (PC-323): the card
            // carries the count and the sum, not an average worked out here.
            .Select(recipe => new ProfileRecipeRecord(
                recipe.RecipeId,
                recipe.Title,
                recipe.Slug,
                recipe.PublishedAt,
                context.RecipeRatingSummaries
                    .Where(summary => summary.RecipeId == recipe.RecipeId)
                    .Select(summary => summary.RatingCount)
                    .FirstOrDefault(),
                context.RecipeRatingSummaries
                    .Where(summary => summary.RecipeId == recipe.RecipeId)
                    .Select(summary => (int)summary.RatingSum)
                    .FirstOrDefault()))
            .ToListAsync(cancellationToken);
    }

    public async Task<List<(RecipeReview Review, string Title, string Slug)>> ReviewPageAsync(
        Guid accountId, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken)
    {
        // Published words only, and only about a recipe that is still public: a recipe that has left the public
        // takes its reviews with it, on a profile as on its own page (PC-333's rule).
        var rows = context.RecipeReviews.AsNoTracking()
            .Where(review => review.AuthorAccountId == accountId && review.PublishedBody != null)
            .Join(
                context.Recipes.AsNoTracking().Where(recipe => !recipe.Hidden),
                review => review.RecipeId,
                recipe => recipe.RecipeId,
                (review, recipe) => new { review, recipe.Title, recipe.Slug });

        if (after is { } cursor)
        {
            rows = rows.Where(row =>
                row.review.PublishedAt < cursor.At
                || (row.review.PublishedAt == cursor.At && row.review.Id.CompareTo(cursor.Id) > 0));
        }

        var page = await rows
            .OrderByDescending(row => row.review.PublishedAt)
            .ThenBy(row => row.review.Id)
            .Take(take)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return [.. page.Select(row => (row.review, row.Title, row.Slug))];
    }

    public async Task<List<(RecipeMadeIt MadeIt, string Title, string Slug)>> MadeItPageAsync(
        Guid accountId, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken)
    {
        var rows = context.RecipeMadeIts.AsNoTracking()
            .Include(madeIt => madeIt.Photos)
            .Where(madeIt => madeIt.AuthorAccountId == accountId && madeIt.PublishedContentVersion != null)
            .Join(
                context.Recipes.AsNoTracking().Where(recipe => !recipe.Hidden),
                madeIt => madeIt.RecipeId,
                recipe => recipe.RecipeId,
                (madeIt, recipe) => new { madeIt, recipe.Title, recipe.Slug });

        if (after is { } cursor)
        {
            rows = rows.Where(row =>
                row.madeIt.PublishedAt < cursor.At
                || (row.madeIt.PublishedAt == cursor.At && row.madeIt.Id.CompareTo(cursor.Id) > 0));
        }

        var page = await rows
            .OrderByDescending(row => row.madeIt.PublishedAt)
            .ThenBy(row => row.madeIt.Id)
            .Take(take)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return [.. page.Select(row => (row.madeIt, row.Title, row.Slug))];
    }

    /// <summary>Media's facts about one picture, from Community's own projection, or null.</summary>
    private async Task<CommunityPictureRecord?> DescribeAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var pictures = await context.Pictures.AsNoTracking()
            .Where(picture => picture.AssetId == assetId)
            .Select(picture => new CommunityPictureRecord(
                picture.AssetId,
                picture.Width,
                picture.Height,
                picture.AltText,
                picture.RightsHolder,
                picture.Attribution,
                context.PictureRenditions.AsNoTracking()
                    .Where(rendition => rendition.AssetId == picture.AssetId)
                    .OrderBy(rendition => rendition.Width)
                    .Select(rendition => new CommunityRenditionRecord(
                        rendition.Id,
                        rendition.Format,
                        rendition.MediaType,
                        rendition.Width,
                        rendition.Height,
                        rendition.ByteSize))
                    .ToList()))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return pictures.Count == 0 ? null : pictures[0];
    }
}
