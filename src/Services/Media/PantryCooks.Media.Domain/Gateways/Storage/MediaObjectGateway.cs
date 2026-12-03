using PantryCooks.Media.Domain.Managers.Storage;

namespace PantryCooks.Media.Domain.Gateways.Storage;

/// <summary>
/// Media's one way to the bytes. Everything above it — Business, the DataLayer, the worker's handler — names an
/// asset, a version, a format and a width, and this turns those into the grammar's keys and the right container.
/// </summary>
/// <remarks>
/// It is the module's <c>*ObjectGateway</c>, the only class allowed to take <see cref="IPrivateObjectStore"/>
/// (<c>ObjectStoreBoundaryTests</c>). Originals and renditions are in different containers because they are
/// governed differently: an original is never served and keeps its camera metadata, a rendition is what the public
/// is shown and carries none.
/// </remarks>
internal interface IMediaObjectGateway
{
    /// <summary>Writes an upload's original. The key is the one <paramref name="objectKey"/> names, already granted.</summary>
    Task PutOriginalAsync(string objectKey, string mediaType, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken);

    /// <summary>The original's bytes, or null when the object is gone.</summary>
    Task<byte[]?> GetOriginalAsync(string objectKey, CancellationToken cancellationToken);

    Task PutRenditionAsync(string objectKey, string mediaType, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken);

    Task<byte[]?> GetRenditionAsync(string objectKey, CancellationToken cancellationToken);

    /// <summary>Every byte of one asset, originals and renditions alike. Returns how many objects went.</summary>
    Task<int> DeleteAssetAsync(Guid assetId, CancellationToken cancellationToken);

    /// <summary>Creates the two containers if they are not there. Idempotent; run at startup.</summary>
    Task EnsureContainersAsync(CancellationToken cancellationToken);
}

internal sealed class MediaObjectGateway(IPrivateObjectStore store, IObjectContainerInitializer containers) : IMediaObjectGateway
{
    public Task PutOriginalAsync(string objectKey, string mediaType, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
        store.PutAsync(ObjectKeyGrammar.OriginalsContainer, objectKey, mediaType, bytes, cancellationToken);

    public Task<byte[]?> GetOriginalAsync(string objectKey, CancellationToken cancellationToken) =>
        store.GetAsync(ObjectKeyGrammar.OriginalsContainer, objectKey, cancellationToken);

    public Task PutRenditionAsync(string objectKey, string mediaType, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
        store.PutAsync(ObjectKeyGrammar.RenditionsContainer, objectKey, mediaType, bytes, cancellationToken);

    public Task<byte[]?> GetRenditionAsync(string objectKey, CancellationToken cancellationToken) =>
        store.GetAsync(ObjectKeyGrammar.RenditionsContainer, objectKey, cancellationToken);

    public async Task<int> DeleteAssetAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var prefix = ObjectKeyGrammar.AssetPrefix(assetId);
        var deleted = await store.DeletePrefixAsync(ObjectKeyGrammar.OriginalsContainer, prefix, cancellationToken).ConfigureAwait(false);
        deleted += await store.DeletePrefixAsync(ObjectKeyGrammar.RenditionsContainer, prefix, cancellationToken).ConfigureAwait(false);
        return deleted;
    }

    public Task EnsureContainersAsync(CancellationToken cancellationToken) =>
        containers.EnsurePrivateContainersAsync(ObjectKeyGrammar.Containers, cancellationToken);
}
