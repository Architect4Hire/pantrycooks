using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Media.Contracts;
using PantryCooks.Media.Domain.Business;
using PantryCooks.Media.Domain.Facade;

namespace PantryCooks.Media.Worker.Consumers;

/// <summary>
/// Strips one stored original and writes its renditions (RP.1.1). The durable half of the pipeline: the command was
/// written to Media's outbox in the upload's own transaction, so the work survives the request that asked for it.
/// </summary>
/// <remarks>
/// <para>
/// Idempotent twice over. The inbox means a re-delivery of the same message never reaches the handler at all; and
/// the rendering itself finds an asset that is already ready and writes nothing, so a run interrupted half-way
/// through a format finishes properly on the next command rather than duplicating what it wrote.
/// </para>
/// <para>
/// A failure that will never succeed — an original no decoder reads, one missing from storage — is not thrown: the
/// asset is marked rejected with the reason its owner is shown, which is a result rather than a dead letter. What
/// is thrown is what a retry may cure: storage not answering, the database not answering.
/// </para>
/// </remarks>
internal sealed class ProcessAssetConsumer(
    IMediaProcessingFacade processing, ILogger<ProcessAssetConsumer> logger)
    : IIntegrationMessageHandler<ProcessAssetV1>
{
    public async Task HandleAsync(ProcessAssetV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (message.AssetId == Guid.Empty || message.AssetVersionId == Guid.Empty || !Guid.TryParse(message.AccountId, out _))
        {
            throw new PoisonMessageException("The command does not name an asset, a version and an account.");
        }

        var result = await processing
            .RenderAsync(message.AssetId, message.AssetVersionId, message.AccountId, cancellationToken)
            .ConfigureAwait(false);

        switch (result)
        {
            case RenderResult.Rendered:
                logger.LogInformation("Rendered asset {AssetId}.", message.AssetId);
                break;

            case RenderResult.AlreadySettled:
                logger.LogInformation("Asset {AssetId} was already settled; this delivery wrote nothing.", message.AssetId);
                break;

            case RenderResult.Rejected:
                logger.LogWarning("Asset {AssetId} was rejected by the pipeline.", message.AssetId);
                break;

            default:
                // No such version, or one belonging to another account. Nothing will ever come of it, and the row
                // may simply have been erased with its account while this message waited.
                logger.LogWarning("The command named an asset or version Media does not have; nothing was done.");
                break;
        }
    }
}
