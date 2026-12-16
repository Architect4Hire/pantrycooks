using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Media.Contracts;

namespace PantryCooks.Community.Api.Consumers;

/// <summary>
/// Media has finished a review's photograph (CM-04, RP.3.8): its size, the words beside it and every rendition go
/// into Community's own projection, which is what a recipe's made-it gallery is drawn from and what a picture is
/// checked against before a check-in may name it.
/// </summary>
/// <remarks>
/// <para>
/// The consumer host runs this inside a transaction and records the message in the inbox in that same transaction,
/// so a duplicate delivery never reaches it and the projection and the inbox row commit together or not at all
/// (<c>.claude/rules/messaging.md</c>, "Consuming"). Out-of-order deliveries are the projection's own concern: it
/// keeps the event's <c>OccurredAt</c> and ignores anything older.
/// </para>
/// <para>
/// Nothing is fetched from Media here. The event carries the facts, so a recipe page's gallery does not depend on
/// Media answering while the page renders (<c>.claude/rules/seo-ssr.md</c>).
/// </para>
/// <para>
/// Only a <c>review-photo</c> is kept. Recipes keeps every purpose because its own read decides from it (RP.1.2);
/// Community has one thing to draw, and a copy of a recipe's hero picture here would be rows nothing reads and an
/// account's deletion still has to find.
/// </para>
/// </remarks>
internal sealed class MediaReadyConsumer(
    ICommunityPictureFacade pictures, ILogger<MediaReadyConsumer> logger)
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
            // Not an error to retry: the picture was for a purpose Community does not show, arrived without a
            // rendition, or belongs to an account whose pictures are already erased. Counted in the log, never with
            // the picture's words in it.
            logger.LogInformation("A ready picture was not projected.");
        }
    }
}
