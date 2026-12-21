using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Commerce.Domain.Facade;
using PantryCooks.Commerce.Domain.Managers.CatalogSubjects;

namespace PantryCooks.Commerce.Api.Consumers;

/// <summary>
/// Catalog has created or changed a taxonomy term (RP.1.6): an equipment term goes into Commerce's copy of what a link
/// may be for, and every other facet is completed and ignored.
/// </summary>
/// <remarks>
/// Run inside the consumer host's transaction, with the message recorded in the inbox in that same transaction, so a
/// duplicate never reaches it. Out-of-order deliveries are the projection's concern: it keeps the version.
/// </remarks>
internal sealed class TaxonomyTermChangedConsumer(ICatalogSubjectFacade subjects) : IIntegrationMessageHandler<TaxonomyTermChangedV1>
{
    public async Task HandleAsync(TaxonomyTermChangedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        CatalogDelivery.Check(await subjects.ApplyTermAsync(message, cancellationToken).ConfigureAwait(false));
    }
}

/// <summary>Catalog has created or changed a canonical ingredient (RP.1.8): its name and state go into the same copy.</summary>
internal sealed class IngredientChangedConsumer(ICatalogSubjectFacade subjects) : IIntegrationMessageHandler<IngredientChangedV1>
{
    public async Task HandleAsync(IngredientChangedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        CatalogDelivery.Check(await subjects.ApplyIngredientAsync(message, cancellationToken).ConfigureAwait(false));
    }
}

internal static class CatalogDelivery
{
    /// <summary>
    /// Dead-letters what no retry will cure, with its reason, where the dead-letter monitoring sees it. A fact already
    /// held and a term that is not equipment are both ordinary, and complete.
    /// </summary>
    public static void Check((SubjectApplication Outcome, string? Problem) applied)
    {
        if (applied.Outcome == SubjectApplication.Unprojectable)
        {
            throw new PoisonMessageException($"Catalog's fact cannot be projected: {applied.Problem}.");
        }
    }
}
