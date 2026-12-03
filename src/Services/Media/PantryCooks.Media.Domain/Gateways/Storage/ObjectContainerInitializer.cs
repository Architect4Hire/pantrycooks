using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PantryCooks.Media.Domain.Managers.Storage;

namespace PantryCooks.Media.Domain.Gateways.Storage;

/// <summary>Creates the containers a service owns, private, if the account does not have them yet.</summary>
internal interface IObjectContainerInitializer
{
    Task EnsurePrivateContainersAsync(IEnumerable<string> containers, CancellationToken cancellationToken);
}

/// <summary>
/// A container is created with <see cref="PublicAccessType.None"/> and never anything else: a container anyone could
/// read would publish every original, metadata and all (<c>.claude/rules/media.md</c>). Stated here rather than left
/// to the provider's default, so the guarantee is in the code that makes the container.
/// </summary>
internal sealed class BlobObjectContainerInitializer(BlobServiceClient blobs, ILogger<BlobObjectContainerInitializer> logger)
    : IObjectContainerInitializer
{
    public async Task EnsurePrivateContainersAsync(IEnumerable<string> containers, CancellationToken cancellationToken)
    {
        foreach (var container in containers)
        {
            try
            {
                await blobs.GetBlobContainerClient(container)
                    .CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (RequestFailedException exception)
            {
                // Said, not fatal: a service starts with its dependencies unavailable and recovers
                // (.claude/rules/services.md, "Operation"). An upload meanwhile is refused with a 503.
                logger.LogWarning(exception, "Could not ensure the {Container} container exists.", container);
            }
        }
    }
}

/// <summary>
/// Creates Media's containers once the host starts, in the Api and in the Worker alike, because either may be the
/// first to run on a new machine.
/// </summary>
/// <remarks>
/// It takes the initializer, which is a singleton, rather than the object gateway, which is scoped: a hosted service
/// is a singleton and cannot hold a scoped service. Creating containers needs no request, so there is nothing here
/// a scope would be for.
/// </remarks>
internal sealed class MediaStorageInitializer(IObjectContainerInitializer containers) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) =>
        containers.EnsurePrivateContainersAsync(ObjectKeyGrammar.Containers, cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
