using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Commerce.Domain.Facade;
using PantryCooks.Identity.Contracts;

namespace PantryCooks.Commerce.Api.Consumers;

/// <summary>
/// Commerce's part of an account's deletion (PC-53): it clears the account from every recorded action and publishes
/// <c>Commerce.AccountDataErased.v1</c>, one of the answers Identity waits for before the deletion is complete.
/// </summary>
/// <remarks>
/// The consumer host runs this inside a transaction and records the message in the inbox in that same transaction, so
/// the erasure and the answer commit together or not at all. An account that never changed a link still answers.
/// </remarks>
internal sealed partial class AccountDeletionRequestedConsumer(
    ICommerceErasureFacade erasure, ILogger<AccountDeletionRequestedConsumer> logger)
    : IIntegrationMessageHandler<AccountDeletionRequestedV1>
{
    public async Task HandleAsync(AccountDeletionRequestedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (!Guid.TryParse(message.AccountId, out _))
        {
            // An id that is not one will never become one, however often it is delivered.
            throw new PoisonMessageException("The account id in the message is not an account id.");
        }

        LogCleared(logger, await erasure.EraseAccountAsync(message.AccountId, cancellationToken).ConfigureAwait(false));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Cleared a deleted account from {Count} recorded actions.")]
    private static partial void LogCleared(ILogger logger, int count);
}
