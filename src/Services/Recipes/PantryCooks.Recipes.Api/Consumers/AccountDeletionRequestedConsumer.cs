using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Identity.Contracts;
using PantryCooks.Recipes.Domain.Facade;

namespace PantryCooks.Recipes.Api.Consumers;

/// <summary>
/// Recipes' part of an account's deletion (PC-53, PC-101): it erases the projected pictures the account uploaded,
/// takes them off the recipes that showed them, and publishes <c>Recipes.AccountDataErased.v1</c>, which is what
/// lets Identity complete the deletion.
/// </summary>
/// <remarks>
/// <para>
/// The consumer host runs this inside a transaction and records the message in the inbox in that same transaction,
/// so a duplicate delivery never reaches it and the erasure and Recipes' answer commit together or not at all
/// (<c>.claude/rules/messaging.md</c>, "Consuming").
/// </para>
/// <para>
/// An account that uploaded nothing still answers. Identity is owed a reply from every participating service, and
/// "nothing to erase" is a complete answer.
/// </para>
/// <para>
/// The recipes themselves are not deleted. They are published content, and a recipe losing a photograph is the
/// picture's erasure reaching the page — not the recipe being the account's. What a deletion does to a recipe's
/// byline is RP.1.7's question, with the author.
/// </para>
/// </remarks>
internal sealed class AccountDeletionRequestedConsumer(
    IRecipeErasureFacade erasure, ILogger<AccountDeletionRequestedConsumer> logger)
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

        // The count, never the pictures or what they were of.
        logger.LogInformation("Erased {Count} projected pictures for a deleted account.", erased);
    }
}
