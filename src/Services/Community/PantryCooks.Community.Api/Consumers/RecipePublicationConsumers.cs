using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Recipes.Contracts;

namespace PantryCooks.Community.Api.Consumers;

/// <summary>
/// Recipes says what a published recipe now shows (CM-03, RP.3.7): it goes into Community's copy, which is what a
/// rating is allowed against.
/// </summary>
/// <remarks>
/// <para>
/// Community keeps the id, the title and the slug and nothing else of the recipe: it holds no other service's
/// content (PC-259), and what it needs to answer is "is this recipe public".
/// </para>
/// <para>
/// Run inside the consumer host's transaction, with the message recorded in the inbox in that same transaction, so a
/// duplicate never reaches it. A revision no newer than the copy's changes nothing.
/// </para>
/// </remarks>
internal sealed partial class RecipePublishedConsumer(
    IReviewProjectionFacade projection, ILogger<RecipePublishedConsumer> logger)
    : IIntegrationMessageHandler<RecipeVersionPublishedV1>
{
    public async Task HandleAsync(
        RecipeVersionPublishedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var (applied, problem) = await projection.ApplyRecipeAsync(message, cancellationToken).ConfigureAwait(false);

        if (problem is not null)
        {
            // A producer defect no retry will cure: dead-lettered with its reason, where the monitoring sees it.
            throw new PoisonMessageException($"The published recipe cannot be copied into Community: {problem}.");
        }

        if (!applied)
        {
            LogAlreadyCurrent(logger);
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "A published recipe changed nothing in Community's copy.")]
    private static partial void LogAlreadyCurrent(ILogger logger);
}

/// <summary>
/// Recipes says a recipe has left the public (CM-03, RP.3.7): moderation hid it, or an editor retired it. Community's
/// copy marks it hidden, so it takes no new ratings.
/// </summary>
/// <remarks>
/// The row stays rather than going, so a publication already in flight when the recipe was taken down cannot put it
/// back (<c>.claude/rules/messaging.md</c>, "Consuming"). The reviews already written stay as they are: the recipe's
/// page is a 404 to the public, and a recipe put back has its reviews rather than having lost them.
/// </remarks>
internal sealed partial class RecipeHiddenFromReviewsConsumer(
    IReviewProjectionFacade projection, ILogger<RecipeHiddenFromReviewsConsumer> logger)
    : IIntegrationMessageHandler<RecipeHiddenV1>
{
    public async Task HandleAsync(RecipeHiddenV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var (applied, problem) = await projection
            .ApplyRecipeRemovalAsync(message, cancellationToken)
            .ConfigureAwait(false);

        if (problem is not null)
        {
            throw new PoisonMessageException($"The hidden recipe cannot be copied into Community: {problem}.");
        }

        if (!applied)
        {
            LogAlreadyCurrent(logger);
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "A hidden recipe changed nothing in Community's copy.")]
    private static partial void LogAlreadyCurrent(ILogger logger);
}
