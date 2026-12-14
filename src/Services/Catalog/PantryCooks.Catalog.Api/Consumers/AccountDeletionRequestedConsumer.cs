using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Catalog.Domain.Facade;
using PantryCooks.Identity.Contracts;

namespace PantryCooks.Catalog.Api.Consumers;

/// <summary>
/// Catalog's part of an account's deletion (PC-53): it clears the account from every admin action it recorded and
/// publishes <c>Catalog.AccountDataErased.v1</c>, which is one of the answers Identity waits for before the deletion
/// is complete.
/// </summary>
/// <remarks>
/// <para>
/// Catalog held nothing about anyone until RP.3.1 recorded who changed an ingredient (PC-62), which is why it joins
/// the workflow in that change rather than earlier. The ingredients themselves are platform reference data and are
/// not touched: what an editor wrote about a food is not the editor's.
/// </para>
/// <para>
/// The consumer host runs this inside a transaction and records the message in the inbox in that same transaction,
/// so a duplicate delivery never reaches it and the erasure and Catalog's answer commit together or not at all
/// (<c>.claude/rules/messaging.md</c>, "Consuming").
/// </para>
/// <para>
/// An account that never edited the catalogue still answers. Identity is owed a reply from every participating
/// service, and "nothing to erase" is a complete answer.
/// </para>
/// </remarks>
internal sealed class AccountDeletionRequestedConsumer(
    ICatalogErasureFacade erasure, ILogger<AccountDeletionRequestedConsumer> logger)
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

        var anonymised = await erasure.EraseAccountAsync(message.AccountId, cancellationToken).ConfigureAwait(false);

        // The count, never what was done or to which ingredient.
        logger.LogInformation("Cleared the actor from {Count} recorded actions for a deleted account.", anonymised);
    }
}
