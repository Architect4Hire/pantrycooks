using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Managers.Ingredients;

namespace PantryCooks.Recipes.Api.Consumers;

/// <summary>
/// Catalog has created or changed a canonical ingredient (RP.1.8, PC-141): its identity and words go into Recipes' own
/// projection, which the ingredient line parser matches against and a parsed line's ingredient is drawn from.
/// </summary>
/// <remarks>
/// Run inside the consumer host's transaction, with the message recorded in the inbox in that same transaction, so a
/// duplicate never reaches it. Out-of-order deliveries are the projection's concern: it keeps the ingredient's
/// version and ignores anything older, which is also what lets the startup backfill and a delivery meet.
/// </remarks>
internal sealed class IngredientChangedConsumer(
    IRecipeIngredientFacade ingredients, ILogger<IngredientChangedConsumer> logger)
    : IIntegrationMessageHandler<IngredientChangedV1>
{
    public async Task HandleAsync(IngredientChangedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (message.IngredientId == Guid.Empty)
        {
            throw new PoisonMessageException("The ingredient id in the message is not an ingredient id.");
        }

        var (outcome, problem) = await ingredients.ApplyIngredientAsync(message, cancellationToken).ConfigureAwait(false);

        switch (outcome)
        {
            case IngredientApplication.Unprojectable:
                // A producer defect no retry will cure: dead-lettered with its reason, where the monitoring sees it.
                throw new PoisonMessageException($"The ingredient cannot be projected: {problem}.");

            case IngredientApplication.AlreadyCurrent:
                logger.LogDebug("An ingredient changed nothing in the projection.");
                break;
        }
    }
}
