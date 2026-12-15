using Microsoft.EntityFrameworkCore;
using PantryCooks.Ai.Contracts;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Recipes.Domain.Managers.Parsing;

namespace PantryCooks.Recipes.Domain.Data;

/// <summary>
/// The submission-assist proposals' complete persistence operations and the transactions around them (AI-04,
/// RP.3.6; <c>.claude/rules/backend.md</c>, "Validation and transactions").
/// </summary>
/// <remarks>
/// Its one real transaction is the ask: the proposal rows waiting for an answer, the ask rows the per-account limit
/// is counted from, and the commands asking the AI service for the work all commit together or not at all. A command
/// written outside it could ask about a row that never existed, and a proposal written without it would wait for an
/// answer nobody was ever asked for (<c>.claude/rules/messaging.md</c>, "Publishing").
/// </remarks>
internal interface IRecipeAssistDataLayer
{
    /// <summary>Every proposal about one recipe.</summary>
    Task<IReadOnlyList<AssistProposalRow>> ListAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>How many times this account has asked in the window, and when the oldest of those was.</summary>
    Task<(int Asks, DateTimeOffset? Oldest)> CountAsksAsync(
        Guid accountId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>
    /// Records the asks and writes <c>Ai.RunAiTask</c> to the outbox for each that names a task, in one transaction.
    /// </summary>
    Task<AssistWrite> AskAsync(
        Guid recipeId,
        int version,
        Guid accountId,
        IReadOnlyList<AssistAsk> asks,
        CancellationToken cancellationToken);

    /// <summary>Writes a model's proposed terms onto the proposal the task named.</summary>
    Task<bool> AnswerTagsAsync(
        Guid taskId,
        IReadOnlyList<(Guid TermId, int Position)> terms,
        AssistAnswerProvenance provenance,
        CancellationToken cancellationToken);

    /// <summary>Writes a model's proposed line readings onto the proposal the task named.</summary>
    Task<bool> AnswerLinesAsync(
        Guid taskId,
        IReadOnlyList<AssistLineAnswer> lines,
        AssistAnswerProvenance provenance,
        CancellationToken cancellationToken);

    /// <summary>Writes a model's per-line estimates onto the proposal the task named.</summary>
    Task<bool> AnswerNutritionAsync(
        Guid taskId,
        IReadOnlyList<AssistNutritionRow> lines,
        AssistAnswerProvenance provenance,
        CancellationToken cancellationToken);

    /// <summary>Records that the AI service could not answer the task.</summary>
    Task<bool> UnavailableAsync(Guid taskId, string reason, CancellationToken cancellationToken);

    /// <summary>Marks a proposal accepted or dismissed, touching no recipe.</summary>
    Task<AssistWrite> DecideAsync(Guid recipeId, string kind, string state, CancellationToken cancellationToken);

    /// <summary>Appends the terms to the recipe and marks the tags proposal accepted, in one write.</summary>
    Task<AssistWrite> AcceptTagsAsync(
        Guid recipeId,
        int version,
        IReadOnlyList<(Guid TermId, string Facet)> terms,
        CancellationToken cancellationToken);

    /// <summary>Confirms each reading onto its line and marks the line proposal accepted, in one write.</summary>
    Task<AssistWrite> AcceptLinesAsync(
        Guid recipeId,
        int version,
        IReadOnlyList<(Guid IngredientLineId, LineParse Parse)> readings,
        CancellationToken cancellationToken);

    /// <summary>Which recipe one task was asked about, or null when no proposal expects it.</summary>
    Task<Guid?> RecipeOfTaskAsync(Guid taskId, CancellationToken cancellationToken);

    /// <summary>Whether the projection still offers one ingredient: it knows it, and it is active.</summary>
    Task<bool> IsIngredientOfferedAsync(Guid ingredientId, CancellationToken cancellationToken);

    /// <summary>Every taxonomy term a recipe may be given, by facet and then key.</summary>
    Task<IReadOnlyList<OfferedTermRow>> OfferedTermsAsync(CancellationToken cancellationToken);
}

internal sealed class RecipeAssistDataLayer(
    IRecipeAssistRepository proposals,
    RecipesDbContext context,
    IOutbox outbox,
    IClock clock) : IRecipeAssistDataLayer
{
    public Task<IReadOnlyList<AssistProposalRow>> ListAsync(Guid recipeId, CancellationToken cancellationToken) =>
        proposals.ListAsync(recipeId, cancellationToken);

    public Task<(int Asks, DateTimeOffset? Oldest)> CountAsksAsync(
        Guid accountId, DateTimeOffset since, CancellationToken cancellationToken) =>
        proposals.CountAsksAsync(accountId, since, cancellationToken);

    public async Task<AssistWrite> AskAsync(
        Guid recipeId,
        int version,
        Guid accountId,
        IReadOnlyList<AssistAsk> asks,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(asks);

        var outcome = AssistWrite.Stale;
        var now = clock.UtcNow;

        var strategy = context.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async ct =>
        {
            // A retried attempt starts from what the database holds, not from what the failed one left tracked.
            context.ChangeTracker.Clear();
            await using var transaction = await context.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

            outcome = await proposals
                .AskAsync(recipeId, version, accountId, asks, now, ct)
                .ConfigureAwait(false);

            if (outcome != AssistWrite.Written)
            {
                await transaction.RollbackAsync(ct).ConfigureAwait(false);
                context.ChangeTracker.Clear();
                return;
            }

            foreach (var ask in asks)
            {
                if (ask.TaskId is not { } taskId)
                {
                    // Nothing to ask about — no line waiting to be read, no serving count — so the proposal records
                    // the reason and no allowance is spent asking a model a question with no content in it.
                    continue;
                }

                // In the ask's own transaction. The account is the author's own, so the author's own allowance pays
                // for their own help (RP.3.6); the AI service revalidates it before anything is read for it
                // (`.claude/rules/messaging.md`, "Consuming").
                outbox.Enqueue(new RunAiTaskV1(
                    taskId,
                    ask.Kind,
                    accountId.ToString(),
                    recipeId,
                    now));
            }

            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);

        return outcome;
    }

    public Task<bool> AnswerTagsAsync(
        Guid taskId,
        IReadOnlyList<(Guid TermId, int Position)> terms,
        AssistAnswerProvenance provenance,
        CancellationToken cancellationToken) =>
        proposals.AnswerTagsAsync(taskId, terms, provenance, cancellationToken);

    public Task<bool> AnswerLinesAsync(
        Guid taskId,
        IReadOnlyList<AssistLineAnswer> lines,
        AssistAnswerProvenance provenance,
        CancellationToken cancellationToken) =>
        proposals.AnswerLinesAsync(taskId, lines, provenance, cancellationToken);

    public Task<bool> AnswerNutritionAsync(
        Guid taskId,
        IReadOnlyList<AssistNutritionRow> lines,
        AssistAnswerProvenance provenance,
        CancellationToken cancellationToken) =>
        proposals.AnswerNutritionAsync(taskId, lines, provenance, cancellationToken);

    public Task<bool> UnavailableAsync(Guid taskId, string reason, CancellationToken cancellationToken) =>
        proposals.UnavailableAsync(taskId, reason, cancellationToken);

    public Task<AssistWrite> DecideAsync(
        Guid recipeId, string kind, string state, CancellationToken cancellationToken) =>
        proposals.DecideAsync(recipeId, kind, state, clock.UtcNow, cancellationToken);

    public Task<AssistWrite> AcceptTagsAsync(
        Guid recipeId,
        int version,
        IReadOnlyList<(Guid TermId, string Facet)> terms,
        CancellationToken cancellationToken) =>
        proposals.AcceptTagsAsync(recipeId, version, terms, clock.UtcNow, cancellationToken);

    public Task<AssistWrite> AcceptLinesAsync(
        Guid recipeId,
        int version,
        IReadOnlyList<(Guid IngredientLineId, LineParse Parse)> readings,
        CancellationToken cancellationToken) =>
        proposals.AcceptLinesAsync(recipeId, version, readings, clock.UtcNow, cancellationToken);

    public Task<Guid?> RecipeOfTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        proposals.RecipeOfTaskAsync(taskId, cancellationToken);

    public Task<bool> IsIngredientOfferedAsync(Guid ingredientId, CancellationToken cancellationToken) =>
        proposals.IsIngredientOfferedAsync(ingredientId, cancellationToken);

    public Task<IReadOnlyList<OfferedTermRow>> OfferedTermsAsync(CancellationToken cancellationToken) =>
        proposals.OfferedTermsAsync(cancellationToken);
}
