using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain.Facade;
using PantryCooks.Media.Contracts;

namespace PantryCooks.Identity.Api.Consumers;

/// <summary>
/// Media has erased its part of a deleted account (PC-53). Identity records the answer and, once every service in
/// <see cref="AccountDeletionParticipants.All"/> has answered, marks the deletion complete.
/// </summary>
/// <remarks>
/// <para>
/// One handler per participant rather than one shared one: each service's <c>AccountDataErased</c> is its own
/// contract on its own topic, and a service joining the workflow adds its handler beside this one. The service it
/// speaks for is named here, in code, rather than taken from the message — a message cannot vouch for which service
/// sent it any more than it can for which account it is about.
/// </para>
/// <para>
/// A message about a deletion Identity no longer has a tombstone for is recorded and completes nothing: a replay
/// long after the fact is not evidence that a new deletion finished.
/// </para>
/// </remarks>
internal sealed class MediaAccountDataErasedConsumer(IAccountDeletionFacade deletions)
    : IIntegrationMessageHandler<AccountDataErasedV1>
{
    public async Task HandleAsync(AccountDataErasedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (!Guid.TryParse(message.AccountId, out _))
        {
            throw new PoisonMessageException("The account id in the message is not an account id.");
        }

        await deletions
            .RecordErasureAnswerAsync(message.AccountId, AccountDeletionParticipants.Media, cancellationToken)
            .ConfigureAwait(false);
    }
}
