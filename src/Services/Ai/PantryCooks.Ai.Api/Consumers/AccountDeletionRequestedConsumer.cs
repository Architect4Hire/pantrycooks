using Microsoft.Extensions.Logging;
using PantryCooks.Ai.Domain.Facade;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Identity.Contracts;

namespace PantryCooks.Ai.Api.Consumers;

/// <summary>
/// The AI service's part of an account's deletion (PC-53): it deletes everything the <c>ai</c> schema holds about the
/// account and publishes <c>Ai.AccountDataErased.v1</c>, which is one of the answers Identity waits for before the
/// deletion is complete.
/// </summary>
/// <remarks>
/// <para>
/// Everything goes, rather than losing whom it names: unlike a moderation decision or a published recipe, an
/// allowance and the provenance of the calls it paid for are the account's own data and nothing else's, so there is
/// no row here worth keeping without its person (<c>AccountErasure.Delete</c>).
/// </para>
/// <para>
/// The AI service joins the workflow in the change that creates it, because the allowance is the first thing it holds
/// about anyone — and because a service added to <c>AccountDeletionParticipants.All</c> without a consumer in
/// Identity for its answer would make every deletion wait for ever, which is the blocker RP.3.2's review found.
/// </para>
/// <para>
/// The consumer host runs this inside a transaction and records the message in the inbox in that same transaction, so
/// a duplicate delivery never reaches it and the erasure and the answer commit together or not at all. An account
/// that never used AI still answers: Identity is owed a reply from every participating service, and "nothing to
/// erase" is a complete answer.
/// </para>
/// </remarks>
internal sealed partial class AccountDeletionRequestedConsumer(
    IAiErasureFacade erasure, ILogger<AccountDeletionRequestedConsumer> logger)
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

        // The count, never the kinds of work or what any of it was about.
        LogErased(logger, await erasure.EraseAccountAsync(message.AccountId, cancellationToken).ConfigureAwait(false));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Erased {Count} AI rows for a deleted account.")]
    private static partial void LogErased(ILogger logger, int count);
}
