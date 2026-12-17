using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Editorial.Domain.Facade;
using PantryCooks.Identity.Contracts;

namespace PantryCooks.Editorial.Api.Consumers;

/// <summary>
/// Editorial's part of an account's deletion (PC-53): it clears the account from every piece it wrote — and the
/// editor's words written to it — and publishes <c>Editorial.AccountDataErased.v1</c>, which is one of the answers
/// Identity waits for before the deletion is complete.
/// </summary>
/// <remarks>
/// <para>
/// The pieces stay and lose whom they name (<c>AccountErasure.Anonymize</c>): a published article is content the site
/// keeps and it loses its byline, exactly as a recipe does (PC-137), and a draft deleted out from under an editor's
/// review would be a URL that stopped working because somebody closed their account. Editorial joins the workflow in
/// the change that creates it, because who wrote each piece is the first thing it has ever held about anyone.
/// </para>
/// <para>
/// The consumer host runs this inside a transaction and records the message in the inbox in that same transaction, so
/// a duplicate delivery never reaches it and the erasure and Editorial's answer commit together or not at all.
/// </para>
/// <para>
/// An account that never wrote anything still answers. Identity is owed a reply from every participating service, and
/// "nothing to erase" is a complete answer.
/// </para>
/// </remarks>
internal sealed partial class AccountDeletionRequestedConsumer(
    IEditorialErasureFacade erasure, ILogger<AccountDeletionRequestedConsumer> logger)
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

        // The count, never what was written.
        LogCleared(logger, await erasure.EraseAccountAsync(message.AccountId, cancellationToken).ConfigureAwait(false));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Cleared a deleted account from {Count} editorial pieces.")]
    private static partial void LogCleared(ILogger logger, int count);
}
