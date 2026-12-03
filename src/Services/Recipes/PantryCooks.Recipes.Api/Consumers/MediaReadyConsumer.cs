using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Domain.Facade;

namespace PantryCooks.Recipes.Api.Consumers;

/// <summary>
/// Media has finished a picture (RP.1.2): its size, the words beside it and every rendition go into Recipes' own
/// projection, which is what a recipe page's <c>&lt;picture&gt;</c> is written from and what a picture is checked
/// against before a recipe may name it.
/// </summary>
/// <remarks>
/// <para>
/// The consumer host runs this inside a transaction and records the message in the inbox in that same transaction,
/// so a duplicate delivery never reaches it and the projection and the inbox row commit together or not at all
/// (<c>.claude/rules/messaging.md</c>, "Consuming"). Out-of-order deliveries are the projection's own concern: it
/// keeps the event's <c>OccurredAt</c> and ignores anything older.
/// </para>
/// <para>
/// Nothing is fetched from Media here. The event carries the facts, so a recipe page's photograph does not depend
/// on Media answering while the page renders (<c>.claude/rules/seo-ssr.md</c>).
/// </para>
/// </remarks>
internal sealed class MediaReadyConsumer(
    IRecipePictureFacade pictures, ILogger<MediaReadyConsumer> logger)
    : IIntegrationMessageHandler<MediaReadyV1>
{
    public async Task HandleAsync(MediaReadyV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(context);

        if (message.AssetId == Guid.Empty || message.AssetVersionId == Guid.Empty)
        {
            // An id that is not one will never become one, however often it is delivered.
            throw new PoisonMessageException("The asset id in the message is not an asset id.");
        }

        var kept = await pictures
            .ApplyReadyPictureAsync(message, context.OccurredAt, cancellationToken)
            .ConfigureAwait(false);

        if (!kept)
        {
            // Not an error to retry: the picture was for a purpose this service does not know, or arrived without a
            // rendition. Counted in the log, never with the picture's words in it.
            logger.LogInformation("A ready picture was not projected.");
        }
    }
}
