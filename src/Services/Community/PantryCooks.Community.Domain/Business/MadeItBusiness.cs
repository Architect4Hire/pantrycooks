using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Community.Domain.Data;
using PantryCooks.Community.Domain.Managers.MadeIts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Media.Contracts;

namespace PantryCooks.Community.Domain.Business;

/// <summary>
/// What a check-in may be (CM-04, RP.3.8): the note a cook may write, how many photographs it may show, how a page
/// of the gallery is asked for, and what an edit does. The counts are the data layer's arithmetic; the rules are
/// here.
/// </summary>
internal interface IMadeItBusiness
{
    /// <summary>A recipe's made-it figures and one page of its gallery, for any visitor.</summary>
    /// <param name="recipeId">The recipe.</param>
    /// <param name="cursor">Where the last page ended.</param>
    /// <param name="limit">How many rows.</param>
    /// <param name="viewerAccountId">
    /// The signed-in reader, or null for an anonymous one (CM-13, RP.3.10). A blocked cook's card is not in their
    /// gallery; both of the recipe's figures are the same for everybody.
    /// </param>
    /// <param name="cancellationToken">The token.</param>
    Task<OperationResult<RecipeMadeItsServiceModel>> ReadAsync(
        Guid recipeId, string? cursor, int? limit, Guid? viewerAccountId, CancellationToken cancellationToken);

    /// <summary>One account's own check-in of one recipe for today, with the recipe's figures beside it.</summary>
    Task<OperationResult<MyMadeItServiceModel>> ReadForAccountAsync(
        Guid accountId, Guid recipeId, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces one account's check-in of one recipe for today. A new note and new photographs go to a moderator;
    /// what is already in the gallery stays there until the new reading is passed.
    /// </summary>
    Task<OperationResult<MyMadeItServiceModel>> WriteAsync(
        Guid accountId, Guid recipeId, WriteMadeItViewModel input, CancellationToken cancellationToken);
}

/// <summary>
/// Keeping Community's projection of Media's ready pictures (CM-04, RP.3.8): what a check-in's gallery is drawn
/// from, and what a picture is checked against before a check-in may name it.
/// </summary>
internal interface ICommunityPictureProjectionBusiness
{
    /// <summary>
    /// Applies one <c>Media.MediaReady.v1</c>. Idempotent, and an event older than what the projection holds is
    /// ignored (<c>.claude/rules/messaging.md</c>, "Consuming").
    /// </summary>
    /// <returns>Whether the projection kept it.</returns>
    Task<bool> ApplyAsync(MediaReadyV1 picture, DateTimeOffset occurredAt, CancellationToken cancellationToken);
}

internal sealed class MadeItBusiness(
    IMadeItDataLayer madeIts, IOptions<CommunityMadeItOptions> options) : IMadeItBusiness
{
    public async Task<OperationResult<RecipeMadeItsServiceModel>> ReadAsync(
        Guid recipeId, string? cursor, int? limit, Guid? viewerAccountId, CancellationToken cancellationToken)
    {
        if (recipeId == Guid.Empty)
        {
            return OperationError.ForField(
                CommunityErrorCodes.MadeItInvalid, "Say which recipe.", "recipe", "Send the recipe's id.");
        }

        if (limit is { } size && (size < 1 || size > MadeItPaging.MaxPageSize))
        {
            return OperationError.ForField(
                CommunityErrorCodes.MadeItInvalid,
                "That is not a page size.",
                "limit",
                $"Ask for between 1 and {MadeItPaging.MaxPageSize}.");
        }

        (DateTimeOffset PublishedAt, Guid Id)? after = null;
        if (!string.IsNullOrWhiteSpace(cursor))
        {
            after = MadeItCursor.Read(cursor);
            if (after is null)
            {
                return OperationError.ForField(
                    CommunityErrorCodes.CursorInvalid,
                    "That is not a cursor this page wrote.",
                    "cursor",
                    "Leave it out to read from the start.");
            }
        }

        var take = limit ?? MadeItPaging.DefaultPageSize;

        // A recipe Community has not heard of answers no check-ins rather than a 404: the page asking is rendering a
        // recipe Recipes has already published, and "nobody has made this" is the true answer whether the copy has
        // caught up or not (RP.3.7's rule for ratings).
        var (summary, found, pictures, bylines) = await madeIts
            .ReadGalleryAsync(recipeId, after, take + 1, viewerAccountId, cancellationToken)
            .ConfigureAwait(false);

        var page = found.Take(take).ToList();

        return new RecipeMadeItsServiceModel(
            recipeId,
            MadeItMapping.Figures(summary),
            [.. page.Select(madeIt => MadeItMapping.ToPublicModel(madeIt, pictures, bylines))],
            found.Count > take
                ? MadeItCursor.Write(page[^1].PublishedAt ?? page[^1].UpdatedAt, page[^1].Id)
                : null);
    }

    public async Task<OperationResult<MyMadeItServiceModel>> ReadForAccountAsync(
        Guid accountId, Guid recipeId, CancellationToken cancellationToken)
    {
        if (recipeId == Guid.Empty)
        {
            return OperationError.ForField(
                CommunityErrorCodes.MadeItInvalid, "Say which recipe.", "recipeId", "Send the recipe's id.");
        }

        var (madeIt, timesMade, summary, pictures) = await madeIts
            .ReadForAccountAsync(recipeId, accountId, madeIts.Today(), cancellationToken)
            .ConfigureAwait(false);

        return MadeItMapping.ToMyModel(recipeId, madeIt, timesMade, summary, pictures);
    }

    public async Task<OperationResult<MyMadeItServiceModel>> WriteAsync(
        Guid accountId, Guid recipeId, WriteMadeItViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (recipeId == Guid.Empty)
        {
            return OperationError.ForField(
                CommunityErrorCodes.MadeItInvalid, "Say which recipe.", "recipeId", "Send the recipe's id.");
        }

        var note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();

        if (note is { Length: > MadeItLengths.Note })
        {
            return OperationError.ForField(
                CommunityErrorCodes.MadeItInvalid,
                "That note is too long.",
                "note",
                $"Use at most {MadeItLengths.Note} characters, or write a review if you have more to say.");
        }

        if (note is not null && note.Length < MadeItLengths.MinimumNote)
        {
            return OperationError.ForField(
                CommunityErrorCodes.MadeItInvalid,
                "That is too short to be a note.",
                "note",
                "Say a little about how it went, or leave it out and check in on its own.");
        }

        var photos = input.PhotoAssetIds ?? [];

        if (photos.Count > MadeItBounds.MaxPhotos)
        {
            return OperationError.ForField(
                CommunityErrorCodes.MadeItInvalid,
                "That is more photographs than one check-in shows.",
                "photoAssetIds",
                $"Show at most {MadeItBounds.MaxPhotos}.");
        }

        if (photos.Any(assetId => assetId == Guid.Empty))
        {
            return OperationError.ForField(
                CommunityErrorCodes.MadeItInvalid,
                "One of the photographs is not a picture.",
                "photoAssetIds",
                "Send the id of a picture you uploaded here.");
        }

        if (photos.Distinct().Count() != photos.Count)
        {
            return OperationError.ForField(
                CommunityErrorCodes.MadeItInvalid,
                "The same photograph is named twice.",
                "photoAssetIds",
                "Show each picture once.");
        }

        var written = await madeIts
            .WriteAsync(new MadeItWrite(recipeId, accountId, note, photos), cancellationToken)
            .ConfigureAwait(false);

        return written.Outcome switch
        {
            MadeItWriteOutcome.Written =>
                await ReadForAccountAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false),

            // The same answer for a recipe that does not exist, one that was never published, a draft, somebody's
            // private copy and one that has been taken down. A check-in never tells a stranger which (PC-217's rule).
            MadeItWriteOutcome.UnknownRecipe => OperationError.Of(
                CommunityErrorCodes.MadeItRecipeNotFound, "There is no such recipe."),

            MadeItWriteOutcome.PictureNotReady => OperationError.ForField(
                CommunityErrorCodes.MadeItPictureNotReady,
                "One of the pictures is not one you uploaded and PantryCooks has finished.",
                FieldFor(photos, written.AssetId),
                "Upload it here and wait until it is ready."),

            _ => OperationError.ForField(
                CommunityErrorCodes.MadeItTooMany,
                $"You have shared {options.Value.MaxCheckInsADay} check-ins today, which is as many as PantryCooks "
                + "takes from one account in a day.",
                "note",
                "Check in without a note or a photograph now, and share the rest tomorrow."),
        };
    }

    /// <summary>
    /// Which request field the refused picture was named in, so the error points at the item the person can see.
    /// Business works this out because only Business saw the request's own order.
    /// </summary>
    private static string FieldFor(IReadOnlyList<Guid> photos, Guid? assetId)
    {
        var at = assetId is { } named ? photos.ToList().IndexOf(named) : -1;
        return at >= 0 ? $"photoAssetIds[{at}]" : "photoAssetIds";
    }
}

internal sealed class CommunityPictureProjectionBusiness(
    IMadeItDataLayer madeIts, ILogger<CommunityPictureProjectionBusiness> logger)
    : ICommunityPictureProjectionBusiness
{
    public async Task<bool> ApplyAsync(
        MediaReadyV1 picture, DateTimeOffset occurredAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(picture);

        // The two purposes Community draws: a check-in's photographs (RP.3.8) and a profile's picture (RP.3.9).
        // A recipe's own photograph is projected by Recipes, which shows it, and keeping a copy here would be rows
        // nothing reads and an account's deletion still has to find. Which purpose a picture may be *named* for is
        // each feature's own question — a face is not a picture of a dish — and each asks it of this projection
        // (MadeItPicturePurpose, ProfilePicturePurpose).
        if (!CommunityPicturePurposes.IsProjected(picture.Purpose))
        {
            return false;
        }

        if (picture.Renditions.Count == 0)
        {
            // Media publishes this only when it has written renditions, so none is a producer defect rather than a
            // message to retry. Nothing is projected: a picture with no rendition is one no page could draw.
            logger.LogError("A ready picture arrived with no renditions; it is not projected.");
            return false;
        }

        if (!Guid.TryParse(picture.AccountId, out var owner))
        {
            // An id a producer's outbox wrote is still checked to be one (.claude/rules/messaging.md, "Consuming").
            // Without an owner this projection could never be erased with its account, and no check-in could be held
            // to showing its author's own photographs, so it is not written.
            logger.LogError("A ready picture arrived without an account it belongs to; it is not projected.");
            return false;
        }

        // False when the account's pictures have already been erased: this one arrived too late and nothing of it is
        // kept (PC-101's rule).
        return await madeIts
            .ProjectPictureAsync(new CommunityPictureUpdate(picture, owner, occurredAt), cancellationToken)
            .ConfigureAwait(false);
    }
}
