using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Search.Contracts;
using PantryCooks.Search.Domain.Facade;

namespace PantryCooks.Search.Worker.Consumers;

/// <summary>
/// Writes recipes into the index as Search's copy now holds them (RP.1.13, PC-177). The durable half of indexing: the
/// command was written to Search's outbox in the same transaction as the copy changed, so the work survives a restart.
/// </summary>
/// <remarks>
/// Idempotent twice over: the inbox means a redelivery never reaches it, and indexing a recipe again writes the same
/// document. What is thrown is what a retry may cure: the engine or the database not answering.
/// </remarks>
internal sealed partial class IndexRecipesConsumer(ISearchIndexingFacade indexing, ILogger<IndexRecipesConsumer> logger)
    : IIntegrationMessageHandler<IndexRecipesV1>
{
    public async Task HandleAsync(IndexRecipesV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (message.RecipeIds is null || message.RecipeIds.Any(id => id == Guid.Empty))
        {
            throw new PoisonMessageException("The command does not name recipes.");
        }

        var written = await indexing.IndexRecipesAsync([.. message.RecipeIds.Distinct()], cancellationToken).ConfigureAwait(false);
        LogIndexed(logger, written, message.RecipeIds.Count);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Indexed {Written} of {Asked} recipes.")]
    private static partial void LogIndexed(ILogger logger, int written, int asked);
}

/// <summary>Replaces the index's synonyms with those Search's copy of Catalog says (PC-180). Idempotent: the whole set is replaced.</summary>
internal sealed partial class SyncSynonymsConsumer(ISearchIndexingFacade indexing, ILogger<SyncSynonymsConsumer> logger)
    : IIntegrationMessageHandler<SyncSynonymsV1>
{
    public async Task HandleAsync(SyncSynonymsV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        LogSynced(logger, await indexing.SyncSynonymsAsync(cancellationToken).ConfigureAwait(false));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The index's synonyms were replaced; {Words} words have synonyms.")]
    private static partial void LogSynced(ILogger logger, int words);
}
