using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Extensions.Logging;
using PantryCooks.Media.Domain.Managers.Storage;

namespace PantryCooks.Media.Domain.Gateways.Storage;

/// <summary>
/// The object store Media's bytes live in: private containers, no public access and no shared key ever handed out
/// (<c>.claude/rules/media.md</c>). Only a <c>*ObjectGateway</c> may take it, which
/// <c>ObjectStoreBoundaryTests</c> holds the service to, so no business rule and no controller can reach storage
/// directly.
/// </summary>
/// <remarks>
/// Every method checks its container and key against <see cref="ObjectKeyGrammar"/> before it touches the provider.
/// That is what makes "keys are built from server identifiers only" enforceable: a path assembled from a file name,
/// a caller's header or a model's answer does not match the grammar and is refused here, so there is no traversal to
/// find and no overlong name to truncate.
/// </remarks>
internal interface IPrivateObjectStore
{
    /// <summary>Writes <paramref name="bytes"/>, replacing whatever that key held. Keys are never reused across assets.</summary>
    Task PutAsync(string container, string key, string mediaType, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken);

    /// <summary>The object's bytes, or null when there is no such object.</summary>
    Task<byte[]?> GetAsync(string container, string key, CancellationToken cancellationToken);

    /// <summary>Deletes every object under a prefix the grammar produced. Returns how many went.</summary>
    Task<int> DeletePrefixAsync(string container, string keyPrefix, CancellationToken cancellationToken);
}

/// <summary>A container or key that <see cref="ObjectKeyGrammar"/> did not produce. A defect, not a user error.</summary>
internal sealed class ObjectKeyRefusedException(string message) : InvalidOperationException(message);

/// <summary>Object storage did not answer. The caller turns it into a 503; nothing was written.</summary>
internal sealed class ObjectStoreUnavailableException(string message, Exception innerException)
    : Exception(message, innerException);

internal sealed class BlobPrivateObjectStore(BlobServiceClient blobs, ILogger<BlobPrivateObjectStore> logger) : IPrivateObjectStore
{
    public async Task PutAsync(
        string container, string key, string mediaType, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        var blob = Blob(container, key);
        try
        {
            await blob.UploadAsync(
                BinaryData.FromBytes(bytes),
                new BlobUploadOptions
                {
                    HttpHeaders = new BlobHttpHeaders { ContentType = mediaType },
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (RequestFailedException exception)
        {
            // The key is safe to log — it is made of server ids — and the exception is not re-thrown to a caller.
            logger.LogError(exception, "Writing {Container}/{Key} failed.", container, key);
            throw new ObjectStoreUnavailableException("Object storage did not accept the write.", exception);
        }
    }

    public async Task<byte[]?> GetAsync(string container, string key, CancellationToken cancellationToken)
    {
        var blob = Blob(container, key);
        try
        {
            var download = await blob.DownloadContentAsync(cancellationToken).ConfigureAwait(false);
            return download.Value.Content.ToArray();
        }
        catch (RequestFailedException exception) when (exception.Status == 404)
        {
            return null;
        }
        catch (RequestFailedException exception)
        {
            logger.LogError(exception, "Reading {Container}/{Key} failed.", container, key);
            throw new ObjectStoreUnavailableException("Object storage did not answer the read.", exception);
        }
    }

    public async Task<int> DeletePrefixAsync(string container, string keyPrefix, CancellationToken cancellationToken)
    {
        if (!ObjectKeyGrammar.IsOwnContainer(container))
        {
            throw new ObjectKeyRefusedException($"'{container}' is not a container Media owns.");
        }

        // A prefix is the asset's own, so one listing cannot reach another asset's bytes however it was built.
        if (!ObjectKeyGrammar.IsWellFormedAssetPrefix(keyPrefix))
        {
            throw new ObjectKeyRefusedException("The prefix is not one ObjectKeyGrammar produced.");
        }

        var client = blobs.GetBlobContainerClient(container);
        var deleted = 0;

        try
        {
            var listing = client.GetBlobsAsync(BlobTraits.None, BlobStates.None, keyPrefix, cancellationToken);
            await foreach (var item in listing.ConfigureAwait(false))
            {
                var response = await client.GetBlobClient(item.Name)
                    .DeleteIfExistsAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
                if (response.Value)
                {
                    deleted++;
                }
            }
        }
        catch (RequestFailedException exception)
        {
            logger.LogError(exception, "Deleting {Container}/{Prefix} failed.", container, keyPrefix);
            throw new ObjectStoreUnavailableException("Object storage did not complete the deletion.", exception);
        }

        return deleted;
    }

    private BlobClient Blob(string container, string key)
    {
        if (!ObjectKeyGrammar.IsOwnContainer(container))
        {
            throw new ObjectKeyRefusedException($"'{container}' is not a container Media owns.");
        }

        if (!ObjectKeyGrammar.IsWellFormed(key))
        {
            throw new ObjectKeyRefusedException("The key is not one ObjectKeyGrammar produced.");
        }

        return blobs.GetBlobContainerClient(container).GetBlobClient(key);
    }
}
