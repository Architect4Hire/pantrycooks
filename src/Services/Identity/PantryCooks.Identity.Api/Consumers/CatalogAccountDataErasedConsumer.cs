using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain.Facade;

namespace PantryCooks.Identity.Api.Consumers;

/// <summary>
/// Catalog has erased its part of a deleted account (PC-53): the actor of every admin action it recorded (RP.3.1).
/// Identity records the answer and, once every service in <see cref="AccountDeletionParticipants.All"/> has answered,
/// marks the deletion complete.
/// </summary>
/// <remarks>
/// One handler per participant, beside <see cref="MediaAccountDataErasedConsumer"/> and
/// <see cref="RecipesAccountDataErasedConsumer"/>: each service's <c>AccountDataErased</c> is its own contract on its
/// own topic, and the service it speaks for is named here, in code, rather than taken from the message.
/// </remarks>
internal sealed class CatalogAccountDataErasedConsumer(IAccountDeletionFacade deletions)
    : IIntegrationMessageHandler<Catalog.Contracts.AccountDataErasedV1>
{
    public async Task HandleAsync(
        Catalog.Contracts.AccountDataErasedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (!Guid.TryParse(message.AccountId, out _))
        {
            throw new PoisonMessageException("The account id in the message is not an account id.");
        }

        await deletions
            .RecordErasureAnswerAsync(message.AccountId, AccountDeletionParticipants.Catalog, cancellationToken)
            .ConfigureAwait(false);
    }
}
