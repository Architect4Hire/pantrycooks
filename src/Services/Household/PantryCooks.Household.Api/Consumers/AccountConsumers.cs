using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Identity.Contracts;

namespace PantryCooks.Household.Api.Consumers;

/// <summary>
/// A new account gets its personal household (<c>.claude/rules/tenancy.md</c>, "Resolution"). Delivered twice it makes
/// one, and delivered after the account's deletion it makes none.
/// </summary>
internal sealed partial class AccountRegisteredConsumer(
    IHouseholdAccountFacade accounts, ILogger<AccountRegisteredConsumer> logger)
    : IIntegrationMessageHandler<AccountRegisteredV1>
{
    public async Task HandleAsync(AccountRegisteredV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        AccountMessages.RequireAccountId(message.AccountId);

        if (!await accounts.WelcomeAsync(message.AccountId, cancellationToken).ConfigureAwait(false))
        {
            LogGone(logger);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "An account was deleted before its registration arrived; it was given no household.")]
    private static partial void LogGone(ILogger logger);
}

/// <summary>
/// Household's part of an account's deletion (PC-53): everything the account had here goes, what it owned is passed on,
/// and <c>Household.AccountDataErased.v1</c> is one of the answers Identity waits for.
/// </summary>
/// <remarks>
/// The consumer host runs this inside a transaction and records the message in the inbox in that same transaction, so
/// the erasure and the answer commit together or not at all. An account Household never heard of still answers.
/// </remarks>
internal sealed partial class AccountDeletionRequestedConsumer(
    IHouseholdAccountFacade accounts, ILogger<AccountDeletionRequestedConsumer> logger)
    : IIntegrationMessageHandler<AccountDeletionRequestedV1>
{
    public async Task HandleAsync(AccountDeletionRequestedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        AccountMessages.RequireAccountId(message.AccountId);

        LogErased(logger, await accounts.EraseAccountAsync(message.AccountId, cancellationToken).ConfigureAwait(false));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Took a deleted account out of {Count} households.")]
    private static partial void LogErased(ILogger logger, int count);
}

file static class AccountMessages
{
    /// <summary>An id that is not one will never become one, however often it is delivered.</summary>
    public static void RequireAccountId(string accountId)
    {
        if (!Guid.TryParse(accountId, out _))
        {
            throw new PoisonMessageException("The account id in the message is not an account id.");
        }
    }
}
