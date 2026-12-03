using Microsoft.Extensions.Logging;
using PantryCooks.Media.Domain.Data;
using PantryCooks.Media.Domain.Managers.Assets;
using PantryCooks.Media.Domain.Managers.Rendering;

namespace PantryCooks.Media.Domain.Business;

/// <summary>What one run of the rendering did.</summary>
public enum RenderResult
{
    /// <summary>The renditions are written and the asset is ready.</summary>
    Rendered,

    /// <summary>It was already ready, or already refused. This run wrote nothing.</summary>
    AlreadySettled,

    /// <summary>There is no such version, or none belonging to that account. Nothing to do, ever.</summary>
    Unknown,

    /// <summary>The asset was refused for good, for the reason on it.</summary>
    Rejected,
}

/// <summary>
/// Stripping an original and writing its renditions: the slow half of the pipeline, run by the worker from
/// <c>Media.ProcessAsset.v1</c>.
/// </summary>
internal interface IMediaProcessingBusiness
{
    /// <summary>
    /// Renders one version. Idempotent: a second delivery of the same command finds the asset ready and writes
    /// nothing, and one interrupted half-way finishes on the next.
    /// </summary>
    Task<RenderResult> RenderAsync(Guid assetId, Guid versionId, Guid ownerAccountId, CancellationToken cancellationToken);
}

internal sealed class MediaProcessingBusiness(
    IMediaDataLayer media, IImageRenderer renderer, ILogger<MediaProcessingBusiness> logger) : IMediaProcessingBusiness
{
    public async Task<RenderResult> RenderAsync(
        Guid assetId, Guid versionId, Guid ownerAccountId, CancellationToken cancellationToken)
    {
        var target = await media.FindRenderTargetAsync(assetId, versionId, cancellationToken).ConfigureAwait(false);

        // The account in the message is trusted only because the producer's outbox wrote it, and is still checked
        // against the row before anything is read (.claude/rules/messaging.md, "Consuming").
        if (target is null || target.OwnerAccountId != ownerAccountId)
        {
            return RenderResult.Unknown;
        }

        if (target.Status is MediaAssetStatuses.Ready or MediaAssetStatuses.Rejected)
        {
            return RenderResult.AlreadySettled;
        }

        if (!await media.ClaimForRenderAsync(assetId, ownerAccountId, cancellationToken).ConfigureAwait(false))
        {
            // Already ready, already refused, or the account has been erased and nothing of its is written again.
            return RenderResult.AlreadySettled;
        }

        var original = await media.ReadOriginalAsync(target.ObjectKey, cancellationToken).ConfigureAwait(false);
        if (original is null)
        {
            // Nothing can be made from an asset whose original is gone, and nothing will change by retrying.
            logger.LogError("The original of asset {AssetId} is missing from storage.", assetId);
            await media.RejectAsync(assetId, MediaRejectionReasons.OriginalMissing, cancellationToken).ConfigureAwait(false);
            return RenderResult.Rejected;
        }

        RenderOutput output;

        try
        {
            output = renderer.Render(original, cancellationToken);
        }
        catch (UndecodableImageException exception)
        {
            // The inspector walked the file's structure; a decoder reading its pixels is a second opinion, and a
            // disagreement is the file's problem rather than a reason to try again.
            logger.LogError(exception, "Asset {AssetId} walked as a picture but no decoder would read it.", assetId);
            await media.RejectAsync(assetId, MediaRejectionReasons.Undecodable, cancellationToken).ConfigureAwait(false);
            return RenderResult.Rejected;
        }

        if (output.Images.Count == 0)
        {
            logger.LogError("Asset {AssetId} produced no renditions.", assetId);
            await media.RejectAsync(assetId, MediaRejectionReasons.Undecodable, cancellationToken).ConfigureAwait(false);
            return RenderResult.Rejected;
        }

        // The oriented dimensions, not the raw header's: a camera's rotation tag may have had them the other way
        // round, and it is stripped, so what a page lays out against is what the renderer saw.
        if (!await media.StoreRenditionsAsync(
            target, output.Width, output.Height, output.Metadata, output.Images, cancellationToken).ConfigureAwait(false))
        {
            // The asset went while this ran. Nothing was written, and the erasure's next sweep takes the bytes.
            return RenderResult.AlreadySettled;
        }

        if (output.Metadata.HasLocation)
        {
            // Recorded as a fact about the original and never published: a rendition carries no metadata at all.
            logger.LogInformation("Asset {AssetId} held a location in its original; no rendition carries it.", assetId);
        }

        return RenderResult.Rendered;
    }
}
