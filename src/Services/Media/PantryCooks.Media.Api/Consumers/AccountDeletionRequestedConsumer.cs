using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Identity.Contracts;
using PantryCooks.Media.Domain.Facade;

namespace PantryCooks.Media.Api.Consumers;

/// <summary>
/// Media's part of an account's deletion (PC-53): it deletes every picture of the account — the rows and the bytes —
/// and publishes <c>Media.AccountDataErased.v1</c>, which is what lets Identity complete the deletion.
/// </summary>
/// <remarks>
/// <para>
/// The consumer host runs this inside a transaction and records the message in the inbox in that same transaction,
/// so a duplicate delivery never reaches it and the erasure and Media's answer commit together or not at all
/// (<c>.claude/rules/messaging.md</c>, "Consuming").
/// </para>
/// <para>
/// An account with no pictures still answers. Identity is owed a reply from every participating service, and
/// "nothing to erase" is a complete answer.
/// </para>
/// <para>
/// The erasure writes Media's own tombstone for the account first, so every write path refuses from that moment, and
/// only then deletes — the bytes before the rows, so nothing is left in storage that no row names. It sweeps again
/// before answering, because a request already in flight can still commit during the first pass
/// (<c>MediaDataLayer.EraseAccountAsync</c>). A storage failure throws, which is transient: the delivery is retried,
/// and the retry finds whatever is left.
/// </para>
/// </remarks>
internal sealed class AccountDeletionRequestedConsumer(
    IMediaErasureFacade erasure, ILogger<AccountDeletionRequestedConsumer> logger)
    : IIntegrationMessageHandler<AccountDeletionRequestedV1>
{
    public async Task HandleAsync(
        AccountDeletionRequestedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (!Guid.TryParse(message.AccountId, out _))
        {
            // An id that is not one will never become one, however often it is delivered.
            throw new PoisonMessageException("The account id in the message is not an account id.");
        }

        var erased = await erasure.EraseAccountAsync(message.AccountId, cancellationToken).ConfigureAwait(false);

        // The count, never the account's pictures or what they were of.
        logger.LogInformation("Erased {Count} assets for a deleted account.", erased);
    }
}
