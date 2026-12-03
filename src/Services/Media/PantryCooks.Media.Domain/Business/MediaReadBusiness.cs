using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Media.Domain.Data;
using PantryCooks.Media.Domain.Managers.Assets;

namespace PantryCooks.Media.Domain.Business;

/// <summary>
/// Reading an asset, and serving one rendition's bytes. Two reads, deliberately: the owner's, which shows an asset in
/// any state, and anyone's, which shows only one that is ready. There is no read that takes "the owner, if any",
/// because that is the shape that leaks.
/// </summary>
internal interface IMediaReadBusiness
{
    Task<OperationResult<MediaAssetServiceModel>> GetOwnAsync(Guid ownerAccountId, Guid assetId, CancellationToken cancellationToken);

    Task<OperationResult<MediaAssetServiceModel>> GetReadyAsync(Guid assetId, CancellationToken cancellationToken);

    /// <summary>One rendition's bytes, for anyone, when its asset is ready. Never an original.</summary>
    Task<OperationResult<RenditionContent>> GetRenditionAsync(Guid renditionId, CancellationToken cancellationToken);
}

/// <summary>A rendition as it leaves Media: its bytes, its type, and the id a cache validator is built from.</summary>
/// <param name="Bytes">The encoded picture, carrying no metadata.</param>
/// <param name="MediaType">What it is.</param>
/// <param name="RenditionId">Its id: a rendition's bytes never change, so this is its entity tag.</param>
public sealed record RenditionContent(byte[] Bytes, string MediaType, Guid RenditionId);

internal sealed class MediaReadBusiness(IMediaDataLayer media) : IMediaReadBusiness
{
    public async Task<OperationResult<MediaAssetServiceModel>> GetOwnAsync(
        Guid ownerAccountId, Guid assetId, CancellationToken cancellationToken) =>
        await media.FindOwnAsync(ownerAccountId, assetId, cancellationToken).ConfigureAwait(false) is { } asset
            ? MediaMapping.ToServiceModel(asset)
            : AssetNotFound();

    public async Task<OperationResult<MediaAssetServiceModel>> GetReadyAsync(Guid assetId, CancellationToken cancellationToken) =>
        await media.FindReadyAsync(assetId, cancellationToken).ConfigureAwait(false) is { } asset
            ? MediaMapping.ToServiceModel(asset)
            : AssetNotFound();

    public async Task<OperationResult<RenditionContent>> GetRenditionAsync(Guid renditionId, CancellationToken cancellationToken)
    {
        // The read itself requires the asset to be ready, so a rendition of a rejected or still-processing asset is
        // not servable even to someone who knows its id.
        var rendition = await media.FindServableRenditionAsync(renditionId, cancellationToken).ConfigureAwait(false);
        if (rendition is null)
        {
            return RenditionNotFound();
        }

        byte[]? bytes;
        try
        {
            bytes = await media.ReadRenditionAsync(rendition.ObjectKey, cancellationToken).ConfigureAwait(false);
        }
        catch (Gateways.Storage.ObjectStoreUnavailableException)
        {
            // Storage not answering is temporary and not the reader's fault, so it is a 503 that says to try later —
            // never a 500, and never a 404, which would say the picture is gone.
            return OperationError.Of(
                MediaErrorCodes.StorageUnavailable,
                "That picture cannot be fetched just now. Try again shortly.");
        }

        return bytes is null
            ? RenditionNotFound()
            : new RenditionContent(bytes, rendition.MediaType, renditionId);
    }

    /// <summary>
    /// The same answer for an asset that does not exist, one that is someone else's and one that is not ready, so
    /// nobody learns which (<c>.claude/rules/tenancy.md</c>, "Resolution").
    /// </summary>
    private static OperationError AssetNotFound() =>
        OperationError.Of(MediaErrorCodes.AssetNotFound, "There is no such picture.");

    private static OperationError RenditionNotFound() =>
        OperationError.Of(MediaErrorCodes.RenditionNotFound, "There is no such picture.");
}
