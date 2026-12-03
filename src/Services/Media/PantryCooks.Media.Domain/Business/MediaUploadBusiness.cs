using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Io;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Media.Contracts;
using PantryCooks.Media.Domain.Data;
using PantryCooks.Media.Domain.Managers.Assets;
using PantryCooks.Media.Domain.Managers.FileInspection;
using PantryCooks.Media.Domain.Managers.Storage;

namespace PantryCooks.Media.Domain.Business;

/// <summary>
/// What an upload must satisfy before anything is stored, and what the caller is told when it does not. Every rule
/// here is the server's: a limit, an inspection or an identifier it chose itself.
/// </summary>
internal interface IMediaUploadBusiness
{
    Task<OperationResult<MediaAssetServiceModel>> UploadAsync(
        Guid ownerAccountId, UploadMediaViewModel input, UploadContent content, CancellationToken cancellationToken);
}

internal sealed class MediaUploadBusiness(IMediaDataLayer media, IOptions<MediaOptions> options) : IMediaUploadBusiness
{
    public async Task<OperationResult<MediaAssetServiceModel>> UploadAsync(
        Guid ownerAccountId, UploadMediaViewModel input, UploadContent content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(content);

        var settings = options.Value;

        if (Invalid(input, settings) is { } invalid)
        {
            return invalid;
        }

        // A declared length is a claim, so it is used only to refuse early — never to size a buffer or to believe a
        // file is small enough.
        if (content.DeclaredLength > settings.MaxUploadBytes)
        {
            return TooLarge(settings);
        }

        var read1 = await BoundedCopy.ReadAsync(content.Bytes, settings.MaxUploadBytes, cancellationToken).ConfigureAwait(false);
        if (read1.Exceeded)
        {
            return TooLarge(settings);
        }

        if (read1.Bytes.Length == 0)
        {
            return OperationError.ForField(
                MediaErrorCodes.UploadInvalid, "There was no file in the upload.", "file", "Choose a picture to upload.");
        }

        var inspection = ImageFileInspector.Inspect(read1.Bytes, content.DeclaredMediaType);
        if (!inspection.Accepted)
        {
            return Unreadable(inspection.Rejection!);
        }

        if (Outsize(inspection, settings) is { } outsize)
        {
            return outsize;
        }

        // The same bytes, from the same account, for the same purpose are the same upload. A retry after a lost
        // answer finds the asset rather than making a second copy of the photograph — and if that asset's work was
        // lost before it finished, this asks for it again rather than leaving it stuck.
        //
        // The purpose is part of it: the same photograph is a recipe's and a profile's picture independently, and
        // answering the second upload with the first asset would quietly give it the wrong purpose and the first
        // upload's words.
        var checksum = Checksum(read1.Bytes);
        if (await media.FindVersionByChecksumAsync(ownerAccountId, checksum, input.Purpose!, cancellationToken)
            .ConfigureAwait(false) is { } existing)
        {
            return await ResumeAsync(ownerAccountId, existing, cancellationToken).ConfigureAwait(false);
        }

        var assetId = Guid.CreateVersion7();
        var versionId = Guid.CreateVersion7();
        var planned = new StoredUpload(
            assetId,
            versionId,
            inspection.Format!,
            ImageFormats.MediaTypeOf(inspection.Format!),
            inspection.Width,
            inspection.Height,
            read1.Bytes.Length,
            checksum,
            ScannedBy: string.Empty,
            ObjectKey: ObjectKeyGrammar.Original(assetId, versionId, inspection.Format!));

        var outcome = await media.StoreUploadAsync(ownerAccountId, input, planned, read1.Bytes, cancellationToken).ConfigureAwait(false);

        if (outcome == StoreOutcome.Stored)
        {
            return await OwnAsync(ownerAccountId, assetId, cancellationToken).ConfigureAwait(false);
        }

        return outcome switch
        {
            StoreOutcome.AccountErased => OperationError.Of(
                MediaErrorCodes.AssetNotFound,
                "There is no such picture."),
            StoreOutcome.Infected => OperationError.Of(
                MediaErrorCodes.UploadInfected,
                "That file was refused by the virus scanner. Nothing of it was kept."),
            StoreOutcome.ScanUnavailable => OperationError.Of(
                MediaErrorCodes.ScanUnavailable,
                "Uploads cannot be scanned for viruses just now, so nothing was stored. Try again shortly."),
            _ => OperationError.Of(
                MediaErrorCodes.StorageUnavailable,
                "The picture could not be stored just now. Nothing was kept; try again shortly."),
        };
    }

    /// <summary>
    /// The asset a repeated upload of the same bytes found. If its rendering was never asked for — the request that
    /// uploaded it stopped between storing the bytes and enqueueing the work — this asks again, so a retry heals it
    /// rather than leaving the asset stuck.
    /// </summary>
    private async Task<OperationResult<MediaAssetServiceModel>> ResumeAsync(
        Guid ownerAccountId, Guid versionId, CancellationToken cancellationToken)
    {
        var target = await media.FindOwnRenderTargetAsync(ownerAccountId, versionId, cancellationToken).ConfigureAwait(false);
        if (target is null)
        {
            return OperationError.Of(MediaErrorCodes.AssetNotFound, "There is no such picture.");
        }

        if (target.Status == MediaAssetStatuses.Scanned && target.ExistingRenditionKeys.Count == 0)
        {
            await media.RequestRenderAsync(target.AssetId, target.VersionId, ownerAccountId, cancellationToken).ConfigureAwait(false);
        }

        return await OwnAsync(ownerAccountId, target.AssetId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<OperationResult<MediaAssetServiceModel>> OwnAsync(
        Guid ownerAccountId, Guid assetId, CancellationToken cancellationToken) =>
        await media.FindOwnAsync(ownerAccountId, assetId, cancellationToken).ConfigureAwait(false) is { } asset
            ? MediaMapping.ToServiceModel(asset)
            : OperationError.Of(MediaErrorCodes.AssetNotFound, "There is no such picture.");

    /// <summary>What the request says about itself: the purpose must be one of Media's, and the words must fit.</summary>
    private static OperationError? Invalid(UploadMediaViewModel input, MediaOptions settings)
    {
        _ = settings;

        if (string.IsNullOrWhiteSpace(input.Purpose) || !MediaPurposes.All.Contains(input.Purpose, StringComparer.Ordinal))
        {
            return OperationError.ForField(
                MediaErrorCodes.UploadInvalid,
                "That is not something pictures are uploaded for.",
                "purpose",
                $"Choose one of: {string.Join(", ", MediaPurposes.All)}.");
        }

        if (input.AltText?.Length > MediaAssetConfiguration.AltTextMaxLength)
        {
            return OperationError.ForField(
                MediaErrorCodes.UploadInvalid,
                "The description of the picture is too long.",
                "altText",
                $"Keep it to {MediaAssetConfiguration.AltTextMaxLength} characters.");
        }

        foreach (var (value, field) in new[] { (input.RightsHolder, "rightsHolder"), (input.Attribution, "attribution") })
        {
            if (value?.Length > MediaAssetConfiguration.CreditMaxLength)
            {
                return OperationError.ForField(
                    MediaErrorCodes.UploadInvalid,
                    "The credit is too long.",
                    field,
                    $"Keep it to {MediaAssetConfiguration.CreditMaxLength} characters.");
            }
        }

        return null;
    }

    /// <summary>
    /// The dimension limits, read from the picture's own header before a decoder sees the bytes: a decompression
    /// bomb is a few kilobytes on disk and gigabytes decoded, so the area is refused here rather than discovered
    /// when the renderer runs out of memory.
    /// </summary>
    private static OperationError? Outsize(ImageInspection inspection, MediaOptions settings)
    {
        var longest = Math.Max(inspection.Width, inspection.Height);
        var shortest = Math.Min(inspection.Width, inspection.Height);

        if (shortest < settings.MinDimension)
        {
            return OperationError.ForField(
                MediaErrorCodes.UploadDimensions,
                "That picture is too small to make the sizes a page needs.",
                "file",
                $"Both sides must be at least {settings.MinDimension} pixels.");
        }

        if (longest > settings.MaxDimension)
        {
            return OperationError.ForField(
                MediaErrorCodes.UploadDimensions,
                "That picture is larger than PantryCooks keeps.",
                "file",
                $"Neither side may be over {settings.MaxDimension} pixels.");
        }

        if ((long)inspection.Width * inspection.Height > settings.MaxPixels)
        {
            return OperationError.ForField(
                MediaErrorCodes.UploadDimensions,
                "That picture holds more pixels than PantryCooks keeps.",
                "file",
                $"At most {settings.MaxPixels.ToString("N0", CultureInfo.InvariantCulture)} pixels in all.");
        }

        return null;
    }

    private static OperationError TooLarge(MediaOptions settings) => OperationError.ForField(
        MediaErrorCodes.UploadTooLarge,
        "That file is larger than PantryCooks accepts.",
        "file",
        $"Keep it under {settings.MaxUploadBytes / (1024 * 1024)} MB.");

    /// <summary>
    /// The inspector's reason travels as an extension, because it is the one thing a person can act on — a file that
    /// is not a picture, one that is cut short, one with something appended. It says nothing about what was appended.
    /// </summary>
    private static OperationError Unreadable(string rejection) => new(
        MediaErrorCodes.UploadUnreadable,
        "That file is not a picture PantryCooks can read.",
        new Dictionary<string, string[]> { ["file"] = [Explain(rejection)] },
        new Dictionary<string, object?> { [MediaProblemExtensions.ImageRejection] = rejection });

    private static string Explain(string rejection) => rejection switch
    {
        ImageRejections.Signature => "Upload a PNG, JPEG, WebP or GIF.",
        ImageRejections.Truncated => "The file is cut short. Upload it again.",
        ImageRejections.Malformed => "The file is damaged. Try saving it again from the app that made it.",
        ImageRejections.TrailingBytes => "There is something after the picture in the file. Save it again as a picture only.",
        ImageRejections.ArchiveAppended => "There is an archive attached to the picture. Save it again as a picture only.",
        ImageRejections.TypeMismatch => "The file is not the kind of picture it says it is.",
        _ => "Upload a PNG, JPEG, WebP or GIF.",
    };

    private static string Checksum(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
