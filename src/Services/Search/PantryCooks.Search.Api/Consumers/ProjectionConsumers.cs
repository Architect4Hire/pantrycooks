using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Community.Contracts;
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

/// <summary>
/// Recipes says a recipe has left the public (RP.3.2): moderation hid it, or an editor retired it. Its copy goes, and
/// the command to write the index again goes with it in the same transaction — the Worker deletes the document,
/// because the copy no longer holds the recipe. A hidden recipe therefore leaves the search, the hubs and the home
/// feed.
/// </summary>
/// <remarks>
/// A tombstone at the message's revision stays behind, so a publication that was already in flight when the recipe
/// was taken down cannot put it back (<c>.claude/rules/messaging.md</c>, "Consuming").
/// </remarks>
internal sealed class RecipeHiddenConsumer(
    ISearchProjectionFacade projection, ILogger<RecipeHiddenConsumer> logger)
    : IIntegrationMessageHandler<RecipeHiddenV1>
{
    public async Task HandleAsync(RecipeHiddenV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var (outcome, problem) = await projection.ApplyRecipeRemovalAsync(message, cancellationToken).ConfigureAwait(false);
        ProjectionOutcomes.Report(outcome, problem, logger, "hidden recipe");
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

/// <summary>
/// Recipes says how often each of the most-viewed published recipes was looked at over the last week (RP.1.17,
/// PC-202): it replaces Search's copy of the leaderboard, which the Worker's trending pass ranks from.
/// </summary>
/// <remarks>
/// A snapshot, so a duplicate or a late delivery leaves the same copy: one no newer than the copy was written from
/// changes nothing. Nothing is indexed — a count does not change a recipe's document.
/// </remarks>
internal sealed class RecipeViewsRankedConsumer(
    ISearchProjectionFacade projection, ILogger<RecipeViewsRankedConsumer> logger)
    : IIntegrationMessageHandler<RecipeViewsRankedV1>
{
    public async Task HandleAsync(RecipeViewsRankedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var (outcome, problem) = await projection.ApplyViewRankingAsync(message, cancellationToken).ConfigureAwait(false);
        ProjectionOutcomes.Report(outcome, problem, logger, "view ranking");
    }
}

/// <summary>
/// Community says a recipe's rating has moved (CM-03, RP.3.7): the figures go into Search's copy, and the command to
/// write that recipe's document again goes with them in the same transaction — a card draws the stars, so a figure
/// that moved and a document that did not would disagree.
/// </summary>
/// <remarks>
/// Unordered: every message carries its own revision, so the copy applies one only when it is newer than what it
/// holds, in whatever order deliveries arrive. A rating for a recipe the copy does not hold is kept all the same —
/// its publication will build the document from it.
/// </remarks>
internal sealed class RecipeRatingChangedConsumer(
    ISearchProjectionFacade projection, ILogger<RecipeRatingChangedConsumer> logger)
    : IIntegrationMessageHandler<RecipeRatingChangedV1>
{
    public async Task HandleAsync(RecipeRatingChangedV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var (outcome, problem) = await projection.ApplyRatingAsync(message, cancellationToken).ConfigureAwait(false);
        ProjectionOutcomes.Report(outcome, problem, logger, "recipe rating");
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
