using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Data;
using PantryCooks.Community.Domain.Managers.MadeIts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Profiles;
using PantryCooks.Community.Domain.Managers.Reviews;

namespace PantryCooks.Community.Domain.Business;

/// <summary>
/// What a profile may be (CM-08, RP.3.9): what a handle is made of, how long a name and a sentence may be, which
/// picture may be named, and what is public. The counts and the pages are the data layer's; the rules are here.
/// </summary>
internal interface IProfileBusiness
{
    /// <summary>
    /// A cook's public profile and the first page of each of its sections, for any visitor.
    /// </summary>
    /// <param name="handle">The handle its page is read at.</param>
    /// <param name="viewerAccountId">
    /// The signed-in reader, or null for an anonymous one (CM-13, RP.3.10): a private profile and a block either way
    /// answer the same 404 as a handle nobody has taken.
    /// </param>
    /// <param name="cancellationToken">The token.</param>
    Task<OperationResult<PublicProfileServiceModel>> ReadAsync(
        string? handle, Guid? viewerAccountId, CancellationToken cancellationToken);

    /// <summary>One page of a public profile's recipes.</summary>
    Task<OperationResult<ProfileRecipesServiceModel>> ReadRecipesAsync(
        string? handle, string? cursor, int? limit, Guid? viewerAccountId, CancellationToken cancellationToken);

    /// <summary>One page of a public profile's published reviews.</summary>
    Task<OperationResult<ProfileReviewsServiceModel>> ReadReviewsAsync(
        string? handle, string? cursor, int? limit, Guid? viewerAccountId, CancellationToken cancellationToken);

    /// <summary>One page of a public profile's published check-ins.</summary>
    Task<OperationResult<ProfileMadeItsServiceModel>> ReadMadeItsAsync(
        string? handle, string? cursor, int? limit, Guid? viewerAccountId, CancellationToken cancellationToken);

    /// <summary>One account's own profile, in whatever state it is in.</summary>
    Task<OperationResult<MyProfileServiceModel>> ReadForAccountAsync(
        Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces one account's profile. A changed name, bio or picture goes to a moderator; what is already public
    /// stays there until the new reading is passed.
    /// </summary>
    Task<OperationResult<MyProfileServiceModel>> WriteAsync(
        Guid accountId, WriteProfileViewModel input, CancellationToken cancellationToken);
}

internal sealed class ProfileBusiness(IProfileDataLayer profiles) : IProfileBusiness
{
    public async Task<OperationResult<PublicProfileServiceModel>> ReadAsync(
        string? handle, Guid? viewerAccountId, CancellationToken cancellationToken)
    {
        if (ProfileHandles.Read(handle) is not { } folded)
        {
            // A handle that could never be one answers as a handle nobody has taken: a route that told them apart
            // would answer two different ways about which handles exist.
            return NotFound();
        }

        if (await profiles.ReadPublicAsync(folded, viewerAccountId, cancellationToken).ConfigureAwait(false)
            is not { } read)
        {
            return NotFound();
        }

        return new PublicProfileServiceModel(
            read.Profile.Handle,

            // The reading a moderator passed, never the author's latest, which may be waiting (RC-11's rule). The
            // read answers only for a profile that has one, so these are never null here.
            read.Profile.PublishedDisplayName!,
            read.Profile.PublishedBio,
            read.Picture is null ? null : Pictures([read.Picture.AssetId], Keyed(read.Picture))[0],
            read.Profile.PublishedAt ?? read.Profile.UpdatedAt,
            new ProfileFiguresServiceModel(
                read.Figures.RecipeCount, read.Figures.ReviewCount, read.Figures.MadeItCount),
            new ProfileRecipesServiceModel(
                [.. read.Recipes.Select(ToRecipe)],
                read.MoreRecipes ? CursorOfRecipe(read.Recipes[^1]) : null),
            new ProfileReviewsServiceModel(
                [.. read.Reviews.Select(ToReview)],
                read.MoreReviews ? CursorOfReview(read.Reviews[^1].Review) : null),
            new ProfileMadeItsServiceModel(
                [.. read.MadeIts.Select(row => ToMadeIt(row, read.MadeItPictures))],
                read.MoreMadeIts ? CursorOfMadeIt(read.MadeIts[^1].MadeIt) : null));
    }

    public async Task<OperationResult<ProfileRecipesServiceModel>> ReadRecipesAsync(
        string? handle, string? cursor, int? limit, Guid? viewerAccountId, CancellationToken cancellationToken)
    {
        if (Page(handle, cursor, limit, ProfilePaging.DefaultPageSize) is not { } asked)
        {
            return Refused<ProfileRecipesServiceModel>(handle, cursor, limit);
        }

        var read = await profiles
            .ReadRecipesAsync(asked.Handle, asked.After, asked.Take, viewerAccountId, cancellationToken)
            .ConfigureAwait(false);

        if (read is not { } page)
        {
            return NotFound();
        }

        return new ProfileRecipesServiceModel(
            [.. page.Recipes.Select(ToRecipe)],
            page.More ? CursorOfRecipe(page.Recipes[^1]) : null);
    }

    public async Task<OperationResult<ProfileReviewsServiceModel>> ReadReviewsAsync(
        string? handle, string? cursor, int? limit, Guid? viewerAccountId, CancellationToken cancellationToken)
    {
        if (Page(handle, cursor, limit, ProfilePaging.DefaultReviewPageSize) is not { } asked)
        {
            return Refused<ProfileReviewsServiceModel>(handle, cursor, limit);
        }

        var read = await profiles
            .ReadReviewsAsync(asked.Handle, asked.After, asked.Take, viewerAccountId, cancellationToken)
            .ConfigureAwait(false);

        if (read is not { } page)
        {
            return NotFound();
        }

        return new ProfileReviewsServiceModel(
            [.. page.Reviews.Select(ToReview)],
            page.More ? CursorOfReview(page.Reviews[^1].Review) : null);
    }

    public async Task<OperationResult<ProfileMadeItsServiceModel>> ReadMadeItsAsync(
        string? handle, string? cursor, int? limit, Guid? viewerAccountId, CancellationToken cancellationToken)
    {
        if (Page(handle, cursor, limit, ProfilePaging.DefaultPageSize) is not { } asked)
        {
            return Refused<ProfileMadeItsServiceModel>(handle, cursor, limit);
        }

        var read = await profiles
            .ReadMadeItsAsync(asked.Handle, asked.After, asked.Take, viewerAccountId, cancellationToken)
            .ConfigureAwait(false);

        if (read is not { } page)
        {
            return NotFound();
        }

        return new ProfileMadeItsServiceModel(
            [.. page.MadeIts.Select(row => ToMadeIt(row, page.Pictures))],
            page.More ? CursorOfMadeIt(page.MadeIts[^1].MadeIt) : null);
    }

    public async Task<OperationResult<MyProfileServiceModel>> ReadForAccountAsync(
        Guid accountId, CancellationToken cancellationToken)
    {
        var (profile, picture) = await profiles
            .ReadForAccountAsync(accountId, cancellationToken)
            .ConfigureAwait(false);

        return ProfileMapping.ToMyModel(
            profile, picture is null ? null : Pictures([picture.AssetId], Keyed(picture))[0]);
    }

    public async Task<OperationResult<MyProfileServiceModel>> WriteAsync(
        Guid accountId, WriteProfileViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var displayName = input.DisplayName?.Trim();

        if (string.IsNullOrEmpty(displayName) || displayName.Length < ProfileLengths.MinimumDisplayName)
        {
            return OperationError.ForField(
                CommunityErrorCodes.ProfileInvalid,
                "Say what to call you.",
                "displayName",
                "A name other cooks will read, of at least two characters.");
        }

        if (displayName.Length > ProfileLengths.DisplayName)
        {
            return OperationError.ForField(
                CommunityErrorCodes.ProfileInvalid,
                "That name is too long.",
                "displayName",
                $"Use at most {ProfileLengths.DisplayName} characters.");
        }

        var bio = string.IsNullOrWhiteSpace(input.Bio) ? null : input.Bio.Trim();

        if (bio is { Length: > ProfileLengths.Bio })
        {
            return OperationError.ForField(
                CommunityErrorCodes.ProfileInvalid,
                "That is longer than a profile holds.",
                "bio",
                $"Use at most {ProfileLengths.Bio} characters — a sentence or two about how you cook.");
        }

        // The account's own profile decides whether a handle is read at all, which only the write knows; what is
        // checked here is whether what was sent could ever be one.
        var handle = ProfileHandles.Read(input.Handle);

        if (input.Handle is not null && handle is null)
        {
            return OperationError.ForField(
                CommunityErrorCodes.ProfileInvalid,
                "That is not a handle.",
                "handle",
                $"Use {ProfileLengths.MinimumHandle} to {ProfileLengths.Handle} lower-case letters, digits and "
                + "single hyphens — the address other cooks will link to.");
        }

        if (handle is not null && ProfileHandles.IsReserved(handle))
        {
            return OperationError.ForField(
                CommunityErrorCodes.ProfileInvalid,
                "That handle is kept for PantryCooks itself.",
                "handle",
                "Choose another, so nobody reads your page as the platform's own.");
        }

        if (input.PictureAssetId == Guid.Empty)
        {
            return OperationError.ForField(
                CommunityErrorCodes.ProfileInvalid,
                "That is not a picture.",
                "pictureAssetId",
                "Send the id of a picture you uploaded here, or leave it out.");
        }

        // Omitted, it keeps what the profile has; sent, it is one of the two (CM-13, RP.3.10).
        var visibility = string.IsNullOrWhiteSpace(input.Visibility) ? null : input.Visibility.Trim();

        if (visibility is not null && !ProfileVisibilities.IsKnown(visibility))
        {
            return OperationError.ForField(
                CommunityErrorCodes.ProfileVisibilityInvalid,
                "That is not something a profile can be.",
                "visibility",
                $"Send one of {string.Join(", ", ProfileVisibilities.All)}, or leave it out to keep what you have.");
        }

        if (handle is null)
        {
            // No handle sent. It is read on the first write only, so this is a write to a profile that must already
            // exist; the write answers for one that does not.
            var (held, _) = await profiles.ReadForAccountAsync(accountId, cancellationToken).ConfigureAwait(false);

            if (held is null)
            {
                return OperationError.ForField(
                    CommunityErrorCodes.ProfileInvalid,
                    "Choose the address your profile will be read at.",
                    "handle",
                    "It is chosen once and cannot be changed afterwards.");
            }

            handle = held.Handle;
        }

        var written = await profiles
            .WriteAsync(
                new ProfileWrite(accountId, handle, displayName, bio, input.PictureAssetId, visibility),
                cancellationToken)
            .ConfigureAwait(false);

        return written.Outcome switch
        {
            ProfileWriteOutcome.Written =>
                await ReadForAccountAsync(accountId, cancellationToken).ConfigureAwait(false),

            ProfileWriteOutcome.HandleTaken => OperationError.ForField(
                CommunityErrorCodes.ProfileHandleTaken,
                "Another cook has that handle.",
                "handle",
                "Choose another."),

            ProfileWriteOutcome.HandleFixed => OperationError.ForField(
                CommunityErrorCodes.ProfileHandleFixed,
                "Your handle cannot be changed.",
                "handle",
                "It is the address other cooks link to. Send the one you have, or leave it out."),

            ProfileWriteOutcome.PictureNotReady => OperationError.ForField(
                CommunityErrorCodes.ProfilePictureNotReady,
                "That picture is not one you uploaded as a profile picture and PantryCooks has finished.",
                "pictureAssetId",
                "Upload it here and wait until it is ready."),

            _ => OperationError.ForField(
                CommunityErrorCodes.ProfileTooMany,
                "You have changed your profile as many times today as PantryCooks takes from one account.",
                "displayName",
                "Try again tomorrow."),
        };
    }

    /// <summary>
    /// What a section's page was asked for, or null when the handle, the cursor or the size is not one this route
    /// answers.
    /// </summary>
    private static (string Handle, (DateTimeOffset At, Guid Id)? After, int Take)? Page(
        string? handle, string? cursor, int? limit, int defaultSize)
    {
        if (ProfileHandles.Read(handle) is not { } folded)
        {
            return null;
        }

        if (limit is { } size && (size < 1 || size > ProfilePaging.MaxPageSize))
        {
            return null;
        }

        (DateTimeOffset At, Guid Id)? after = null;
        if (!string.IsNullOrWhiteSpace(cursor))
        {
            after = ProfileCursor.Read(cursor);
            if (after is null)
            {
                return null;
            }
        }

        return (folded, after, limit ?? defaultSize);
    }

    /// <summary>
    /// Which of the three things a refused page request was: a size the route cannot answer, a cursor it did not
    /// write, or a handle that could never be one — which answers as a profile that does not exist.
    /// </summary>
    private static OperationError Refused<T>(string? handle, string? cursor, int? limit)
    {
        if (limit is { } size && (size < 1 || size > ProfilePaging.MaxPageSize))
        {
            return OperationError.ForField(
                CommunityErrorCodes.ProfileInvalid,
                "That is not a page size.",
                "limit",
                $"Ask for between 1 and {ProfilePaging.MaxPageSize}.");
        }

        if (!string.IsNullOrWhiteSpace(cursor) && ProfileCursor.Read(cursor) is null)
        {
            return OperationError.ForField(
                CommunityErrorCodes.CursorInvalid,
                "That is not a cursor this page wrote.",
                "cursor",
                "Leave it out to read from the start.");
        }

        return NotFoundError();
    }

    /// <summary>
    /// Where a page ended, in the order its own section is read: the instant the row carries and its id. The cursor
    /// is written from the <b>last row of the page answered</b>, which the caller asks after next.
    /// </summary>
    private static string CursorOfRecipe(ProfileRecipeRecord recipe) =>
        ProfileCursor.Write(recipe.PublishedAt, recipe.RecipeId);

    private static string CursorOfReview(RecipeReview review) =>
        ProfileCursor.Write(review.PublishedAt ?? review.UpdatedAt, review.Id);

    private static string CursorOfMadeIt(RecipeMadeIt madeIt) =>
        ProfileCursor.Write(madeIt.PublishedAt ?? madeIt.UpdatedAt, madeIt.Id);

    private static ProfileRecipeServiceModel ToRecipe(ProfileRecipeRecord recipe) => new(
        recipe.RecipeId,
        recipe.Title,
        recipe.Slug,
        recipe.PublishedAt,

        // Divided in the one place averages are worked out, so a card on a profile and a card in search read the
        // same figure (PC-323).
        RatingAverage.Of(recipe.RatingSum, recipe.RatingCount),
        recipe.RatingCount);

    private static ProfileReviewServiceModel ToReview((RecipeReview Review, string Title, string Slug) row) => new(
        row.Review.Id,
        row.Review.RecipeId,
        row.Title,
        row.Slug,
        row.Review.Stars,

        // The words a moderator passed, which may be an earlier reading than the author's latest (PC-325). The read
        // answers only rows that have them.
        row.Review.PublishedBody!,
        row.Review.PublishedAt ?? row.Review.UpdatedAt);

    private static ProfileMadeItServiceModel ToMadeIt(
        (RecipeMadeIt MadeIt, string Title, string Slug) row,
        IReadOnlyDictionary<Guid, CommunityPictureRecord> pictures) => new(
        row.MadeIt.Id,
        row.MadeIt.RecipeId,
        row.Title,
        row.Slug,
        row.MadeIt.MadeOn,
        row.MadeIt.PublishedNote,
        row.MadeIt.PublishedAt ?? row.MadeIt.UpdatedAt,
        MadeItMapping.Pictures(MadeItMapping.PublishedPhotos(row.MadeIt), pictures));

    /// <summary>
    /// One picture drawn as any other is: the same <c>&lt;picture&gt;</c>, the same intrinsic size and the same alt
    /// text rule (the uploader's own words), through the gallery's own mapping rather than a second copy of it.
    /// </summary>
    private static IReadOnlyList<MadeItPictureServiceModel> Pictures(
        IReadOnlyList<Guid> assetIds, IReadOnlyDictionary<Guid, CommunityPictureRecord> pictures) =>
        MadeItMapping.Pictures(assetIds, pictures);

    private static Dictionary<Guid, CommunityPictureRecord> Keyed(CommunityPictureRecord picture) =>
        new() { [picture.AssetId] = picture };

    private static OperationError NotFoundError() => OperationError.Of(
        CommunityErrorCodes.ProfileNotFound, "There is no such profile.");

    /// <summary>
    /// The same answer for a handle nobody has taken, one whose profile is waiting for a moderator, one that was
    /// refused and one whose account has been deleted. A route that told them apart would say which handles exist,
    /// and whose profile a moderator had turned down (<c>.claude/rules/api-contract.md</c>, "Shapes").
    /// </summary>
    private static OperationError NotFound() => NotFoundError();
}
