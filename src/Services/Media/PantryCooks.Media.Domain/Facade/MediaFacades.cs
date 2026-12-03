using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Media.Domain.Business;
using PantryCooks.Media.Domain.Data;
using PantryCooks.Media.Domain.Managers.Assets;

namespace PantryCooks.Media.Domain.Facade;

/// <summary>
/// Uploading a picture, and reading one back (<c>/api/v1/media</c>). The account is the session's, read from the
/// gateway's user token and never from the request (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </summary>
public interface IMediaFacade
{
    /// <summary>
    /// Takes one upload: inspects it, has it scanned, stores the original and asks for its renditions. The asset
    /// comes back before the renditions exist, so a page shows it as still working.
    /// </summary>
    Task<OperationResult<MediaAssetServiceModel>> UploadAsync(
        UploadMediaViewModel input, UploadContent content, CancellationToken cancellationToken);

    /// <summary>
    /// One asset. The owner sees theirs in any state; anyone else, signed in or not, sees it only once it is ready.
    /// Either way the answer for something they may not see is the same as for something that is not there.
    /// </summary>
    Task<OperationResult<MediaAssetServiceModel>> GetAsync(Guid assetId, CancellationToken cancellationToken);

    /// <summary>One rendition's bytes, for anyone, when its asset is ready. An original is never served.</summary>
    Task<OperationResult<RenditionContent>> GetRenditionAsync(Guid renditionId, CancellationToken cancellationToken);
}

/// <summary>
/// The rendering half of the pipeline, called by the worker's handler for <c>Media.ProcessAsset.v1</c> and by
/// nothing else.
/// </summary>
public interface IMediaProcessingFacade
{
    Task<RenderResult> RenderAsync(Guid assetId, Guid versionId, string accountId, CancellationToken cancellationToken);
}

/// <summary>
/// Media's part of an account's deletion (PC-53), called by its handler for
/// <c>Identity.AccountDeletionRequested.v1</c>.
/// </summary>
public interface IMediaErasureFacade
{
    /// <summary>
    /// Erases every picture of the account, bytes and rows, and publishes Media's answer. Idempotent: an account with
    /// nothing left still answers, because the inbox is what makes a delivery happen once and Identity is still owed
    /// the reply.
    /// </summary>
    /// <returns>How many assets were erased.</returns>
    Task<int> EraseAccountAsync(string accountId, CancellationToken cancellationToken);
}

internal sealed class MediaFacade(
    IMediaUploadBusiness uploads, IMediaReadBusiness reads, ICurrentCaller caller) : IMediaFacade
{
    public async Task<OperationResult<MediaAssetServiceModel>> UploadAsync(
        UploadMediaViewModel input, UploadContent content, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await uploads.UploadAsync(accountId, input, content, cancellationToken).ConfigureAwait(false)
            : Unowned();

    public async Task<OperationResult<MediaAssetServiceModel>> GetAsync(Guid assetId, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await reads.GetOwnAsync(accountId, assetId, cancellationToken).ConfigureAwait(false) switch
            {
                // Their own, in any state; otherwise whatever anyone may see, so an editor reading someone else's
                // published picture is answered and a draft of it is not.
                { Succeeded: true } own => own,
                _ => await reads.GetReadyAsync(assetId, cancellationToken).ConfigureAwait(false),
            }
            : await reads.GetReadyAsync(assetId, cancellationToken).ConfigureAwait(false);

    public Task<OperationResult<RenditionContent>> GetRenditionAsync(Guid renditionId, CancellationToken cancellationToken) =>
        reads.GetRenditionAsync(renditionId, cancellationToken);

    /// <summary>Only a person uploads: a user token, never a service acting for one.</summary>
    private Guid? CallerAccount() =>
        caller.IsUser && Guid.TryParse(caller.AccountId, out var accountId) ? accountId : null;

    private static OperationError Unowned() =>
        OperationError.Of(MediaErrorCodes.AssetNotFound, "There is no such picture.");
}

internal sealed class MediaProcessingFacade(IMediaProcessingBusiness processing) : IMediaProcessingFacade
{
    public Task<RenderResult> RenderAsync(Guid assetId, Guid versionId, string accountId, CancellationToken cancellationToken) =>
        Guid.TryParse(accountId, out var owner)
            ? processing.RenderAsync(assetId, versionId, owner, cancellationToken)
            : Task.FromResult(RenderResult.Unknown);
}

internal sealed class MediaErasureFacade(IMediaDataLayer media) : IMediaErasureFacade
{
    public Task<int> EraseAccountAsync(string accountId, CancellationToken cancellationToken) =>
        Guid.TryParse(accountId, out var account)
            ? media.EraseAccountAsync(account, cancellationToken)

            // An account id the producer's outbox wrote is still checked to be one (.claude/rules/messaging.md).
            : throw new ArgumentException("Not an account id.", nameof(accountId));
}
