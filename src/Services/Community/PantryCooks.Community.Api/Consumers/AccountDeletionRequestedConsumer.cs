using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Identity.Contracts;

namespace PantryCooks.Community.Api.Consumers;

/// <summary>
/// Community's part of an account's deletion (PC-53): it clears the account from the moderation queue — what it
/// submitted and what it decided — and publishes <c>Community.AccountDataErased.v1</c>, which is one of the answers
/// Identity waits for before the deletion is complete.
/// </summary>
/// <remarks>
/// <para>
/// The rows stay and lose whom they name (<c>AccountErasure.Anonymize</c>): a moderation decision is the record of
/// what the platform did, and an audit of it outlives the people in it. Community joins the workflow in the change
/// that creates it, because the queue is the first thing it has ever held about anyone.
/// </para>
/// <para>
/// The consumer host runs this inside a transaction and records the message in the inbox in that same transaction, so
/// a duplicate delivery never reaches it and the erasure and Community's answer commit together or not at all.
/// </para>
/// <para>
/// An account that never submitted anything and never decided anything still answers. Identity is owed a reply from
/// every participating service, and "nothing to erase" is a complete answer.
/// </para>
/// </remarks>
internal sealed partial class AccountDeletionRequestedConsumer(
    ICommunityErasureFacade erasure, ILogger<AccountDeletionRequestedConsumer> logger)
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

        // The count, never what was submitted or decided.
        LogCleared(logger, await erasure.EraseAccountAsync(message.AccountId, cancellationToken).ConfigureAwait(false));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Cleared a deleted account from {Count} moderation rows.")]
    private static partial void LogCleared(ILogger logger, int count);
}
