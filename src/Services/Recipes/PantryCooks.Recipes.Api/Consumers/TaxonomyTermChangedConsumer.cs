using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;

namespace PantryCooks.Recipes.Api.Consumers;

/// <summary>
/// Catalog has created or changed a taxonomy term (RP.1.6): the whole term goes into Recipes' own projection, which is
/// what an editor's keys are checked against and what a recipe page's terms are drawn from.
/// </summary>
/// <remarks>
/// The consumer host runs this inside a transaction and records the message in the inbox in that same transaction,
/// so a duplicate delivery never reaches it (<c>.claude/rules/messaging.md</c>, "Consuming"). Out-of-order
/// deliveries are the projection's own concern: it keeps the term's version and ignores anything older, which is
/// also what lets the startup backfill and a delivery of the same term meet without either undoing the other.
/// </remarks>
internal sealed class TaxonomyTermChangedConsumer(
    IRecipeTaxonomyFacade taxonomy, ILogger<TaxonomyTermChangedConsumer> logger)
    : IIntegrationMessageHandler<TaxonomyTermChangedV1>
{
    public async Task HandleAsync(TaxonomyTermChangedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (message.TermId == Guid.Empty)
        {
            // An id that is not one will never become one, however often it is delivered.
            throw new PoisonMessageException("The term id in the message is not a term id.");
        }

        var (outcome, problem) = await taxonomy.ApplyTermAsync(message, cancellationToken).ConfigureAwait(false);

        switch (outcome)
        {
            case TermApplication.Unprojectable:
                // A producer defect that no retry will cure: dead-lettered with its reason, where the dead-letter
                // monitoring sees it, rather than completed and forgotten (.claude/rules/messaging.md, "Consuming").
                throw new PoisonMessageException($"The taxonomy term cannot be projected: {problem}.");

            case TermApplication.AlreadyCurrent:
                // The projection already holds this version or a newer one: a late or repeated fact, not an error.
                logger.LogDebug("A taxonomy term changed nothing in the projection.");
                break;
        }
    }
}
