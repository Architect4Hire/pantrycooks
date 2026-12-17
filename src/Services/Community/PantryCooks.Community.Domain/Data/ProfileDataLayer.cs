using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Managers.MadeIts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Profiles;
using PantryCooks.Community.Domain.Managers.Reviews;
using PantryCooks.Media.Contracts;
using AiContracts = PantryCooks.Ai.Contracts;

namespace PantryCooks.Community.Domain.Data;

/// <summary>
/// The profiles' complete persistence operations, and the transactions they belong in (CM-08, RP.3.9).
/// </summary>
/// <remarks>
/// A profile write touches three things at once — the row, the queue item its card is judged as, and the command
/// asking for that item to be scored. All of it or none of it: a card written without its queue item would be a page
/// waiting for a decision nobody was ever asked for, and an item written without its card a question about nothing.
/// </remarks>
internal interface IProfileDataLayer
{
    /// <summary>
    /// The profile a handle names and the first page of each of its sections, or null when there is no public
    /// profile with that handle.
    /// </summary>
    Task<ProfileRead?> ReadPublicAsync(string handle, Guid? viewerAccountId, CancellationToken cancellationToken);

    /// <summary>One account's own profile, with its picture drawn, or the empty answer when it has none.</summary>
    Task<(CommunityProfile? Profile, CommunityPictureRecord? Picture)> ReadForAccountAsync(
        Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Writes one account's profile, replacing whatever it had: the row, and — when the card changed — the queue item
    /// a moderator judges it as and the command to score it.
    /// </summary>
    Task<ProfileWriteResult> WriteAsync(ProfileWrite write, CancellationToken cancellationToken);

    /// <summary>One page of a published profile's recipes, or null when there is no such public profile.</summary>
    Task<(IReadOnlyList<ProfileRecipeRecord> Recipes, bool More)?> ReadRecipesAsync(
        string handle, (DateTimeOffset At, Guid Id)? after, int take, Guid? viewerAccountId,
        CancellationToken cancellationToken);

    /// <summary>One page of a published profile's reviews, or null likewise.</summary>
    Task<(IReadOnlyList<(RecipeReview Review, string Title, string Slug)> Reviews, bool More)?> ReadReviewsAsync(
        string handle, (DateTimeOffset At, Guid Id)? after, int take, Guid? viewerAccountId,
        CancellationToken cancellationToken);

    /// <summary>One page of a published profile's check-ins, with their pictures, or null likewise.</summary>
    Task<(IReadOnlyList<(RecipeMadeIt MadeIt, string Title, string Slug)> MadeIts,
        Dictionary<Guid, CommunityPictureRecord> Pictures, bool More)?> ReadMadeItsAsync(
            string handle, (DateTimeOffset At, Guid Id)? after, int take, Guid? viewerAccountId,
            CancellationToken cancellationToken);

    /// <summary>
    /// Community's part of an account's deletion for its profile and for whose recipes the copy says they are.
    /// Answers how many rows changed.
    /// </summary>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

/// <summary>
/// A public profile and the first page of each of its sections, read together so the page renders in one call
/// (CM-08, RP.3.9).
/// </summary>
internal sealed record ProfileRead(
    CommunityProfile Profile,
    CommunityPictureRecord? Picture,
    (int RecipeCount, int ReviewCount, int MadeItCount) Figures,
    IReadOnlyList<ProfileRecipeRecord> Recipes,
    bool MoreRecipes,
    IReadOnlyList<(RecipeReview Review, string Title, string Slug)> Reviews,
    bool MoreReviews,
    IReadOnlyList<(RecipeMadeIt MadeIt, string Title, string Slug)> MadeIts,
    bool MoreMadeIts,
    Dictionary<Guid, CommunityPictureRecord> MadeItPictures);

internal sealed class ProfileDataLayer(
    CommunityDbContext context,
    IProfileRepository profiles,
    IMadeItRepository madeIts,
    IBlockRepository blocks,
    IModerationRepository items,
    IOutbox outbox,
    IOptions<CommunityModerationOptions> moderation,
    IOptions<CommunityProfileOptions> options,
    IClock clock) : IProfileDataLayer
{
    public async Task<ProfileRead?> ReadPublicAsync(
        string handle, Guid? viewerAccountId, CancellationToken cancellationToken)
    {
        var profile = await profiles.FindByHandleAsync(handle, cancellationToken).ConfigureAwait(false);

        // A handle nobody has taken, and one whose profile has never been passed by a moderator, answer alike: until
        // a reading has been passed there is no public page, and a route that told the two apart would say which
        // handles exist (`.claude/rules/api-contract.md`, "Shapes").
        if (profile?.PublishedContentVersion is null)
        {
            return null;
        }

        if (!await ReadableAsync(profile, viewerAccountId, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var figures = await profiles.FiguresAsync(profile.AccountId, cancellationToken).ConfigureAwait(false);

        var recipes = await profiles
            .RecipePageAsync(profile.AccountId, null, ProfilePaging.DefaultPageSize + 1, cancellationToken)
            .ConfigureAwait(false);

        var reviews = await profiles
            .ReviewPageAsync(profile.AccountId, null, ProfilePaging.DefaultReviewPageSize + 1, cancellationToken)
            .ConfigureAwait(false);

        var checkIns = await profiles
            .MadeItPageAsync(profile.AccountId, null, ProfilePaging.DefaultPageSize + 1, cancellationToken)
            .ConfigureAwait(false);

        return new ProfileRead(
            profile,
            profile.PublishedPictureAssetId is { } assetId
                ? (await madeIts
                    .DescribePicturesAsync([assetId], cancellationToken)
                    .ConfigureAwait(false))
                    .GetValueOrDefault(assetId)
                : null,
            figures,
            [.. recipes.Take(ProfilePaging.DefaultPageSize)],
            recipes.Count > ProfilePaging.DefaultPageSize,
            [.. reviews.Take(ProfilePaging.DefaultReviewPageSize)],
            reviews.Count > ProfilePaging.DefaultReviewPageSize,
            [.. checkIns.Take(ProfilePaging.DefaultPageSize)],
            checkIns.Count > ProfilePaging.DefaultPageSize,
            await PicturesOfAsync(checkIns, ProfilePaging.DefaultPageSize, cancellationToken).ConfigureAwait(false));
    }

    public async Task<(CommunityProfile? Profile, CommunityPictureRecord? Picture)> ReadForAccountAsync(
        Guid accountId, CancellationToken cancellationToken)
    {
        var profile = await profiles.FindForAccountAsync(accountId, cancellationToken).ConfigureAwait(false);

        var picture = profile?.PictureAssetId is { } assetId
            ? (await madeIts.DescribePicturesAsync([assetId], cancellationToken).ConfigureAwait(false))
                .GetValueOrDefault(assetId)
            : null;

        return (profile, picture);
    }

    public async Task<(IReadOnlyList<ProfileRecipeRecord> Recipes, bool More)?> ReadRecipesAsync(
        string handle, (DateTimeOffset At, Guid Id)? after, int take, Guid? viewerAccountId,
        CancellationToken cancellationToken)
    {
        if (await PublishedAccountAsync(handle, viewerAccountId, cancellationToken).ConfigureAwait(false)
            is not { } accountId)
        {
            return null;
        }

        var page = await profiles
            .RecipePageAsync(accountId, after, take + 1, cancellationToken)
            .ConfigureAwait(false);

        return ([.. page.Take(take)], page.Count > take);
    }

    public async Task<(IReadOnlyList<(RecipeReview Review, string Title, string Slug)> Reviews, bool More)?>
        ReadReviewsAsync(
            string handle, (DateTimeOffset At, Guid Id)? after, int take, Guid? viewerAccountId,
            CancellationToken cancellationToken)
    {
        if (await PublishedAccountAsync(handle, viewerAccountId, cancellationToken).ConfigureAwait(false)
            is not { } accountId)
        {
            return null;
        }

        var page = await profiles
            .ReviewPageAsync(accountId, after, take + 1, cancellationToken)
            .ConfigureAwait(false);

        return ([.. page.Take(take)], page.Count > take);
    }

    public async Task<(IReadOnlyList<(RecipeMadeIt MadeIt, string Title, string Slug)> MadeIts,
        Dictionary<Guid, CommunityPictureRecord> Pictures, bool More)?> ReadMadeItsAsync(
            string handle, (DateTimeOffset At, Guid Id)? after, int take, Guid? viewerAccountId,
            CancellationToken cancellationToken)
    {
        if (await PublishedAccountAsync(handle, viewerAccountId, cancellationToken).ConfigureAwait(false)
            is not { } accountId)
        {
            return null;
        }

        var page = await profiles
            .MadeItPageAsync(accountId, after, take + 1, cancellationToken)
            .ConfigureAwait(false);

        return (
            [.. page.Take(take)],
            await PicturesOfAsync(page, take, cancellationToken).ConfigureAwait(false),
            page.Count > take);
    }

    public async Task<ProfileWriteResult> WriteAsync(ProfileWrite write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);

        try
        {
            return await WriteOnceAsync(write, cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Two requests raced to create this account's profile and the unique index refused the second — which is
            // what it is for (one per account, in the database). The loser is not an error: run the whole write
            // again, and this time it finds the row and replaces it. A handle another account took in the meantime
            // is found by the second run and answered as taken.
            context.ChangeTracker.Clear();
            return await WriteOnceAsync(write, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<ProfileWriteResult> WriteOnceAsync(ProfileWrite write, CancellationToken cancellationToken)
    {
        var result = new ProfileWriteResult(ProfileWriteOutcome.Written);

        await InTransactionAsync(async ct =>
        {
            var held = await profiles.FindForWriteAsync(write.AccountId, ct).ConfigureAwait(false);

            if (held is not null && !string.Equals(held.Handle, write.Handle, StringComparison.Ordinal))
            {
                // The handle is fixed once chosen. Refused rather than ignored: a cook who typed a new one and was
                // answered "saved" would be looking at a page that did not take their change.
                result = new ProfileWriteResult(ProfileWriteOutcome.HandleFixed);
                return false;
            }

            if (held is null
                && await profiles.HandleTakenAsync(write.Handle, write.AccountId, ct).ConfigureAwait(false))
            {
                result = new ProfileWriteResult(ProfileWriteOutcome.HandleTaken);
                return false;
            }

            // The picture must be ready, this account's own, and uploaded as a profile picture. Read inside the
            // write, against Community's own projection of Media.MediaReady, so one erased between the check and the
            // write cannot be named (PC-310's rule, applied here).
            if (write.PictureAssetId is { } assetId && !await PictureAllowedAsync(assetId, write.AccountId, ct)
                .ConfigureAwait(false))
            {
                result = new ProfileWriteResult(ProfileWriteOutcome.PictureNotReady);
                return false;
            }

            var now = clock.UtcNow;
            var contentChanged = held is null
                || ProfileMapping.ContentChanged(held, write.DisplayName, write.Bio, write.PictureAssetId);

            // Only a card that is new to the moderators counts against the allowance, and the count is read inside
            // the write so two requests cannot each see the last one free (PC-307's rule).
            if (contentChanged)
            {
                var sent = await profiles
                    .EditsSentSinceAsync(write.AccountId, now.AddDays(-1), ct)
                    .ConfigureAwait(false);

                if (sent >= Math.Max(1, options.Value.MaxEditsADay))
                {
                    result = new ProfileWriteResult(ProfileWriteOutcome.TooManyEdits);
                    return false;
                }
            }

            var profile = held;
            if (profile is null)
            {
                profile = new CommunityProfile
                {
                    Id = Guid.CreateVersion7(now),
                    AccountId = write.AccountId,
                    Handle = write.Handle,
                    DisplayName = write.DisplayName,
                    Bio = write.Bio,
                    PictureAssetId = write.PictureAssetId,
                    ContentVersion = 1,
                    ContentState = ProfileContentStates.Pending,

                    // Public unless this first write asked otherwise, which is what every profile was before
                    // RP.3.10 and what a cook writing one expects.
                    Visibility = write.Visibility ?? ProfileVisibilities.Public,
                    CreatedAt = now,
                    UpdatedAt = now,
                    Version = 1,
                };

                profiles.Add(profile);
            }
            else
            {
                profile.UpdatedAt = now;
                profile.Version++;

                // Beside the card, never part of it: a write that only turns the page off and on again writes no
                // queue item and spends no allowance, because a moderator judged the name, the sentence and the
                // face and none of them changed (CM-13, RP.3.10). Omitted, it keeps what it had — the one thing
                // this replace does not replace, because what an omission would destroy is a deliberate choice to
                // be private.
                if (write.Visibility is { } visibility)
                {
                    profile.Visibility = visibility;
                }

                if (contentChanged)
                {
                    profile.DisplayName = write.DisplayName;
                    profile.Bio = write.Bio;
                    profile.PictureAssetId = write.PictureAssetId;
                    profile.ContentVersion++;
                    profile.ContentReason = null;

                    // A new reading, which is what the queue item is about. What a moderator already passed stays on
                    // the public page meanwhile (RC-11's rule, PC-325).
                    profile.ContentState = ProfileContentStates.Pending;
                }
            }

            await context.SaveChangesAsync(ct).ConfigureAwait(false);

            if (contentChanged)
            {
                // Whatever is waiting is waiting on a card that no longer exists. One profile is never two rows a
                // moderator has to judge (PC-335's rule, applied here) — which is why the allowance is counted from
                // the send rows below rather than from the queue.
                await items.WithdrawPendingAsync(ModerationKinds.Profile, profile.Id, ct).ConfigureAwait(false);

                profiles.AddEdit(new ProfileEdit
                {
                    Id = Guid.CreateVersion7(now),
                    ProfileId = profile.Id,
                    AccountId = write.AccountId,
                    SentAt = now,
                });

                await QueueCardAsync(profile, now, ct).ConfigureAwait(false);
                await context.SaveChangesAsync(ct).ConfigureAwait(false);
            }

            result = new ProfileWriteResult(ProfileWriteOutcome.Written);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return result;
    }

    public async Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        // Read before the row goes: the reports other members sent about this cook name the profile, not the account
        // (CM-13, RP.3.10), so the id has to be in hand to find them.
        var held = await profiles.FindForAccountAsync(accountId, cancellationToken).ConfigureAwait(false);

        var erased = await profiles.EraseAccountAsync(accountId, cancellationToken).ConfigureAwait(false);

        if (held is not null)
        {
            erased += await profiles
                .EraseCookReportsAsync(held.Id, cancellationToken)
                .ConfigureAwait(false);
        }

        erased += await profiles.EraseEditsAsync(accountId, cancellationToken).ConfigureAwait(false);
        erased += await profiles.EraseRecipeAuthorAsync(accountId, cancellationToken).ConfigureAwait(false);

        return erased;
    }

    /// <summary>
    /// Puts a profile's card in the moderation queue and, where this deployment scores, asks the AI service to read
    /// it — in the profile's own transaction, as a review's intake and a check-in's are (RP.3.4, PC-326).
    /// </summary>
    private async Task QueueCardAsync(
        CommunityProfile profile, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var scoring = ModerationScoring.RequestFor(moderation.Value, now);

        var intake = new ModerationIntake(
            ModerationKinds.Profile,
            ModerationSubjectServices.Community,
            profile.Id,
            profile.ContentVersion,
            profile.AccountId,

            // What the queue's row shows: the name, which is the thing a stranger reads first. The bio and the
            // picture are on the moderators' detail read, from Community's own store (PC-339's rule).
            ModerationProfileTitles.For(profile.DisplayName, profile.Handle),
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
    /// Whether this account may name that picture: Community's projection holds it, this account uploaded it, and it
    /// was uploaded as a profile picture. The same answer for all three, so no route tells whose pictures exist
    /// (PC-310's rule).
    /// </summary>
    private async Task<bool> PictureAllowedAsync(
        Guid assetId, Guid accountId, CancellationToken cancellationToken)
    {
        var owners = await madeIts.PictureOwnersAsync([assetId], cancellationToken).ConfigureAwait(false);

        return owners.TryGetValue(assetId, out var picture)
            && picture.OwnerAccountId == accountId
            && ProfilePicturePurpose.IsAllowed(picture.Purpose);
    }

    /// <summary>
    /// The account behind a handle this reader may read a page at, or null when there is none.
    /// </summary>
    private async Task<Guid?> PublishedAccountAsync(
        string handle, Guid? viewerAccountId, CancellationToken cancellationToken)
    {
        var profile = await profiles.FindByHandleAsync(handle, cancellationToken).ConfigureAwait(false);

        return profile?.PublishedContentVersion is not null
            && await ReadableAsync(profile, viewerAccountId, cancellationToken).ConfigureAwait(false)
                ? profile.AccountId
                : null;
    }

    /// <summary>
    /// Whether this reader may read that profile's page at all (CM-13, RP.3.10).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Private means there is no page</b>, for everybody including its owner, who reads their own at
    /// <c>/api/v1/me/profile</c> (<c>.claude/rules/tenancy.md</c>, "Resolution", and <c>.claude/rules/auth.md</c>:
    /// return 404 when disclosure of a private profile would leak its existence). What a private cook still shows is
    /// their display name, beside the content they made public, without a link (PC-355).
    /// </para>
    /// <para>
    /// And a block hides the page both ways. Every one of these answers the same 404 as a handle nobody has taken, so
    /// the route never says which of the five it was.
    /// </para>
    /// </remarks>
    private async Task<bool> ReadableAsync(
        CommunityProfile profile, Guid? viewerAccountId, CancellationToken cancellationToken) =>
        string.Equals(profile.Visibility, ProfileVisibilities.Public, StringComparison.Ordinal)
        && (viewerAccountId is not { } viewer
            || !await blocks.IsHiddenAsync(viewer, profile.AccountId, cancellationToken).ConfigureAwait(false));

    /// <summary>Media's facts about every picture on a page of check-ins: one query, not one per check-in.</summary>
    private Task<Dictionary<Guid, CommunityPictureRecord>> PicturesOfAsync(
        IReadOnlyList<(RecipeMadeIt MadeIt, string Title, string Slug)> page,
        int take,
        CancellationToken cancellationToken) =>
        madeIts.DescribePicturesAsync(
            [.. page.Take(take).Select(row => row.MadeIt).SelectMany(MadeItMapping.PublishedPhotos).Distinct()],
            cancellationToken);

    /// <summary>
    /// Runs <paramref name="work"/> in one transaction, rolling back and clearing what it tracked when it answers
    /// false — which is what makes a refused write write nothing and publish nothing.
    /// </summary>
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

/// <summary>
/// What a profile's picture may be, as Media published it (CM-08, RP.3.9): a picture is shown on a profile only when
/// it was uploaded as a profile picture.
/// </summary>
/// <remarks>
/// A recipe's own photograph is its author's and a check-in's is a picture of a dish; neither is a face. The purpose
/// is Media's published vocabulary, so Community reads it off its own projection rather than deciding anything about
/// the bytes (PC-342's rule, applied here).
/// </remarks>
internal static class ProfilePicturePurpose
{
    public static bool IsAllowed(string purpose) =>
        string.Equals(purpose, MediaPurposes.ProfilePhoto, StringComparison.Ordinal);
}
