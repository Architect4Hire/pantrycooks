using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain.Facade;

namespace PantryCooks.Identity.Api.Consumers;

/// <summary>
/// The AI service has erased its part of a deleted account (PC-53): the account's AI allowance, the periods it was
/// spent over, the holds taken against them, the work asked for and the provenance of every provider call made for it
/// (RP.3.3). Identity records the answer and, once every service in
/// <see cref="AccountDeletionParticipants.All"/> has answered, marks the deletion complete.
/// </summary>
/// <remarks>
/// <para>
/// One handler per participant, beside <see cref="MediaAccountDataErasedConsumer"/>,
/// <see cref="RecipesAccountDataErasedConsumer"/>, <see cref="CatalogAccountDataErasedConsumer"/> and
/// <see cref="CommunityAccountDataErasedConsumer"/>: each service's <c>AccountDataErased</c> is its own contract on
/// its own topic, and the service it speaks for is named here, in code, rather than taken from the message.
/// </para>
/// <para>
/// This handler and the AI service's name on <see cref="AccountDeletionParticipants.All"/> land in the same change as
/// the AI service itself. A participant added to that list with nothing here to record its answer would make every
/// account deletion wait for ever — the blocker RP.3.2's review found, and the reason the two halves are never
/// separated.
/// </para>
/// </remarks>
internal sealed class AiAccountDataErasedConsumer(IAccountDeletionFacade deletions)
    : IIntegrationMessageHandler<Ai.Contracts.AccountDataErasedV1>
{
    public async Task HandleAsync(
        Ai.Contracts.AccountDataErasedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (!Guid.TryParse(message.AccountId, out _))
        {
            throw new PoisonMessageException("The account id in the message is not an account id.");
        }

        await deletions
            .RecordErasureAnswerAsync(message.AccountId, AccountDeletionParticipants.Ai, cancellationToken)
            .ConfigureAwait(false);
    }
}
