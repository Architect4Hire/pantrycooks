using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Recipes.Contracts;

namespace PantryCooks.Community.Api.Consumers;

/// <summary>
/// An account has sent a recipe for moderation (RP.3.2, AD-02): it goes into the queue, waiting for a person. This
/// is the only way a recipe submission reaches the queue — Community offers no route that puts something in it
/// (<c>.claude/rules/community.md</c>, "Moderation").
/// </summary>
/// <remarks>
/// <para>
/// Run inside the consumer host's transaction, with the message recorded in the inbox in that same transaction, so a
/// duplicate delivery never reaches it. A submission already waiting, or already judged, changes nothing; one whose
/// changes were asked for and which the author sent back is waiting again.
/// </para>
/// <para>
/// <b>Nothing publishes this event yet</b>: Recipes has no route that submits a recipe until RP.3.5 builds the
/// guided form (CM-01, PC-255). The queue is therefore empty in a live run, and this consumer is the path the first
/// submission will travel.
/// </para>
/// </remarks>
internal sealed class RecipeSubmittedConsumer(IModerationIntakeFacade intake)
    : IIntegrationMessageHandler<RecipeSubmittedV1>
{
    public async Task HandleAsync(
        RecipeSubmittedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (await intake.QueueRecipeSubmissionAsync(message, cancellationToken).ConfigureAwait(false) is null)
        {
            // A producer defect no retry will cure: no recipe, no version, or no title to show the moderator.
            throw new PoisonMessageException("The submitted recipe cannot be queued: it names no recipe, version or title.");
        }
    }
}
