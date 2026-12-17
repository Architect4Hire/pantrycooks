using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence.Projections;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Managers.MadeIts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Media.Contracts;

namespace PantryCooks.Community.Domain.Data;

/// <summary>
/// The check-ins' EF Core queries and writes, and nothing else (<c>.claude/rules/backend.md</c>). Every transaction
/// they belong in is the data layer's.
/// </summary>
internal interface IMadeItRepository
{
    /// <summary>One account's check-in of one recipe on one day, tracked for a write, or null.</summary>
    Task<RecipeMadeIt?> FindForWriteAsync(
        Guid recipeId, Guid accountId, DateOnly madeOn, CancellationToken cancellationToken);

    /// <summary>One account's check-in of one recipe on one day, untracked, or null.</summary>
    Task<RecipeMadeIt?> FindForAccountAsync(
        Guid recipeId, Guid accountId, DateOnly madeOn, CancellationToken cancellationToken);

    /// <summary>One check-in by its own id, tracked for a write, with its photographs, or null.</summary>
    Task<RecipeMadeIt?> FindByIdAsync(Guid madeItId, CancellationToken cancellationToken);

    /// <summary>How many days this account has said it made this recipe.</summary>
    Task<int> TimesMadeAsync(Guid recipeId, Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// One page of a recipe's published check-ins, most recently published first and then by id; one more than
    /// asked for, so the next cursor is written only when there really is a next page.
    /// </summary>
    /// <param name="recipeId">The recipe.</param>
    /// <param name="after">Where the last page ended.</param>
    /// <param name="take">How many rows.</param>
    /// <param name="hiddenAuthors">
    /// Accounts whose content this reader is not shown (CM-13, RP.3.10); empty for an anonymous reader.
    /// </param>
    /// <param name="cancellationToken">The token.</param>
    Task<List<RecipeMadeIt>> GalleryPageAsync(
        Guid recipeId,
        (DateTimeOffset PublishedAt, Guid Id)? after,
        int take,
        IReadOnlyCollection<Guid> hiddenAuthors,
        CancellationToken cancellationToken);

    /// <summary>Adds a check-in this account did not have for the day. The unique index refuses a second.</summary>
    void Add(RecipeMadeIt madeIt);

    /// <summary>
    /// Moves a recipe's made-it figures by a delta, in one arithmetic <c>UPDATE</c>, and raises its revision.
    /// </summary>
    /// <remarks>
    /// Arithmetic in the database rather than a read, an add and a write, for the reason a rating's is
    /// (<c>IReviewRepository.MoveSummaryAsync</c>): two cooks checking in on one recipe in the same instant would
    /// otherwise each read the same count and write it back over the other. Answers false when there was no row to
    /// move, which the caller takes as "create it".
    /// </remarks>
    Task<bool> MoveMadeItSummaryAsync(
        Guid recipeId, int madeItDelta, int galleryDelta, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// How many check-ins with something to show this account has sent since <paramref name="since"/> (PC-307's
    /// rule).
    /// </summary>
    Task<int> CheckInsSentSinceAsync(Guid accountId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>What a recipe's check-in rows really say: how many, and how many the gallery may show.</summary>
    Task<(int MadeItCount, int GalleryCount)> CountMadeItsFromRowsAsync(
        Guid recipeId, CancellationToken cancellationToken);

    /// <summary>
    /// Applies a moderator's decision to a check-in's content, in the caller's transaction.
    /// </summary>
    /// <remarks>
    /// Answers the recipe and what the decision did to its gallery count, or null when there is nothing to apply: no
    /// such check-in, or content that has changed since the decision was made about it (PC-263's rule).
    /// </remarks>
    Task<(Guid RecipeId, int GalleryDelta)?> ApplyDecisionAsync(
        MadeItDecision decision, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>One check-in as a moderator reads it, with its recipe and its pictures, or null.</summary>
    Task<MadeItSubject?> MadeItSubjectAsync(Guid madeItId, CancellationToken cancellationToken);

    /// <summary>
    /// Clears <paramref name="accountId"/> from every check-in it wrote, keeping every row
    /// (<c>AccountErasure.Anonymize</c>) and taking its unpublished note with it. Answers how many rows lost the
    /// account.
    /// </summary>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>Which account uploaded each of <paramref name="assetIds"/>, and what for (PC-310's rule).</summary>
    Task<Dictionary<Guid, (Guid OwnerAccountId, string Purpose)>> PictureOwnersAsync(
        IReadOnlyList<Guid> assetIds, CancellationToken cancellationToken);

    /// <summary>
    /// Media's facts about the pictures a read names, from Community's own projection: one query for as many as the
    /// read asked about.
    /// </summary>
    Task<Dictionary<Guid, CommunityPictureRecord>> DescribePicturesAsync(
        IReadOnlyList<Guid> assetIds, CancellationToken cancellationToken);

    /// <summary>Writes Community's projection of one ready picture, in the caller's transaction.</summary>
    Task ProjectPictureAsync(CommunityPictureUpdate update, CancellationToken cancellationToken);

    /// <summary>Whether this account's pictures have been erased, so nothing of theirs may be projected (PC-101).</summary>
    Task<bool> IsAccountErasedAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the account's tombstone, so every projection path refuses from now on. Written before anything is
    /// deleted: a picture already in flight must find it rather than race the deletion (PC-101).
    /// </summary>
    Task TombstoneAccountAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Every picture the projection holds for an account, so one pass can erase exactly those.</summary>
    Task<IReadOnlyList<Guid>> ListPictureIdsOfAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Takes the named pictures off every check-in that showed them and deletes their projected rows. Answers the
    /// recipes whose gallery lost its last picture of a check-in, so their figures can be put right.
    /// </summary>
    Task<(int Erased, IReadOnlyList<Guid> EmptiedRecipeIds)> ErasePicturesAsync(
        IReadOnlyList<Guid> assetIds, DateTimeOffset now, CancellationToken cancellationToken);
}

internal sealed class MadeItRepository(CommunityDbContext context) : IMadeItRepository
{
    public Task<RecipeMadeIt?> FindForWriteAsync(
        Guid recipeId, Guid accountId, DateOnly madeOn, CancellationToken cancellationToken) =>
        context.RecipeMadeIts
            .Include(madeIt => madeIt.Photos)
            .SingleOrDefaultAsync(
                madeIt => madeIt.RecipeId == recipeId
                    && madeIt.AuthorAccountId == accountId
                    && madeIt.MadeOn == madeOn,
                cancellationToken);

    public Task<RecipeMadeIt?> FindForAccountAsync(
        Guid recipeId, Guid accountId, DateOnly madeOn, CancellationToken cancellationToken) =>
        context.RecipeMadeIts.AsNoTracking()
            .Include(madeIt => madeIt.Photos)
            .SingleOrDefaultAsync(
                madeIt => madeIt.RecipeId == recipeId
                    && madeIt.AuthorAccountId == accountId
                    && madeIt.MadeOn == madeOn,
                cancellationToken);

    public Task<RecipeMadeIt?> FindByIdAsync(Guid madeItId, CancellationToken cancellationToken) =>
        context.RecipeMadeIts
            .Include(madeIt => madeIt.Photos)
            .SingleOrDefaultAsync(madeIt => madeIt.Id == madeItId, cancellationToken);

    public Task<int> TimesMadeAsync(Guid recipeId, Guid accountId, CancellationToken cancellationToken) =>
        context.RecipeMadeIts.AsNoTracking()
            .CountAsync(
                madeIt => madeIt.RecipeId == recipeId && madeIt.AuthorAccountId == accountId, cancellationToken);

    public Task<List<RecipeMadeIt>> GalleryPageAsync(
        Guid recipeId,
        (DateTimeOffset PublishedAt, Guid Id)? after,
        int take,
        IReadOnlyCollection<Guid> hiddenAuthors,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hiddenAuthors);

        // Published content only: a check-in waiting for a moderator, one refused and a bare check-in with nothing
        // to show are none of the public's business (.claude/rules/community.md).
        var rows = context.RecipeMadeIts.AsNoTracking()
            .Include(madeIt => madeIt.Photos)
            .Where(madeIt => madeIt.RecipeId == recipeId && madeIt.PublishedContentVersion != null);

        if (hiddenAuthors.Count > 0)
        {
            // A block takes the card out of this reader's gallery, and leaves both of the recipe's made-it figures
            // alone: they are facts about the recipe (PC-340, PC-359). A card whose author has been deleted names
            // nobody and stays.
            rows = rows.Where(madeIt =>
                madeIt.AuthorAccountId == null || !hiddenAuthors.Contains(madeIt.AuthorAccountId.Value));
        }

        if (after is { } cursor)
        {
            rows = rows.Where(madeIt =>
                madeIt.PublishedAt < cursor.PublishedAt
                || (madeIt.PublishedAt == cursor.PublishedAt && madeIt.Id.CompareTo(cursor.Id) > 0));
        }

        return rows
            .OrderByDescending(madeIt => madeIt.PublishedAt)
            .ThenBy(madeIt => madeIt.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public void Add(RecipeMadeIt madeIt) => context.RecipeMadeIts.Add(madeIt);

    public async Task<bool> MoveMadeItSummaryAsync(
        Guid recipeId, int madeItDelta, int galleryDelta, DateTimeOffset now, CancellationToken cancellationToken) =>
        await context.RecipeRatingSummaries
            .Where(summary => summary.RecipeId == recipeId)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(summary => summary.MadeItCount, summary => summary.MadeItCount + madeItDelta)
                    .SetProperty(
                        summary => summary.MadeItGalleryCount,
                        summary => summary.MadeItGalleryCount + galleryDelta)
                    .SetProperty(summary => summary.Revision, summary => summary.Revision + 1)
                    .SetProperty(summary => summary.UpdatedAt, now),
                cancellationToken)
            .ConfigureAwait(false) > 0;

    public Task<int> CheckInsSentSinceAsync(
        Guid accountId, DateTimeOffset since, CancellationToken cancellationToken) =>
        // The queue's own rows: one per time this account sent a check-in's content to be judged, which is what the
        // allowance is about. A bare check-in writes none (PC-336).
        context.ModerationItems.AsNoTracking().CountAsync(
            item => item.AuthorAccountId == accountId
                && item.Kind == ModerationKinds.MadeIt
                && item.QueuedAt >= since,
            cancellationToken);

    public async Task<(int MadeItCount, int GalleryCount)> CountMadeItsFromRowsAsync(
        Guid recipeId, CancellationToken cancellationToken)
    {
        // From the rows themselves: this is the figure the incremental arithmetic is checked against, so it may not
        // be derived from the summary it is checking.
        var counted = await context.RecipeMadeIts.AsNoTracking()
            .Where(madeIt => madeIt.RecipeId == recipeId)
            .GroupBy(madeIt => 1)
            .Select(group => new
            {
                MadeItCount = group.Count(),
                GalleryCount = group.Count(madeIt => madeIt.PublishedContentVersion != null),
            })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return counted is null ? (0, 0) : (counted.MadeItCount, counted.GalleryCount);
    }

    public async Task<(Guid RecipeId, int GalleryDelta)?> ApplyDecisionAsync(
        MadeItDecision decision, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);

        var madeIt = await context.RecipeMadeIts
            .Include(row => row.Photos)
            .SingleOrDefaultAsync(row => row.Id == decision.MadeItId, cancellationToken)
            .ConfigureAwait(false);

        // The decision is about one reading of the content: the one in hand, or the one the gallery is showing, which
        // a report puts in front of a moderator again (CM-13, RP.3.10). Usually they are the same reading.
        var isCurrent = madeIt is not null && madeIt.ContentVersion == decision.ContentVersion;
        var isPublished = madeIt?.PublishedContentVersion == decision.ContentVersion;

        if (madeIt is null || (!isCurrent && !isPublished))
        {
            // The author has changed the note or the photographs since: the decision was about a reading that is no
            // longer either the one in hand or the one in the gallery, and the new one is already waiting for a
            // decision of its own.
            return null;
        }

        var publishedBefore = madeIt.PublishedContentVersion is not null;

        if (isCurrent)
        {
            madeIt.ContentState = decision.ContentState;
            madeIt.ContentReason = decision.Reason;
        }

        madeIt.UpdatedAt = now;
        madeIt.Version++;

        if (decision.Publish && isCurrent)
        {
            madeIt.PublishedNote = madeIt.Note;
            madeIt.PublishedContentVersion = madeIt.ContentVersion;
            madeIt.PublishedAt = now;

            // Every photograph of this reading becomes one the gallery may draw. A picture the author removed has no
            // row at all, so nothing passed here was not in front of the moderator.
            foreach (var photo in madeIt.Photos)
            {
                photo.PublishedContentVersion = madeIt.ContentVersion;
            }
        }

        // Anything but an approval takes down the reading it was taken about, and only that reading: deciding about
        // an edit leaves the passed card in the gallery (RC-11's rule, PC-341), and deciding against the reading the
        // gallery is showing — which only a report brings about — takes the note and every photograph of it off the
        // page (PC-358, PC-362). The rows stay: the check-in is still in MadeItCount, because the cook did make it.
        if (decision.Withdraw && isPublished)
        {
            madeIt.PublishedNote = null;
            madeIt.PublishedContentVersion = null;

            foreach (var photo in madeIt.Photos)
            {
                if (photo.PublishedContentVersion == decision.ContentVersion)
                {
                    photo.PublishedContentVersion = null;
                }
            }
        }

        var publishedAfter = madeIt.PublishedContentVersion is not null;

        return (madeIt.RecipeId, (publishedAfter ? 1 : 0) - (publishedBefore ? 1 : 0));
    }

    public async Task<MadeItSubject?> MadeItSubjectAsync(Guid madeItId, CancellationToken cancellationToken)
    {
        var found = await context.RecipeMadeIts.AsNoTracking()
            .Include(madeIt => madeIt.Photos)
            .SingleOrDefaultAsync(madeIt => madeIt.Id == madeItId, cancellationToken)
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

        // Every photograph of the reading being judged, which is the one in hand and not the one that was passed
        // before it: a moderator decides about what is in front of them.
        var assetIds = found.Photos.OrderBy(photo => photo.Position).Select(photo => photo.AssetId).ToList();
        var pictures = await DescribePicturesAsync(assetIds, cancellationToken).ConfigureAwait(false);

        return new MadeItSubject(
            found.Id,
            found.Note,
            found.ContentState,
            found.MadeOn,
            found.RecipeId,
            string.IsNullOrEmpty(recipe?.Title) ? null : recipe.Title,
            string.IsNullOrEmpty(recipe?.Slug) ? null : recipe.Slug,
            [.. assetIds.Where(pictures.ContainsKey).Select(assetId => pictures[assetId])]);
    }

    public Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        // The row stays and loses whom it names: a check-in is published content, and taking one out of a recipe's
        // count because its author left would move a figure nobody changed their mind about (PC-137's rule).
        //
        // Its **unpublished** note goes with the account, as an unpublished review's words do (PC-334) and as an
        // unpublished community draft goes with its author (PC-308): a note nobody has passed is one nobody may ever
        // read, and one whose author is gone is a note nobody can fix or publish. The note a moderator did pass
        // stays, because it is public content and the gallery it is in outlives its author; the moderator's reason
        // goes with the words it was about.
        //
        // The photographs are Media's and go with the account there, which reaches this projection as its own sweep
        // (ErasePicturesAsync): a check-in keeps its words and loses its pictures rather than pointing at nothing.
        context.RecipeMadeIts
            .Where(madeIt => madeIt.AuthorAccountId == accountId)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(madeIt => madeIt.AuthorAccountId, (Guid?)null)
                    .SetProperty(madeIt => madeIt.Note, madeIt => madeIt.PublishedNote)
                    .SetProperty(
                        madeIt => madeIt.ContentVersion,
                        madeIt => madeIt.PublishedContentVersion ?? 0)
                    .SetProperty(madeIt => madeIt.ContentReason, (string?)null)
                    .SetProperty(
                        madeIt => madeIt.ContentState,
                        madeIt => madeIt.PublishedContentVersion == null
                            ? MadeItContentStates.None
                            : MadeItContentStates.Published),
                cancellationToken);

    public async Task<Dictionary<Guid, (Guid OwnerAccountId, string Purpose)>> PictureOwnersAsync(
        IReadOnlyList<Guid> assetIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assetIds);

        if (assetIds.Count == 0)
        {
            return [];
        }

        var known = await context.Pictures.AsNoTracking()
            .Where(picture => assetIds.Contains(picture.AssetId))
            .Select(picture => new { picture.AssetId, picture.OwnerAccountId, picture.Purpose })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return known.ToDictionary(
            picture => picture.AssetId, picture => (picture.OwnerAccountId, picture.Purpose));
    }

    public async Task<Dictionary<Guid, CommunityPictureRecord>> DescribePicturesAsync(
        IReadOnlyList<Guid> assetIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assetIds);

        if (assetIds.Count == 0)
        {
            return [];
        }

        var pictures = await context.Pictures.AsNoTracking()
            .Where(picture => assetIds.Contains(picture.AssetId))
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

        return pictures.ToDictionary(picture => picture.AssetId);
    }

    public async Task ProjectPictureAsync(CommunityPictureUpdate update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);

        var picture = update.Picture;

        var existing = await context.Pictures
            .Include(row => row.Renditions)
            .SingleOrDefaultAsync(row => row.AssetId == picture.AssetId, cancellationToken).ConfigureAwait(false);

        // Older than what the projection holds, or the same delivery again: nothing to apply
        // (.claude/rules/messaging.md, "Consuming"; ProjectionGuard is that rule).
        if (!ProjectionGuard.IsNewer(existing?.ObservedAt, update.OccurredAt))
        {
            return;
        }

        if (existing is null)
        {
            existing = new CommunityPicture { AssetId = picture.AssetId };
            context.Pictures.Add(existing);
        }
        else
        {
            context.PictureRenditions.RemoveRange(existing.Renditions);
        }

        existing.AssetVersionId = picture.AssetVersionId;
        existing.OwnerAccountId = update.OwnerAccountId;
        existing.Purpose = picture.Purpose;
        existing.Width = picture.Width;
        existing.Height = picture.Height;
        existing.AltText = picture.AltText;
        existing.RightsHolder = picture.RightsHolder;
        existing.Attribution = picture.Attribution;
        existing.ReadyAt = picture.ReadyAt;
        existing.ObservedAt = update.OccurredAt;

        foreach (var rendition in picture.Renditions)
        {
            context.PictureRenditions.Add(new CommunityPictureRendition
            {
                Id = rendition.Id,
                AssetId = picture.AssetId,
                Format = rendition.Format,
                MediaType = rendition.MediaType,
                Width = rendition.Width,
                Height = rendition.Height,
                ByteSize = rendition.ByteSize,
            });
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> IsAccountErasedAsync(Guid accountId, CancellationToken cancellationToken) =>
        context.AccountErasures.AsNoTracking().AnyAsync(row => row.AccountId == accountId, cancellationToken);

    public async Task TombstoneAccountAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await context.AccountErasures
            .AnyAsync(row => row.AccountId == accountId, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        context.AccountErasures.Add(new CommunityAccountErasure { AccountId = accountId, ErasedAt = now });
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Guid>> ListPictureIdsOfAsync(Guid accountId, CancellationToken cancellationToken) =>
        await context.Pictures.AsNoTracking()
            .Where(picture => picture.OwnerAccountId == accountId)
            .Select(picture => picture.AssetId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<(int Erased, IReadOnlyList<Guid> EmptiedRecipeIds)> ErasePicturesAsync(
        IReadOnlyList<Guid> assetIds, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assetIds);

        if (assetIds.Count == 0)
        {
            return (0, []);
        }

        // The check-ins that showed them first, so none is left naming a picture this schema no longer holds. Media
        // has deleted the bytes, so the alternative is a gallery with a broken photograph and a credit for somebody
        // who asked to be forgotten (PC-101's rule).
        var showing = await context.RecipeMadeItPhotos
            .Where(photo => assetIds.Contains(photo.AssetId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var touched = showing.Select(photo => photo.MadeItId).Distinct().ToList();
        context.RecipeMadeItPhotos.RemoveRange(showing);

        var pictures = await context.Pictures
            .Where(picture => assetIds.Contains(picture.AssetId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        context.Pictures.RemoveRange(pictures);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // A check-in that is left with no note and no picture shows nothing, so it leaves the gallery and the
        // recipe's gallery count with it: a row in the gallery with nothing in it is a blank card.
        var emptied = await context.RecipeMadeIts
            .Where(madeIt => touched.Contains(madeIt.Id)
                && madeIt.PublishedContentVersion != null
                && madeIt.PublishedNote == null
                && !madeIt.Photos.Any())
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        foreach (var madeIt in emptied)
        {
            madeIt.PublishedNote = null;
            madeIt.PublishedContentVersion = null;
            madeIt.PublishedAt = null;
            madeIt.ContentState = MadeItContentStates.None;
            madeIt.UpdatedAt = now;
            madeIt.Version++;
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return (pictures.Count, [.. emptied.Select(madeIt => madeIt.RecipeId).Distinct()]);
    }
}

/// <summary>
/// What a check-in's photographs may be, as Media published them (CM-04, RP.3.8): a picture is shown on a check-in
/// only when it was uploaded for a review's photograph.
/// </summary>
/// <remarks>
/// A recipe's own photograph is its author's, and a profile picture is a face; neither is a picture of this dish. The
/// purpose is Media's published vocabulary, so Community reads it off its own projection rather than deciding
/// anything about the bytes.
/// </remarks>
internal static class MadeItPicturePurpose
{
    public static bool IsAllowed(string purpose) =>
        string.Equals(purpose, MediaPurposes.ReviewPhoto, StringComparison.Ordinal);
}

/// <summary>
/// What Community's projection of <c>Media.MediaReady</c> keeps at all: the purposes Community itself draws.
/// </summary>
/// <remarks>
/// Two — a check-in's photograph (RP.3.8) and a profile's picture (RP.3.9). A recipe's own photograph is Recipes'
/// to draw, and a copy of it here would be rows nothing reads and an account's deletion still has to find
/// (PC-342's reasoning, now that Community draws two things rather than one). Keeping a picture is not the same
/// question as letting a feature name one: a face is not a picture of a dish, so each feature has its own gate above
/// this.
/// </remarks>
internal static class CommunityPicturePurposes
{
    public static bool IsProjected(string purpose) =>
        string.Equals(purpose, MediaPurposes.ReviewPhoto, StringComparison.Ordinal)
        || string.Equals(purpose, MediaPurposes.ProfilePhoto, StringComparison.Ordinal);
}
