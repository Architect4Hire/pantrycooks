using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Media.Contracts;
using PantryCooks.Media.Domain.Gateways.Scanning;
using PantryCooks.Media.Domain.Gateways.Storage;
using PantryCooks.Media.Domain.Managers.Assets;
using PantryCooks.Media.Domain.Managers.FileInspection;
using PantryCooks.Media.Domain.Managers.Storage;

namespace PantryCooks.Media.Domain.Data;

/// <summary>What storing one upload ended in.</summary>
internal enum StoreOutcome
{
    /// <summary>Scanned clean, stored, and the rendering asked for.</summary>
    Stored,

    /// <summary>The scanner found something. No byte reached storage and no row was written.</summary>
    Infected,

    /// <summary>Nothing scanned it, so nothing was stored.</summary>
    ScanUnavailable,

    /// <summary>Object storage did not take the bytes. The rows were rolled back with them.</summary>
    StorageUnavailable,

    /// <summary>The account's pictures have been erased, so nothing more of theirs is written (PC-53).</summary>
    AccountErased,
}

/// <summary>
/// Media's complete persistence operations: the scan, the bytes, the rows and the outbox, in the order
/// <c>.claude/rules/media.md</c> sets out — <em>every path that stores bytes from outside scans them through the
/// DataLayer before writing</em>.
/// </summary>
internal interface IMediaDataLayer
{
    Task<Guid?> FindVersionByChecksumAsync(Guid ownerAccountId, string checksum, string purpose, CancellationToken cancellationToken);

    Task<StoreOutcome> StoreUploadAsync(
        Guid ownerAccountId, UploadMediaViewModel input, StoredUpload planned, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken);

    /// <summary>Asks for one version's rendering again, for an upload whose work was lost. Idempotent downstream.</summary>
    Task RequestRenderAsync(Guid assetId, Guid versionId, Guid ownerAccountId, CancellationToken cancellationToken);

    Task<AssetRecord?> FindOwnAsync(Guid ownerAccountId, Guid assetId, CancellationToken cancellationToken);

    Task<AssetRecord?> FindReadyAsync(Guid assetId, CancellationToken cancellationToken);

    Task<RenderTarget?> FindRenderTargetAsync(Guid assetId, Guid versionId, CancellationToken cancellationToken);

    Task<RenderTarget?> FindOwnRenderTargetAsync(Guid ownerAccountId, Guid versionId, CancellationToken cancellationToken);

    /// <summary>
    /// Takes the asset for rendering. False when it is already settled, or when its account has been erased — a
    /// render that wrote renditions after the sweep would leave bytes nothing names (PC-53).
    /// </summary>
    Task<bool> ClaimForRenderAsync(Guid assetId, Guid ownerAccountId, CancellationToken cancellationToken);

    Task<byte[]?> ReadOriginalAsync(string objectKey, CancellationToken cancellationToken);

    /// <summary>Stores the rendered bytes, then writes their rows and makes the asset ready, in one transaction.</summary>
    /// <summary>
    /// Stores the rendered bytes, then writes their rows and makes the asset ready. False, having written nothing,
    /// when the asset went while the rendering ran.
    /// </summary>
    Task<bool> StoreRenditionsAsync(
        RenderTarget target,
        int orientedWidth,
        int orientedHeight,
        MetadataFindings metadata,
        IReadOnlyList<RenderedImage> rendered,
        CancellationToken cancellationToken);

    Task RejectAsync(Guid assetId, string reason, CancellationToken cancellationToken);

    Task<ServableRendition?> FindServableRenditionAsync(Guid renditionId, CancellationToken cancellationToken);

    Task<byte[]?> ReadRenditionAsync(string objectKey, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes everything Media holds about an account — the bytes first, then the rows — and publishes Media's
    /// answer to Identity in the rows' own transaction.
    /// </summary>
    /// <returns>How many assets were erased.</returns>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class MediaDataLayer(
    IMediaRepository assets,
    IMediaObjectGateway objects,
    IMalwareScanGateway scanner,
    IOutbox outbox,
    MediaDbContext context,
    IClock clock,
    ILogger<MediaDataLayer> logger) : IMediaDataLayer
{
    /// <summary>
    /// How many times the erasure sweeps before it answers anyway. Three: the first deletes what was there, the
    /// second catches a request that was in flight, and a third would mean writes are still arriving long after
    /// every path began refusing them, which is a defect to report rather than a loop to keep running.
    /// </summary>
    private const int ErasurePasses = 3;

    public Task<Guid?> FindVersionByChecksumAsync(
        Guid ownerAccountId, string checksum, string purpose, CancellationToken cancellationToken) =>
        assets.FindVersionByChecksumAsync(ownerAccountId, checksum, purpose, cancellationToken);

    /// <summary>
    /// Scan, row, bytes, command — in that order, each step durable before the next.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The scan is first because nothing unscanned is ever written. The row is next, before the bytes, so that every
    /// object in storage has a row that names it: an object written before its row would survive its account's
    /// deletion, because the erasure finds bytes through the rows. An upload interrupted after its row and before its
    /// bytes leaves an asset its owner sees as still working, and a second upload of the same file picks it up again
    /// (<see cref="RequestRenderAsync"/>).
    /// </para>
    /// <para>
    /// The command is last and in its own save: the outbox dispatcher may only see work whose bytes are already
    /// there.
    /// </para>
    /// </remarks>
    public async Task<StoreOutcome> StoreUploadAsync(
        Guid ownerAccountId,
        UploadMediaViewModel input,
        StoredUpload planned,
        ReadOnlyMemory<byte> bytes,
        CancellationToken cancellationToken)
    {
        var scan = await scanner.ScanAsync(bytes, cancellationToken).ConfigureAwait(false);
        if (scan.Verdict != MalwareScanVerdict.Clean)
        {
            return scan.Verdict == MalwareScanVerdict.Infected ? StoreOutcome.Infected : StoreOutcome.ScanUnavailable;
        }

        // The scan may have taken half a minute, and a session outlives a deletion until the gateway revalidates it.
        // Checked here, as late as possible before the row, so an upload authorised before an erasure does not
        // commit after it (PC-53).
        if (await assets.IsAccountErasedAsync(ownerAccountId, cancellationToken).ConfigureAwait(false))
        {
            return StoreOutcome.AccountErased;
        }

        var now = clock.UtcNow;
        await assets.AddAssetAsync(ownerAccountId, input, planned with { ScannedBy = scan.Engine }, now, cancellationToken)
            .ConfigureAwait(false);

        try
        {
            await objects.PutOriginalAsync(planned.ObjectKey, planned.MediaType, bytes, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Any failure of the write, not only the store saying it is unavailable: a row whose original is missing
            // is nothing anyone could be shown, and leaving it would make these bytes unuploadable for ever.
            logger.LogWarning(exception, "Storing the original of {AssetId} failed; it is being taken back.", planned.AssetId);
            await UndoStoredAssetAsync(planned.AssetId, cancellationToken).ConfigureAwait(false);
            return StoreOutcome.StorageUnavailable;
        }

        await RequestRenderAsync(planned.AssetId, planned.VersionId, ownerAccountId, cancellationToken).ConfigureAwait(false);
        return StoreOutcome.Stored;
    }

    /// <summary>
    /// Takes back an asset whose bytes never landed: the objects first, then the row. A write that reached storage
    /// and lost its answer leaves bytes behind, and once the row is gone nothing names them — so the prefix is swept
    /// before the row is deleted, the same order the erasure uses.
    /// </summary>
    private async Task UndoStoredAssetAsync(Guid assetId, CancellationToken cancellationToken)
    {
        try
        {
            await objects.DeleteAssetAsync(assetId, cancellationToken).ConfigureAwait(false);
        }
        catch (ObjectStoreUnavailableException exception)
        {
            // The row stays, so the asset is still named and an account's erasure will reach its bytes. The worker
            // rejects it as original-missing, and its owner is told.
            logger.LogError(exception, "Could not sweep the objects of {AssetId}; its row is kept so nothing is orphaned.", assetId);
            return;
        }

        await assets.EraseAssetAsync(assetId, cancellationToken).ConfigureAwait(false);
    }

    public async Task RequestRenderAsync(Guid assetId, Guid versionId, Guid ownerAccountId, CancellationToken cancellationToken)
    {
        // The command goes through the outbox like everything else Media sends (.claude/rules/messaging.md): the
        // dispatcher delivers it to media-requests once this save commits, so the work survives the request.
        outbox.Enqueue(new ProcessAssetV1(assetId, versionId, ownerAccountId.ToString()));
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<AssetRecord?> FindOwnAsync(Guid ownerAccountId, Guid assetId, CancellationToken cancellationToken) =>
        assets.FindOwnAsync(ownerAccountId, assetId, cancellationToken);

    public Task<AssetRecord?> FindReadyAsync(Guid assetId, CancellationToken cancellationToken) =>
        assets.FindReadyAsync(assetId, cancellationToken);

    public Task<RenderTarget?> FindRenderTargetAsync(Guid assetId, Guid versionId, CancellationToken cancellationToken) =>
        assets.FindRenderTargetAsync(assetId, versionId, cancellationToken);

    public Task<RenderTarget?> FindOwnRenderTargetAsync(Guid ownerAccountId, Guid versionId, CancellationToken cancellationToken) =>
        assets.FindOwnRenderTargetAsync(ownerAccountId, versionId, cancellationToken);

    public async Task<bool> ClaimForRenderAsync(Guid assetId, Guid ownerAccountId, CancellationToken cancellationToken) =>
        !await assets.IsAccountErasedAsync(ownerAccountId, cancellationToken).ConfigureAwait(false)
        && await assets.MarkProcessingAsync(assetId, clock.UtcNow, cancellationToken).ConfigureAwait(false);

    public Task<byte[]?> ReadOriginalAsync(string objectKey, CancellationToken cancellationToken) =>
        objects.GetOriginalAsync(objectKey, cancellationToken);

    public async Task<bool> StoreRenditionsAsync(
        RenderTarget target,
        int orientedWidth,
        int orientedHeight,
        MetadataFindings metadata,
        IReadOnlyList<RenderedImage> rendered,
        CancellationToken cancellationToken)
    {
        var rows = new List<RenditionToWrite>(rendered.Count);

        foreach (var image in rendered)
        {
            var key = ObjectKeyGrammar.Rendition(target.AssetId, target.VersionId, image.Format, image.Width);
            var mediaType = ImageFormats.MediaTypeOf(image.Format);

            // A rendition already there is written again rather than skipped: the bytes are a pure function of the
            // original and the settings, so a re-run that overwrites them changes nothing, and a run interrupted
            // half-way through a format finishes properly.
            await objects.PutRenditionAsync(key, mediaType, image.Bytes, cancellationToken).ConfigureAwait(false);

            rows.Add(new RenditionToWrite(
                Guid.CreateVersion7(clock.UtcNow), image.Format, mediaType, image.Width, image.Height, image.Bytes.Length, key));
        }

        var now = clock.UtcNow;

        // Every rendition's bytes are under the asset's own prefix, so an erasure reaches them whether or not their
        // rows were written: unlike an original, a rendition cannot be orphaned out of an account's deletion.
        //
        // The rows and Media.MediaReady.v1 commit together (.claude/rules/messaging.md, "Publishing"). In
        // production this already runs inside the consumer host's transaction, which is why the transaction is
        // begun only when there is none: EF refuses a second one on the same connection.
        await using var transaction = context.Database.CurrentTransaction is null
            ? await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false)
            : null;

        // The asset may still have gone while this ran, if a deletion's first sweep passed between the claim and
        // here. Then nothing is written, and the erasure's next sweep takes the bytes just stored.
        if (!await assets.CompleteRenderAsync(
            target.AssetId, target.VersionId, orientedWidth, orientedHeight, metadata, rows, now, cancellationToken)
            .ConfigureAwait(false))
        {
            logger.LogInformation("Asset {AssetId} went while it was being rendered; nothing was written.", target.AssetId);

            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            }

            return false;
        }

        // Only now, and only for an asset that is really ready: the facts a page writes its <picture> from, so a
        // consumer renders the photograph from its own projection rather than calling Media while rendering.
        outbox.Enqueue(new MediaReadyV1(
            target.AssetId,
            target.VersionId,
            target.OwnerAccountId.ToString(),
            target.Purpose,
            orientedWidth,
            orientedHeight,
            target.AltText,
            target.RightsHolder,
            target.Attribution,
            now,
            [.. rows
                .OrderBy(rendition => rendition.Width)
                .Select(rendition => new MediaRenditionV1(
                    rendition.Id, rendition.Format, rendition.MediaType, rendition.Width, rendition.Height, rendition.ByteSize))]));

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    public Task RejectAsync(Guid assetId, string reason, CancellationToken cancellationToken) =>
        assets.RejectAsync(assetId, reason, clock.UtcNow, cancellationToken);

    public Task<ServableRendition?> FindServableRenditionAsync(Guid renditionId, CancellationToken cancellationToken) =>
        assets.FindServableRenditionAsync(renditionId, cancellationToken);

    public Task<byte[]?> ReadRenditionAsync(string objectKey, CancellationToken cancellationToken) =>
        objects.GetRenditionAsync(objectKey, cancellationToken);

    /// <summary>
    /// Tombstone, then sweep until nothing is left, then answer.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The tombstone is written and committed first, so every write path refuses from that moment
    /// (<see cref="StoreUploadAsync"/>, <see cref="ClaimForRenderAsync"/>). Only then are the bytes and the rows
    /// deleted, bytes first, because once a row is gone nothing names its objects.
    /// </para>
    /// <para>
    /// Then it sweeps again, and keeps sweeping while it finds anything: a request that had already passed its own
    /// tombstone check can still commit during the first pass, and Media must not tell Identity it is finished while
    /// one of those is in storage. The loop is bounded — every pass refuses more and creates nothing — and a pass
    /// that still finds rows after the last one is logged rather than hidden.
    /// </para>
    /// </remarks>
    public async Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        await assets.TombstoneAccountAsync(accountId, clock.UtcNow, cancellationToken).ConfigureAwait(false);

        var erased = 0;
        for (var pass = 0; pass < ErasurePasses; pass++)
        {
            var assetIds = await assets.ListAssetIdsOfAsync(accountId, cancellationToken).ConfigureAwait(false);
            if (assetIds.Count == 0)
            {
                break;
            }

            foreach (var assetId in assetIds)
            {
                await objects.DeleteAssetAsync(assetId, cancellationToken).ConfigureAwait(false);
            }

            // Exactly the assets whose bytes were just swept. Deleting every row the account has would delete one
            // that arrived during this pass and whose bytes nothing has touched, and the next pass would then find
            // no row to lead it to them.
            erased += await assets.EraseAssetsAsync(accountId, assetIds, cancellationToken).ConfigureAwait(false);

            if (pass == ErasurePasses - 1)
            {
                logger.LogError(
                    "An account's pictures were still arriving after {Passes} erasure passes; {Count} were erased in the last.",
                    ErasurePasses,
                    assetIds.Count);
            }
        }

        await TransportDataErasure.EraseAccountAsync(context, accountId.ToString(), cancellationToken).ConfigureAwait(false);
        await AnalyticsDataErasure.EraseAccountAsync(context, accountId, cancellationToken).ConfigureAwait(false);

        // Media's answer, in the same save as the last of the erasure, so Identity is told only if the erasure
        // committed (PC-53).
        outbox.Enqueue(new AccountDataErasedV1(accountId.ToString(), clock.UtcNow));
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return erased;
    }
}
