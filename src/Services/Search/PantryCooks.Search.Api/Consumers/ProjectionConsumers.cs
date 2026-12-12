using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Search.Domain.Facade;
using PantryCooks.Search.Domain.Managers.Projection;

namespace PantryCooks.Search.Api.Consumers;

/// <summary>
/// Recipes says what a published recipe now shows (RP.1.13, PC-178): it goes into Search's copy, and the command to
/// index it into Search's outbox in the same transaction — so the index is written by the Worker, never here.
/// </summary>
/// <remarks>
/// Run inside the consumer host's transaction, with the message recorded in the inbox in that same transaction, so a
/// duplicate never reaches it. An older revision than the copy holds changes nothing.
/// </remarks>
internal sealed class RecipeVersionPublishedConsumer(
    ISearchProjectionFacade projection, ILogger<RecipeVersionPublishedConsumer> logger)
    : IIntegrationMessageHandler<RecipeVersionPublishedV1>
{
    public async Task HandleAsync(RecipeVersionPublishedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var (outcome, problem) = await projection.ApplyRecipeAsync(message, cancellationToken).ConfigureAwait(false);
        ProjectionOutcomes.Report(outcome, problem, logger, "recipe");
    }
}

/// <summary>Catalog has created or changed an ingredient: its words are the index's synonyms (PC-180).</summary>
internal sealed class IngredientChangedConsumer(
    ISearchProjectionFacade projection, ILogger<IngredientChangedConsumer> logger)
    : IIntegrationMessageHandler<IngredientChangedV1>
{
    public async Task HandleAsync(IngredientChangedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var (outcome, problem) = await projection.ApplyIngredientAsync(message, cancellationToken).ConfigureAwait(false);
        ProjectionOutcomes.Report(outcome, problem, logger, "ingredient");
    }
}

/// <summary>Catalog has created or changed a taxonomy term: its name is a recipe's tag, so the recipes naming it are indexed again.</summary>
internal sealed class TaxonomyTermChangedConsumer(
    ISearchProjectionFacade projection, ILogger<TaxonomyTermChangedConsumer> logger)
    : IIntegrationMessageHandler<TaxonomyTermChangedV1>
{
    public async Task HandleAsync(TaxonomyTermChangedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var (outcome, problem) = await projection.ApplyTermAsync(message, cancellationToken).ConfigureAwait(false);
        ProjectionOutcomes.Report(outcome, problem, logger, "taxonomy term");
    }
}

internal static partial class ProjectionOutcomes
{
    public static void Report(ProjectionOutcome outcome, string? problem, ILogger logger, string what)
    {
        switch (outcome)
        {
            case ProjectionOutcome.Unprojectable:
                // A producer defect no retry will cure: dead-lettered with its reason, where the monitoring sees it.
                throw new PoisonMessageException($"The {what} cannot be copied into Search: {problem}.");

            case ProjectionOutcome.AlreadyCurrent:
                LogAlreadyCurrent(logger, what);
                break;
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "A {What} changed nothing in Search's copy.")]
    private static partial void LogAlreadyCurrent(ILogger logger, string what);
}
