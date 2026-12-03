using Microsoft.EntityFrameworkCore;
using PantryCooks.Media.Domain.Managers.Assets;
using PantryCooks.Media.Domain.Managers.FileInspection;

namespace PantryCooks.Media.Domain.Data;

/// <summary>
/// Media's EF queries and writes. An asset is published content, so there is no global account filter to lean on
/// (<see cref="MediaDbContext"/>): every read here either names an owner, and returns only that owner's rows, or
/// names none, and returns only what is <see cref="MediaAssetStatuses.Ready"/>. There is no third kind of read.
/// </summary>
internal interface IMediaRepository
{
    /// <summary>Whether this account's pictures have been erased, so nothing of theirs may be written (PC-53).</summary>
    Task<bool> IsAccountErasedAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// The version an account already has for these exact bytes and this purpose, or null. What makes a retried
    /// upload free. A version whose asset was rejected is not offered: its bytes are unusable, so the same file must
    /// be able to start again rather than answer with a refusal for ever.
    /// </summary>
    Task<Guid?> FindVersionByChecksumAsync(Guid ownerAccountId, string checksum, string purpose, CancellationToken cancellationToken);

    /// <summary>Writes the asset and its first version. The caller owns the transaction and the outbox row.</summary>
    Task AddAssetAsync(Guid ownerAccountId, UploadMediaViewModel input, StoredUpload upload, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The asset as its owner sees it, in any state, or null when it is not theirs or does not exist.</summary>
    Task<AssetRecord?> FindOwnAsync(Guid ownerAccountId, Guid assetId, CancellationToken cancellationToken);

    /// <summary>The asset as anyone sees it: only once ready, and null otherwise, so a draft cannot be probed for.</summary>
    Task<AssetRecord?> FindReadyAsync(Guid assetId, CancellationToken cancellationToken);

    /// <summary>The asset the version belongs to, with the key to read and what is already rendered.</summary>
    Task<RenderTarget?> FindRenderTargetAsync(Guid assetId, Guid versionId, CancellationToken cancellationToken);

    /// <summary>The same, for an owner reading their own upload again. Null when the version is not theirs.</summary>
    Task<RenderTarget?> FindOwnRenderTargetAsync(Guid ownerAccountId, Guid versionId, CancellationToken cancellationToken);

    /// <summary>Moves the asset to <see cref="MediaAssetStatuses.Processing"/>, naming the version it was read at.</summary>
    Task<bool> MarkProcessingAsync(Guid assetId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the renditions this run produced, corrects the version's dimensions to the oriented ones, and makes the
    /// asset ready. Idempotent: a rendition already written is left as it is. False, having written nothing, when
    /// the asset or its version has gone — erased while the rendering ran.
    /// </summary>
    Task<bool> CompleteRenderAsync(
        Guid assetId,
        Guid versionId,
        int orientedWidth,
        int orientedHeight,
        MetadataFindings metadata,
        IReadOnlyList<RenditionToWrite> renditions,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Deletes one asset and everything under it. Used when its bytes could not be stored: a row whose original is
    /// missing is taken back rather than left as an asset nothing can be made from.
    /// </summary>
    Task EraseAssetAsync(Guid assetId, CancellationToken cancellationToken);

    /// <summary>Marks the asset refused for good, with the reason its owner is shown.</summary>
    Task RejectAsync(Guid assetId, string reason, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>A rendition anyone may be served: its asset must be ready. Null otherwise.</summary>
    Task<ServableRendition?> FindServableRenditionAsync(Guid renditionId, CancellationToken cancellationToken);

    /// <summary>Every asset id an account holds, so an erasure can delete their bytes before their rows.</summary>
    Task<IReadOnlyList<Guid>> ListAssetIdsOfAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the account's tombstone, so every write path refuses from now on. Committed before anything is
    /// deleted: a request already in flight must find it rather than race the deletion (PC-53).
    /// </summary>
    Task TombstoneAccountAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the named assets of the account, with their versions and renditions. Named rather than "everything
    /// this account has", because an erasure deletes the bytes of the assets it listed and must delete exactly
    /// those rows: a row deleted without its bytes having been swept would orphan them.
    /// </summary>
    /// <returns>How many assets went.</returns>
    Task<int> EraseAssetsAsync(Guid accountId, IReadOnlyList<Guid> assetIds, CancellationToken cancellationToken);
}

/// <summary>One rendition and the asset that authorises it, read together.</summary>
internal sealed record ServableRendition(Guid AssetId, string ObjectKey, string MediaType, long ByteSize);

internal sealed class MediaRepository(MediaDbContext context) : IMediaRepository
{
    public Task<bool> IsAccountErasedAsync(Guid accountId, CancellationToken cancellationToken) =>
        context.MediaAccountErasures.AsNoTracking().AnyAsync(row => row.AccountId == accountId, cancellationToken);

    public async Task<Guid?> FindVersionByChecksumAsync(
        Guid ownerAccountId, string checksum, string purpose, CancellationToken cancellationToken) =>
        await (
            from version in context.MediaAssetVersions.AsNoTracking()
            join asset in context.MediaAssets.AsNoTracking() on version.AssetId equals asset.Id
            where asset.OwnerAccountId == ownerAccountId
                && version.Checksum == checksum
                && asset.Purpose == purpose
                && asset.Status != MediaAssetStatuses.Rejected
            orderby version.CreatedAt
            select (Guid?)version.Id)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task AddAssetAsync(
        Guid ownerAccountId, UploadMediaViewModel input, StoredUpload upload, DateTimeOffset now, CancellationToken cancellationToken)
    {
        context.MediaAssets.Add(new MediaAsset
        {
            Id = upload.AssetId,

            // Set here, from the session's account the facade resolved — never from the request
            // (.claude/rules/tenancy.md, "Persistence").
            OwnerAccountId = ownerAccountId,
            Purpose = input.Purpose!,
            SourceType = MediaSourceTypes.Original,
            Status = MediaAssetStatuses.Scanned,
            AltText = input.AltText,
            RightsHolder = input.RightsHolder,
            Attribution = input.Attribution,
            CurrentVersionId = upload.VersionId,
            CreatedAt = now,
            UpdatedAt = now,
        });

        context.MediaAssetVersions.Add(new MediaAssetVersion
        {
            Id = upload.VersionId,
            AssetId = upload.AssetId,
            Number = 1,
            ObjectKey = upload.ObjectKey,
            Format = upload.Format,
            MediaType = upload.MediaType,
            ByteSize = upload.ByteSize,
            Width = upload.Width,
            Height = upload.Height,
            Checksum = upload.Checksum,
            CreatedAt = now,
            ScannedAt = now,
            ScannedBy = upload.ScannedBy,
        });

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<AssetRecord?> FindOwnAsync(Guid ownerAccountId, Guid assetId, CancellationToken cancellationToken) =>
        AssetAsync(context.MediaAssets.AsNoTracking().Where(asset => asset.Id == assetId && asset.OwnerAccountId == ownerAccountId), cancellationToken);

    public Task<AssetRecord?> FindReadyAsync(Guid assetId, CancellationToken cancellationToken) =>
        AssetAsync(
            context.MediaAssets.AsNoTracking().Where(asset => asset.Id == assetId && asset.Status == MediaAssetStatuses.Ready),
            cancellationToken);

    public Task<RenderTarget?> FindRenderTargetAsync(Guid assetId, Guid versionId, CancellationToken cancellationToken) =>
        RenderTargetAsync(versionId, assetId, ownerAccountId: null, cancellationToken);

    public Task<RenderTarget?> FindOwnRenderTargetAsync(Guid ownerAccountId, Guid versionId, CancellationToken cancellationToken) =>
        RenderTargetAsync(versionId, assetId: null, ownerAccountId, cancellationToken);

    public async Task<bool> MarkProcessingAsync(Guid assetId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var asset = await context.MediaAssets.SingleOrDefaultAsync(row => row.Id == assetId, cancellationToken).ConfigureAwait(false);
        if (asset is null || asset.Status is MediaAssetStatuses.Ready or MediaAssetStatuses.Rejected)
        {
            return false;
        }

        asset.Status = MediaAssetStatuses.Processing;
        asset.UpdatedAt = now;
        asset.Version++;
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> CompleteRenderAsync(
        Guid assetId,
        Guid versionId,
        int orientedWidth,
        int orientedHeight,
        MetadataFindings metadata,
        IReadOnlyList<RenditionToWrite> renditions,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // Not Single: an erasure may have taken the rows while this render was running, and that is a result rather
        // than a fault.
        var version = await context.MediaAssetVersions
            .SingleOrDefaultAsync(row => row.Id == versionId && row.AssetId == assetId, cancellationToken).ConfigureAwait(false);
        var asset = await context.MediaAssets
            .SingleOrDefaultAsync(row => row.Id == assetId, cancellationToken).ConfigureAwait(false);

        if (version is null || asset is null)
        {
            return false;
        }

        // The oriented dimensions are what a page lays out against: a camera's rotation tag is stripped, so the
        // numbers stored before rendering are the raw header's and may be the other way round.
        version.Width = orientedWidth;
        version.Height = orientedHeight;
        version.ContainsLocationMetadata = metadata.HasLocation;
        version.ContainsDeviceMetadata = metadata.HasDeviceMetadata;
        version.RenderedAt = now;

        var already = await context.MediaRenditions
            .Where(rendition => rendition.AssetVersionId == versionId)
            .Select(rendition => new { rendition.Format, rendition.Width })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        foreach (var rendition in renditions)
        {
            if (already.Any(existing => existing.Format == rendition.Format && existing.Width == rendition.Width))
            {
                continue;
            }

            context.MediaRenditions.Add(new MediaRendition
            {
                Id = rendition.Id,
                AssetId = assetId,
                AssetVersionId = versionId,
                Format = rendition.Format,
                MediaType = rendition.MediaType,
                Width = rendition.Width,
                Height = rendition.Height,
                ByteSize = rendition.ByteSize,
                ObjectKey = rendition.ObjectKey,
                CreatedAt = now,
            });
        }

        asset.Status = MediaAssetStatuses.Ready;
        asset.RejectionReason = null;
        asset.CurrentVersionId = versionId;
        asset.ReadyAt = now;
        asset.UpdatedAt = now;
        asset.Version++;

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task EraseAssetAsync(Guid assetId, CancellationToken cancellationToken)
    {
        await context.MediaRenditions.Where(rendition => rendition.AssetId == assetId)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await context.MediaAssetVersions.Where(version => version.AssetId == assetId)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await context.MediaAssets.Where(asset => asset.Id == assetId)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task RejectAsync(Guid assetId, string reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var asset = await context.MediaAssets.SingleOrDefaultAsync(row => row.Id == assetId, cancellationToken).ConfigureAwait(false);
        if (asset is null)
        {
            return;
        }

        asset.Status = MediaAssetStatuses.Rejected;
        asset.RejectionReason = reason;
        asset.UpdatedAt = now;
        asset.Version++;
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<ServableRendition?> FindServableRenditionAsync(Guid renditionId, CancellationToken cancellationToken) =>
        await (
            from rendition in context.MediaRenditions.AsNoTracking()
            join asset in context.MediaAssets.AsNoTracking() on rendition.AssetId equals asset.Id
            where rendition.Id == renditionId && asset.Status == MediaAssetStatuses.Ready
            select new ServableRendition(asset.Id, rendition.ObjectKey, rendition.MediaType, rendition.ByteSize))
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> ListAssetIdsOfAsync(Guid accountId, CancellationToken cancellationToken) =>
        await context.MediaAssets.AsNoTracking()
            .Where(asset => asset.OwnerAccountId == accountId)
            .Select(asset => asset.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task TombstoneAccountAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await context.MediaAccountErasures.AnyAsync(row => row.AccountId == accountId, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        context.MediaAccountErasures.Add(new MediaAccountErasure { AccountId = accountId, ErasedAt = now });
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> EraseAssetsAsync(Guid accountId, IReadOnlyList<Guid> assetIds, CancellationToken cancellationToken)
    {
        if (assetIds.Count == 0)
        {
            return 0;
        }

        // Renditions, then versions, then the assets, in the order MediaAccountData lists them, rather than relying
        // on the cascades alone: the erasure says what it touches.
        await context.MediaRenditions
            .Where(rendition => assetIds.Contains(rendition.AssetId))
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        await context.MediaAssetVersions
            .Where(version => assetIds.Contains(version.AssetId))
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        // The owner as well as the ids: a caller that passed an id belonging to someone else erases nothing.
        return await context.MediaAssets
            .Where(asset => assetIds.Contains(asset.Id) && asset.OwnerAccountId == accountId)
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// One version and the asset it belongs to, for the worker (which names both ids) and for an owner's retry
    /// (which names the owner). Three narrow reads rather than one query with a join and a collection subquery: the
    /// reads are by primary key, and what the caller is allowed to see is a condition this method applies itself.
    /// </summary>
    private async Task<RenderTarget?> RenderTargetAsync(
        Guid versionId, Guid? assetId, Guid? ownerAccountId, CancellationToken cancellationToken)
    {
        var version = await context.MediaAssetVersions.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == versionId, cancellationToken).ConfigureAwait(false);

        if (version is null || (assetId is not null && version.AssetId != assetId))
        {
            return null;
        }

        var asset = await context.MediaAssets.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == version.AssetId, cancellationToken).ConfigureAwait(false);

        if (asset is null || (ownerAccountId is not null && asset.OwnerAccountId != ownerAccountId))
        {
            return null;
        }

        var keys = await context.MediaRenditions.AsNoTracking()
            .Where(rendition => rendition.AssetVersionId == versionId)
            .Select(rendition => rendition.ObjectKey)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return new RenderTarget(
            asset.Id, version.Id, asset.OwnerAccountId, asset.Status, asset.Purpose, asset.AltText,
            asset.RightsHolder, asset.Attribution, version.ObjectKey, version.Format,
            version.Width, version.Height, keys);
    }

    /// <summary>
    /// One asset with its current version's facts and renditions. The <c>where</c> the caller supplied is what
    /// decides whose asset may be read, so there is exactly one shape of this query.
    /// </summary>
    private async Task<AssetRecord?> AssetAsync(IQueryable<MediaAsset> assets, CancellationToken cancellationToken) =>
        await (
            from asset in assets
            join version in context.MediaAssetVersions.AsNoTracking() on asset.CurrentVersionId equals version.Id
            select new AssetRecord(
                asset.Id,
                asset.OwnerAccountId,
                asset.Purpose,
                asset.Status,
                asset.Version,
                asset.AltText,
                asset.RightsHolder,
                asset.Attribution,
                version.Width,
                version.Height,
                asset.RejectionReason,
                asset.CreatedAt,
                asset.ReadyAt,
                context.MediaRenditions.AsNoTracking()
                    .Where(rendition => rendition.AssetVersionId == version.Id)
                    .OrderBy(rendition => rendition.Width)
                    .Select(rendition => new RenditionRecord(
                        rendition.Id, rendition.Format, rendition.MediaType, rendition.Width, rendition.Height, rendition.ByteSize))
                    .ToList()))
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
}
