using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Community.Contracts;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Api.Consumers;

/// <summary>
/// A moderator has decided about a submitted recipe (RP.3.2, AD-02): Recipes publishes it, hides it, or sends it
/// back to its author. This is the only way a recipe reaches <c>published</c> or <c>hidden</c> from moderation —
/// only the service that owns the recipe changes its state (<c>.claude/rules/community.md</c>, "Moderation").
/// </summary>
/// <remarks>
/// <para>
/// Run inside the consumer host's transaction, with the message recorded in the inbox in that same transaction, so a
/// duplicate delivery never reaches it. It is idempotent beyond that too: a recipe already in the state the decision
/// asks for is left alone, and a decision about a version the recipe has since moved on from writes nothing.
/// </para>
/// <para>
/// The event carries no reason, and nothing here stores one: why a moderator decided as they did is the queue item's,
/// in Community, which is where a moderator and the author read it.
/// </para>
/// </remarks>
internal sealed partial class ModerationDecidedConsumer(
    IRecipeModerationFacade moderation, ILogger<ModerationDecidedConsumer> logger)
    : IIntegrationMessageHandler<ModerationDecidedV1>
{
    public async Task HandleAsync(
        ModerationDecidedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var applied = await moderation.ApplyAsync(message, cancellationToken).ConfigureAwait(false);

        if (applied == ModerationApplication.Unusable)
        {
            // A producer defect no retry will cure: no recipe, no version, or a decision this service does not know.
            throw new PoisonMessageException("The moderation decision cannot be applied: it names no recipe, version or decision.");
        }

        // What it did and which decision it was, never the recipe's title or anybody's words.
        LogApplied(logger, applied, message.Decision);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "A moderator's {Decision} left the recipe {Applied}.")]
    private static partial void LogApplied(ILogger logger, ModerationApplication applied, string decision);
}
