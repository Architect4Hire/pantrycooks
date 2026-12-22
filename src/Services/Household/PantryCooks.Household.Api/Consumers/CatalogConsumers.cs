using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Gateways.Catalog;
using PantryCooks.Household.Domain.Managers.Catalog;

namespace PantryCooks.Household.Api.Consumers;

/// <summary>
/// Catalog has created or changed a canonical ingredient (RP.1.8): its key, state and aisle go into Household's copy,
/// which a shopping list groups its lines by (SL-04, RP.5.4).
/// </summary>
/// <remarks>
/// Run inside the consumer host's transaction, with the message recorded in the inbox in that same transaction, so a
/// duplicate never reaches it. Out-of-order deliveries are the copy's concern: it keeps the version and ignores anything
/// older, which is also what lets the startup read and a delivery meet.
/// </remarks>
internal sealed class IngredientChangedConsumer(ICatalogCopyFacade copy) : IIntegrationMessageHandler<IngredientChangedV1>
{
    public async Task HandleAsync(IngredientChangedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var (outcome, problem) = await copy.ApplyAsync(CatalogGateway.Map(message), cancellationToken).ConfigureAwait(false);
        if (outcome == CatalogApplication.Unprojectable)
        {
            // A producer defect no retry will cure: dead-lettered with its reason, where the monitoring sees it.
            throw new PoisonMessageException($"Catalog's ingredient cannot be kept: {problem}.");
        }
    }
}
