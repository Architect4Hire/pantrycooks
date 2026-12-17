using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain.Facade;

namespace PantryCooks.Identity.Api.Consumers;

/// <summary>
/// Editorial has erased its part of a deleted account (PC-53): who wrote each piece of editorial content and who took
/// each recorded action on it (AD-01, RP.4.1). Identity records the answer and, once every service in
/// <see cref="AccountDeletionParticipants.All"/> has answered, marks the deletion complete.
/// </summary>
/// <remarks>
/// One handler per participant, beside <see cref="MediaAccountDataErasedConsumer"/> and the rest: each service's
/// <c>AccountDataErased</c> is its own contract on its own topic, and the service it speaks for is named here, in
/// code, rather than taken from the message.
/// </remarks>
internal sealed class EditorialAccountDataErasedConsumer(IAccountDeletionFacade deletions)
    : IIntegrationMessageHandler<Editorial.Contracts.AccountDataErasedV1>
{
    public async Task HandleAsync(
        Editorial.Contracts.AccountDataErasedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (!Guid.TryParse(message.AccountId, out _))
        {
            throw new PoisonMessageException("The account id in the message is not an account id.");
        }

        await deletions
            .RecordErasureAnswerAsync(message.AccountId, AccountDeletionParticipants.Editorial, cancellationToken)
            .ConfigureAwait(false);
    }
}
