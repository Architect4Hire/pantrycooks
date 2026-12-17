using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Managers.MadeIts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Profiles;
using PantryCooks.Community.Domain.Managers.Reviews;
using AiContracts = PantryCooks.Ai.Contracts;

namespace PantryCooks.Community.Domain.Data;

/// <summary>
/// The check-ins' complete persistence operations, and the transactions they belong in (CM-04, RP.3.8).
/// </summary>
/// <remarks>
/// A check-in writes as many as five things at once — the row, its photographs, the recipe's figures, the queue item
/// its note and pictures are judged as, and the command asking for that item to be scored. All of it or none of it: a
/// count moved without its photographs would show a gallery card with nothing in it, and a queue item written without
/// its check-in would be a question about nothing.
/// </remarks>
internal interface IMadeItDataLayer
{
    /// <summary>
    /// A recipe's made-it figures and one page of its gallery, or nothing at all when the recipe is not public.
    /// </summary>
    Task<(RecipeRatingSummary? Summary, List<RecipeMadeIt> MadeIts,
        Dictionary<Guid, CommunityPictureRecord> Pictures,
        Dictionary<Guid, CommunityProfile> Bylines)> ReadGalleryAsync(
            Guid recipeId, (DateTimeOffset PublishedAt, Guid Id)? after, int take, Guid? viewerAccountId,
            CancellationToken cancellationToken);

    /// <summary>One account's own check-in of one recipe for a day, with the recipe's figures beside it.</summary>
    Task<(RecipeMadeIt? MadeIt, int TimesMade, RecipeRatingSummary? Summary,
        Dictionary<Guid, CommunityPictureRecord> Pictures)> ReadForAccountAsync(
            Guid recipeId, Guid accountId, DateOnly madeOn, CancellationToken cancellationToken);

    /// <summary>
    /// Writes one account's check-in of one recipe for today, replacing whatever it had: the row, its photographs,
    /// the figures, and — when the content changed — the queue item a moderator judges it as and the command to score
    /// it.
    /// </summary>
    Task<MadeItWriteResult> WriteAsync(MadeItWrite write, CancellationToken cancellationToken);

    /// <summary>The day the server is in, which is the day a check-in is for.</summary>
    DateOnly Today();

    /// <summary>
    /// One pass of the nightly reconciliation of a recipe's made-it figures, in the caller's transaction: what the
    /// rows say, so the pass that recounts the ratings recounts these too.
    /// </summary>
    Task<(int MadeItCount, int GalleryCount)> CountMadeItsFromRowsAsync(
        Guid recipeId, CancellationToken cancellationToken);

    /// <summary>Applies one <c>Media.MediaReady.v1</c> to Community's projection; false when nothing was kept.</summary>
    Task<bool> ProjectPictureAsync(CommunityPictureUpdate update, CancellationToken cancellationToken);

    /// <summary>
    /// Community's part of an account's deletion for the check-ins and the pictures: the tombstone, the pictures and
    /// the check-ins that showed them, and the author key off every check-in. Answers how many rows changed.
    /// </summary>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class MadeItDataLayer(
    CommunityDbContext context,
    IMadeItRepository madeIts,
    IReviewRepository reviews,
    IProfileRepository profiles,
    IBlockRepository blocks,
    IModerationRepository items,
    IOutbox outbox,
    IOptions<CommunityModerationOptions> moderation,
    IOptions<CommunityMadeItOptions> options,
    IClock clock) : IMadeItDataLayer
{
    public DateOnly Today() => DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

    public async Task<(RecipeRatingSummary? Summary, List<RecipeMadeIt> MadeIts,
        Dictionary<Guid, CommunityPictureRecord> Pictures,
        Dictionary<Guid, CommunityProfile> Bylines)> ReadGalleryAsync(
            Guid recipeId, (DateTimeOffset PublishedAt, Guid Id)? after, int take, Guid? viewerAccountId,
            CancellationToken cancellationToken)
    {
        // A recipe that has left the public takes its gallery with it: hidden content answers nothing publicly
        // (.claude/rules/community.md), and its own page is a 404, so its photographs and its count are not a way
        // round that (PC-333's rule, applied here). They are not deleted — a recipe published again has its
        // check-ins rather than having lost them.
        if (await reviews.FindRecipeAsync(recipeId, cancellationToken).ConfigureAwait(false) is { Hidden: true })
        {
            return (null, [], [], []);
        }

        var summary = await reviews.FindSummaryAsync(recipeId, cancellationToken).ConfigureAwait(false);

        // Whose cards this reader is not shown, asked once for the page (CM-13, RP.3.10); empty for an anonymous
        // reader, which is every server-rendered page.
        var hidden = viewerAccountId is { } viewer
            ? await blocks.HiddenFromAsync(viewer, cancellationToken).ConfigureAwait(false)
            : [];

        var page = await madeIts
            .GalleryPageAsync(recipeId, after, take, hidden, cancellationToken)
            .ConfigureAwait(false);

        // One query for every picture on the page, rather than one per check-in.
        var pictures = await madeIts
            .DescribePicturesAsync(
                [.. page.SelectMany(MadeItMapping.PublishedPhotos).Distinct()], cancellationToken)
            .ConfigureAwait(false);

        // And one query for every byline on the page, rather than one per check-in (CM-08, RP.3.9). Only an author
        // with a published profile is named; every other card shows the day, the note and the photographs, as every
        // card did before profiles existed (PC-329).
        var bylines = await profiles
            .BylinesAsync(
                [.. page.Where(madeIt => madeIt.AuthorAccountId != null)
                    .Select(madeIt => madeIt.AuthorAccountId!.Value)
                    .Distinct()],
                cancellationToken)
            .ConfigureAwait(false);

        return (summary, page, pictures, bylines);
    }

    public async Task<(RecipeMadeIt? MadeIt, int TimesMade, RecipeRatingSummary? Summary,
        Dictionary<Guid, CommunityPictureRecord> Pictures)> ReadForAccountAsync(
            Guid recipeId, Guid accountId, DateOnly madeOn, CancellationToken cancellationToken)
    {
        var madeIt = await madeIts
            .FindForAccountAsync(recipeId, accountId, madeOn, cancellationToken).ConfigureAwait(false);

        var pictures = madeIt is null
            ? []
            : await madeIts
                .DescribePicturesAsync(
                    [.. madeIt.Photos.Select(photo => photo.AssetId)], cancellationToken)
                .ConfigureAwait(false);

        return (
            madeIt,
            await madeIts.TimesMadeAsync(recipeId, accountId, cancellationToken).ConfigureAwait(false),
            await reviews.FindSummaryAsync(recipeId, cancellationToken).ConfigureAwait(false),
            pictures);
    }

    public Task<(int MadeItCount, int GalleryCount)> CountMadeItsFromRowsAsync(
        Guid recipeId, CancellationToken cancellationToken) =>
        madeIts.CountMadeItsFromRowsAsync(recipeId, cancellationToken);

    public async Task<MadeItWriteResult> WriteAsync(MadeItWrite write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);

        try
        {
            return await WriteOnceAsync(write, cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Two requests raced to write this account's first check-in of this recipe today, and the unique index
            // refused the second — which is exactly what it is for (one per account per recipe per day, in the
            // database). The loser is not an error: run the whole write again, and this time it finds the row and
            // replaces it.
            context.ChangeTracker.Clear();
            return await WriteOnceAsync(write, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<MadeItWriteResult> WriteOnceAsync(MadeItWrite write, CancellationToken cancellationToken)
    {
        var result = new MadeItWriteResult(MadeItWriteOutcome.UnknownRecipe);

        await InTransactionAsync(async ct =>
        {
            var recipe = await reviews.FindRecipeAsync(write.RecipeId, ct).ConfigureAwait(false);
            if (recipe is null || recipe.Hidden)
            {
                // A recipe that is not public takes no check-in: without this, photographs of any id at all would
                // reach the moderators' queue (PC-327's rule).
                result = new MadeItWriteResult(MadeItWriteOutcome.UnknownRecipe);
                return false;
            }

            // Every picture must be ready, this account's own, and uploaded for a review's photograph. Read inside
            // the write, against Community's own projection of Media.MediaReady, so a picture erased between the
            // check and the write cannot be named (PC-310's rule, applied here).
            if (await RefusedPictureAsync(write, ct).ConfigureAwait(false) is { } refused)
            {
                result = new MadeItWriteResult(MadeItWriteOutcome.PictureNotReady, refused);
                return false;
            }

            var now = clock.UtcNow;
            var madeOn = Today();
            var held = await madeIts
                .FindForWriteAsync(write.RecipeId, write.AccountId, madeOn, ct).ConfigureAwait(false);

            var contentChanged = ContentChanged(held, write);

            // Only content that is new to the moderators counts against the allowance, and the count is read inside
            // the write so two requests cannot each see the last one free (PC-307's rule).
            if (contentChanged && HasContent(write))
            {
                var sent = await madeIts
                    .CheckInsSentSinceAsync(write.AccountId, now.AddDays(-1), ct)
                    .ConfigureAwait(false);

                if (sent >= Math.Max(1, options.Value.MaxCheckInsADay))
                {
                    result = new MadeItWriteResult(MadeItWriteOutcome.TooManyCheckIns);
                    return false;
                }
            }

            var publishedBefore = held?.PublishedContentVersion is not null;

            var madeIt = held;
            if (madeIt is null)
            {
                madeIt = new RecipeMadeIt
                {
                    Id = Guid.CreateVersion7(now),
                    RecipeId = write.RecipeId,
                    AuthorAccountId = write.AccountId,
                    MadeOn = madeOn,
                    ContentState = MadeItContentStates.None,
                    CreatedAt = now,
                    UpdatedAt = now,
                    Version = 1,
                };

                madeIts.Add(madeIt);
            }
            else
            {
                madeIt.UpdatedAt = now;
                madeIt.Version++;
            }

            if (contentChanged)
            {
                madeIt.Note = write.Note;
                madeIt.ContentReason = null;
                madeIt.ContentVersion++;

                WritePhotos(madeIt, write.PhotoAssetIds);

                if (HasContent(write))
                {
                    // A new reading of the content, which is what the queue item is about. What a moderator already
                    // passed stays in the gallery meanwhile (RC-11's rule, PC-325): an edit is never a way to take
                    // approved content down without a decision.
                    madeIt.ContentState = MadeItContentStates.Pending;
                }
                else
                {
                    // The author cleared their own note and photographs. Nothing is waiting and nothing is in the
                    // gallery: taking down what you showed yourself needs no moderator, and the check-in still counts.
                    madeIt.ContentState = MadeItContentStates.None;
                    madeIt.PublishedNote = null;
                    madeIt.PublishedContentVersion = null;
                    madeIt.PublishedAt = null;
                }
            }

            await context.SaveChangesAsync(ct).ConfigureAwait(false);

            if (contentChanged)
            {
                // Whatever is waiting is waiting on content that no longer exists. One check-in is never two rows a
                // moderator has to judge, and a decision about an older reading would publish nothing and say so to
                // nobody (PC-335's rule, applied here).
                await items
                    .WithdrawPendingAsync(ModerationKinds.MadeIt, madeIt.Id, ct)
                    .ConfigureAwait(false);

                if (HasContent(write))
                {
                    await QueueContentAsync(madeIt, recipe.Title, now, ct).ConfigureAwait(false);
                }
            }

            var publishedAfter = madeIt.PublishedContentVersion is not null;
            var madeItDelta = held is null ? 1 : 0;
            var galleryDelta = (publishedAfter ? 1 : 0) - (publishedBefore ? 1 : 0);

            if (madeItDelta != 0 || galleryDelta != 0)
            {
                await MoveFiguresAsync(write.RecipeId, madeItDelta, galleryDelta, now, ct).ConfigureAwait(false);
            }

            result = new MadeItWriteResult(MadeItWriteOutcome.Written);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return result;
    }

    /// <summary>
    /// The first picture this write may not name, or null when every one is ready, this account's own and a review's
    /// photograph. The same answer for all three, so no route tells whose pictures exist (PC-310's rule).
    /// </summary>
    private async Task<Guid?> RefusedPictureAsync(MadeItWrite write, CancellationToken cancellationToken)
    {
        if (write.PhotoAssetIds.Count == 0)
        {
            return null;
        }

        var owners = await madeIts
            .PictureOwnersAsync([.. write.PhotoAssetIds.Distinct()], cancellationToken)
            .ConfigureAwait(false);

        foreach (var assetId in write.PhotoAssetIds)
        {
            if (!owners.TryGetValue(assetId, out var picture)
                || picture.OwnerAccountId != write.AccountId
                || !MadeItPicturePurpose.IsAllowed(picture.Purpose))
            {
                return assetId;
            }
        }

        return null;
    }

    /// <summary>Whether the note or the photographs differ from what the check-in already holds.</summary>
    private static bool ContentChanged(RecipeMadeIt? held, MadeItWrite write)
    {
        if (held is null)
        {
            return HasContent(write);
        }

        if (!string.Equals(held.Note, write.Note, StringComparison.Ordinal))
        {
            return true;
        }

        var before = held.Photos.OrderBy(photo => photo.Position).Select(photo => photo.AssetId).ToList();

        // Order counts: a cook who reorders their photographs has changed what the gallery shows.
        return !before.SequenceEqual(write.PhotoAssetIds);
    }

    private static bool HasContent(MadeItWrite write) =>
        write.Note is not null || write.PhotoAssetIds.Count > 0;

    /// <summary>
    /// Replaces a check-in's photographs with the ones named, in the order named. A picture that was already there
    /// keeps the reading it was passed in, so an edit that only reorders does not take the gallery's pictures down
    /// while the new order waits.
    /// </summary>
    private void WritePhotos(RecipeMadeIt madeIt, IReadOnlyList<Guid> assetIds)
    {
        var held = madeIt.Photos.ToDictionary(photo => photo.AssetId);

        foreach (var photo in madeIt.Photos.Where(photo => !assetIds.Contains(photo.AssetId)).ToList())
        {
            // A picture the author took off the check-in. Its row goes, so nothing passed before can come back.
            madeIt.Photos.Remove(photo);
            context.RecipeMadeItPhotos.Remove(photo);
        }

        for (var position = 0; position < assetIds.Count; position++)
        {
            if (held.TryGetValue(assetIds[position], out var existing))
            {
                existing.Position = position;
                continue;
            }

            var added = new RecipeMadeItPhoto
            {
                Id = Guid.CreateVersion7(clock.UtcNow),
                MadeItId = madeIt.Id,
                AssetId = assetIds[position],
                Position = position,
            };

            madeIt.Photos.Add(added);
        }
    }

    /// <summary>
    /// Puts a check-in's note and photographs in the moderation queue and, where this deployment scores, asks the AI
    /// service to read them — in the check-in's own transaction, as a review's intake is (RP.3.4, PC-326).
    /// </summary>
    private async Task QueueContentAsync(
        RecipeMadeIt madeIt, string recipeTitle, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var scoring = ModerationScoring.RequestFor(moderation.Value, now);

        var intake = new ModerationIntake(
            ModerationKinds.MadeIt,
            ModerationSubjectServices.Community,
            madeIt.Id,
            madeIt.ContentVersion,
            madeIt.AuthorAccountId,

            // What the queue's row shows: the note's opening, or what the pictures are of. The moderators' detail
            // read carries the whole note and draws every picture, because Community owns both and reads them
            // without calling anybody (PC-259).
            ModerationMadeItTitles.For(madeIt.Note, madeIt.Photos.Count, recipeTitle),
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
    /// Moves a recipe's made-it figures by a delta, in the caller's transaction.
    /// </summary>
    /// <remarks>
    /// <b>Nothing is published.</b> A check-in moves no figure any other service holds: Search draws a card's stars
    /// from <c>Community.RecipeRatingChanged</c> and holds no made-it count, and the recipe page reads Community's
    /// own answer when it renders. The "Most made" sort waits for the prompt that adds it (RP.3.8, the owner's
    /// decision), and it is the change that gives this figure a consumer that will announce it.
    /// </remarks>
    private async Task MoveFiguresAsync(
        Guid recipeId, int madeItDelta, int galleryDelta, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await madeIts
                .MoveMadeItSummaryAsync(recipeId, madeItDelta, galleryDelta, now, cancellationToken)
                .ConfigureAwait(false))
        {
            return;
        }

        // The recipe has no figures row at all — nobody has rated it and nobody has made it. This is that row.
        reviews.AddSummary(new RecipeRatingSummary
        {
            RecipeId = recipeId,
            MadeItCount = Math.Max(madeItDelta, 0),
            MadeItGalleryCount = Math.Max(galleryDelta, 0),
            Revision = 1,
            UpdatedAt = now,
        });

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> ProjectPictureAsync(
        CommunityPictureUpdate update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);

        // The account's pictures have already been erased: this one arrived too late and nothing of it is kept
        // (PC-101's rule). Checked before the write and inside the caller's transaction, so a picture racing the
        // deletion finds the tombstone the deletion committed first.
        if (await madeIts
                .IsAccountErasedAsync(update.OwnerAccountId, cancellationToken)
                .ConfigureAwait(false))
        {
            return false;
        }

        await madeIts.ProjectPictureAsync(update, cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <remarks>
    /// <para>
    /// The tombstone is written before the pictures are swept, and the whole erasure commits as one with Community's
    /// answer to Identity — the consumer host has the transaction open and writes its inbox row in it. So a
    /// <c>MediaReady</c> that commits after this is refused by <see cref="ProjectPictureAsync"/>, and one that was
    /// already in flight either commits before the sweep and is swept, or commits after it and finds the tombstone.
    /// Neither can put a deleted account's photograph back (PC-101's rule).
    /// </para>
    /// </remarks>
    public async Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        await madeIts.TombstoneAccountAsync(accountId, clock.UtcNow, cancellationToken).ConfigureAwait(false);

        var erased = 0;
        var emptied = new HashSet<Guid>();

        var assetIds = await madeIts.ListPictureIdsOfAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (assetIds.Count > 0)
        {
            var (count, emptiedRecipeIds) = await madeIts
                .ErasePicturesAsync(assetIds, clock.UtcNow, cancellationToken)
                .ConfigureAwait(false);

            erased += count;
            foreach (var recipeId in emptiedRecipeIds)
            {
                emptied.Add(recipeId);
            }
        }

        // Its check-ins stay and lose their author (PC-137's rule); the unpublished note goes with them.
        erased += await madeIts.EraseAccountAsync(accountId, cancellationToken).ConfigureAwait(false);

        // And the recipes whose gallery lost a card are counted again from their own rows, because a figure that
        // disagrees with the gallery it describes is the drift the nightly pass exists to catch.
        foreach (var recipeId in emptied)
        {
            var (madeItCount, galleryCount) = await madeIts
                .CountMadeItsFromRowsAsync(recipeId, cancellationToken)
                .ConfigureAwait(false);

            await SetFiguresAsync(recipeId, madeItCount, galleryCount, cancellationToken).ConfigureAwait(false);
        }

        return erased;
    }

    /// <summary>Puts one recipe's made-it figures to what its rows say, in the caller's transaction.</summary>
    private async Task SetFiguresAsync(
        Guid recipeId, int madeItCount, int galleryCount, CancellationToken cancellationToken)
    {
        var summary = await reviews.FindSummaryForWriteAsync(recipeId, cancellationToken).ConfigureAwait(false);
        if (summary is null)
        {
            return;
        }

        summary.MadeItCount = madeItCount;
        summary.MadeItGalleryCount = galleryCount;
        summary.Revision++;
        summary.UpdatedAt = clock.UtcNow;

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs <paramref name="work"/> in one transaction, rolling back and clearing what it tracked when it answers
    /// false — which is what makes a refused write write nothing and publish nothing.
    /// </summary>
    /// <remarks>
    /// A consumer host has already opened one when it runs a handler, and the handler's inbox row belongs in it, so
    /// the work joins that transaction rather than starting a second (<c>ReviewDataLayer</c>'s own rule).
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
