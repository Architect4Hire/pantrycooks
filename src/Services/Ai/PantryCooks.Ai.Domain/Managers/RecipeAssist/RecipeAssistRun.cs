using System.Text.Json;
using PantryCooks.Ai.Contracts;
using PantryCooks.Ai.Domain.Gateways;
using PantryCooks.Ai.Domain.Managers.Output;
using PantryCooks.Ai.Domain.Managers.Tasks;
using PantryCooks.Recipes.Contracts;

namespace PantryCooks.Ai.Domain.Managers.RecipeAssist;

/// <summary>
/// Why a submission-assist run could not answer (AI-04, RP.3.6): stable codes Recipes reads off
/// <c>Ai.AiTaskFailed</c>.
/// </summary>
/// <remarks>
/// Each says what went wrong and nothing about the recipe. A reason travels to Recipes, which holds the draft
/// already, and a code is not where a cook's words belong (<c>.claude/rules/ai.md</c>).
/// </remarks>
public static class RecipeAssistFailures
{
    /// <summary>The command named no recipe.</summary>
    public const string NoSubject = "ai.recipe-assist.subject_missing";

    /// <summary>
    /// Recipes could not be reached. Reported as retryable, which is the AI service's judgement about the ask and
    /// not a promise to redeliver: the run is completed as failed, Recipes records the proposal as
    /// <c>unavailable</c>, and the author's own panel offers to ask again. A person decides whether to spend their
    /// allowance a second time.
    /// </summary>
    public const string RecipesUnavailable = "ai.recipe-assist.recipes_unavailable";

    /// <summary>The draft is gone, or has been sent, or was never this account's. Nothing to read and nothing to retry.</summary>
    public const string DraftNotFound = "ai.recipe-assist.draft_not_found";

    /// <summary>Recipes answered about a different recipe than the one asked about.</summary>
    public const string DraftMismatch = "ai.recipe-assist.draft_mismatch";

    /// <summary>
    /// Recipes answered about a recipe this run's own account did not write. The guard that stands in for the
    /// envelope's cross-owner check where retrieval is by id.
    /// </summary>
    public const string DraftNotTheOwners = "ai.recipe-assist.draft_not_the_owners";

    /// <summary>The recipe has no ingredient lines, so there is nothing for any of the three to read.</summary>
    public const string NothingToRead = "ai.recipe-assist.nothing_to_read";

    /// <summary>
    /// The taxonomy this deployment offers is empty, or larger than one prompt may show. Either way the model would
    /// be held to a list it was not shown, which is the server's silence and not the model's fault (PC-303).
    /// </summary>
    public const string TermsNotOffered = "ai.recipe-tags.terms_not_offered";

    /// <summary>No line of the recipe is waiting to be read, so there is nothing to propose a reading for.</summary>
    public const string NoLinesNeedReading = "ai.recipe-line-parse.no_lines_need_reading";

    /// <summary>The author has not said how many the recipe serves, so nothing can be worked out per serving.</summary>
    public const string ServingsMissing = "ai.recipe-nutrition.servings_missing";
}

/// <summary>
/// What the three submission-assist capabilities do before any of them asks a model anything (AI-04, RP.3.6): read
/// the draft, and refuse every answer that is not the one this run asked for.
/// </summary>
/// <remarks>
/// <para>
/// One place rather than three, because the guards are the same guards and a capability that forgot one would be
/// the capability that read a stranger's recipe. The ordering is the point: the subject, then the read, then whose
/// recipe it is, then whether there is anything in it.
/// </para>
/// <para>
/// <b>The owner check is not ceremony.</b> This run acts for one account — the author's, whose own allowance pays
/// (RP.3.6) — so the envelope's cross-owner check is live for every segment. This is the check before that one: that
/// the retrieval which fetched the recipe fetched <em>this</em> account's, and the recipe this task named.
/// </para>
/// </remarks>
internal static class RecipeAssistRun
{
    /// <summary>The draft, or the failure to report instead of reading one.</summary>
    internal static async Task<(RecipeAssistDraftV1? Draft, AiTaskHandlerOutcome? Failure)> ReadAsync(
        IRecipeDraftGateway recipes,
        AiTaskExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (context.SubjectId is not { } recipeId || recipeId == Guid.Empty)
        {
            return (null, Fail(
                AiFailureCategory.Validation,
                RecipeAssistFailures.NoSubject,
                "the command named no recipe to read",
                correctable: false));
        }

        RecipeAssistDraftV1? draft;

        try
        {
            draft = await recipes
                .FindDraftAsync(recipeId, context.Owner.Id, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (
            exception is HttpRequestException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // Recipes is down, refused, or did not answer in time. Reported as retryable, because nothing is wrong
            // with the ask — not because anything redelivers it: the asking service shows the author that it could
            // not be read and offers to ask again. A client timeout arrives as a cancellation rather than as an HTTP
            // failure, which is why it is named here; a cancellation of *this* run is the host stopping, and the
            // pipeline re-throws that.
            _ = exception;

            return (null, Fail(
                AiFailureCategory.Provider,
                RecipeAssistFailures.RecipesUnavailable,
                "the recipe could not be read",
                correctable: true));
        }

        if (draft is null)
        {
            // Gone, sent, published, or never this account's — Recipes answers the same way for all of them on
            // purpose, so no caller can tell an inaccessible recipe from a missing one. Not worth retrying either
            // way: there is nothing to read over.
            return (null, Fail(
                AiFailureCategory.Validation,
                RecipeAssistFailures.DraftNotFound,
                "the recipe this was asked about is no longer a draft of this account's",
                correctable: false));
        }

        if (draft.RecipeId != recipeId)
        {
            return (null, Fail(
                AiFailureCategory.Validation,
                RecipeAssistFailures.DraftMismatch,
                "the recipe service answered about a different recipe",
                correctable: false));
        }

        if (draft.AuthorAccountId != context.Owner.Id)
        {
            // The route resolves the recipe inside the account already, so this is the second lock on the same door.
            // It is here because a retrieval bug that answered for a neighbour is the one failure the envelope's
            // owner check cannot catch when every segment carries the same key.
            return (null, Fail(
                AiFailureCategory.Validation,
                RecipeAssistFailures.DraftNotTheOwners,
                "the recipe service answered about a recipe this account did not write",
                correctable: false));
        }

        if (draft.IngredientLines.Count == 0)
        {
            return (null, Fail(
                AiFailureCategory.Validation,
                RecipeAssistFailures.NothingToRead,
                "the recipe has no ingredients yet",
                correctable: false));
        }

        return (draft, null);
    }

    /// <summary>A failure with no attempts: nothing reached a provider, so the hold goes back whole.</summary>
    internal static AiTaskHandlerOutcome Fail(
        AiFailureCategory category, string code, string message, bool correctable) =>
        AiTaskHandlerOutcome.Failed(new AiOutputFailure(category, code, message, correctable));

    /// <summary>
    /// The lines the parser was not sure of that have something to choose between, in the author's own order, with
    /// the number the model answers by.
    /// </summary>
    /// <remarks>
    /// <b>Numbers, not ids.</b> A model asked to echo a GUID mistypes one and the whole answer is refused for a
    /// clerical slip; a model asked to echo "3" does not. The numbers are this run's own, assigned here and mapped
    /// back here, and never leave the AI service.
    /// </remarks>
    internal static IReadOnlyList<RecipeAssistLineV1> LinesNeedingReading(RecipeAssistDraftV1 draft) =>
    [
        .. draft.IngredientLines
            .Where(line => line.Candidates.Count > 0)
            .Take(RecipeAssistLimits.MaxLinesRead),
    ];

    /// <summary>The lines a nutrition estimate is asked about: every line with words in it.</summary>
    internal static IReadOnlyList<RecipeAssistLineV1> LinesToEstimate(RecipeAssistDraftV1 draft) =>
    [
        .. draft.IngredientLines
            .Where(line => !string.IsNullOrWhiteSpace(line.Text))
            .Take(RecipeAssistLimits.MaxLinesRead),
    ];

    /// <summary>
    /// The recipe as the tagging capability reads it: the author's own words, and nothing computed.
    /// </summary>
    /// <remarks>
    /// It goes in a SOURCE segment — the cook's own material, owner-data trust, fenced and never instruction
    /// (<c>.claude/rules/ai.md</c>: a headnote can carry an injection as easily as an import can). Nothing a person
    /// typed reaches the prompt body, where it would arrive as instruction past the fence (PC-284).
    /// </remarks>
    internal static string DescribeForTags(RecipeAssistDraftV1 draft) =>
        JsonSerializer.Serialize(
            new
            {
                title = draft.Title,
                summary = draft.Summary,
                ingredients = draft.IngredientLines
                    .Take(RecipeAssistLimits.MaxLinesRead)
                    .Select(line => line.Text)
                    .ToArray(),
                method = draft.Steps
                    .Take(RecipeAssistLimits.MaxStepsRead)
                    .Select(step => step.Text)
                    .ToArray(),
            },
            Shapes);

    /// <summary>
    /// The unread lines as the parse assist reads them: each numbered, the author's words, and the candidates
    /// Recipes' own matcher found for that line and no other.
    /// </summary>
    /// <remarks>
    /// The candidates are a closed list the server chose, and they travel beside the line they belong to rather than
    /// in the prompt body, because which keys are offered depends on which line it is. The validator holds every
    /// answer to the candidates of its own line, so a model that reached across to another line's list is refused
    /// (PC-303: a closed list is a list the model is shown, and this is where it is shown it).
    /// </remarks>
    internal static string DescribeForLineParse(IReadOnlyList<RecipeAssistLineV1> lines) =>
        JsonSerializer.Serialize(
            new
            {
                lines = lines.Select((line, index) => new
                {
                    line = index + 1,
                    text = line.Text,
                    candidates = line.Candidates
                        .Take(RecipeAssistLimits.MaxCandidatesPerLine)
                        .Select(candidate => new { key = candidate.Key, name = candidate.Name })
                        .ToArray(),
                }).ToArray(),
            },
            Shapes);

    /// <summary>The lines as the nutrition estimate reads them: each numbered, and the author's words.</summary>
    /// <remarks>
    /// No serving count and no times. The model is asked about one line at a time and never about the dish, because
    /// anything about the dish is a total, and a total is Recipes' arithmetic.
    /// </remarks>
    internal static string DescribeForNutrition(IReadOnlyList<RecipeAssistLineV1> lines) =>
        JsonSerializer.Serialize(
            new
            {
                lines = lines.Select((line, index) => new { line = index + 1, text = line.Text }).ToArray(),
            },
            Shapes);

    private static readonly JsonSerializerOptions Shapes = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };
}
