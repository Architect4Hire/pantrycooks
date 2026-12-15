using Microsoft.Extensions.Logging;
using PantryCooks.Ai.Contracts;
using PantryCooks.Ai.Domain.Gateways;
using PantryCooks.Ai.Domain.Managers.Envelope;
using PantryCooks.Ai.Domain.Managers.Generated;
using PantryCooks.Ai.Domain.Managers.Output;
using PantryCooks.Ai.Domain.Managers.Tasks;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.Ai.Domain.Managers.RecipeAssist;

/// <summary>
/// Reads the ingredient lines PantryCooks' own parser was not sure of, and proposes which of the candidates
/// PantryCooks offered each line names (AI-04, RP.3.6).
/// </summary>
/// <remarks>
/// <para>
/// <b>This is the capability whose answer becomes an allergen statement</b> — not here, but one step later: a line's
/// parse is trusted when it is <c>parsed</c> or <c>confirmed</c> (PC-145), RP.1.9 computes the recipe's allergen
/// flags from the ingredient a trusted line names, and <c>confirmed</c> is a person's reading. So the author
/// accepting one of these proposals is what makes it count, and until they do the line is exactly as the parser left
/// it. Its template declares <c>DietaryOrAllergen</c> for that reason, and the policy segment carries the caution
/// that goes with it (PC-274).
/// </para>
/// <para>
/// <b>Domain code filters; the model ranks.</b> Recipes runs its own matcher over each unread line and offers what it
/// found; this handler holds every answer to the candidates of its own line and refuses the whole answer otherwise.
/// A model never names an ingredient nobody offered it, and never one offered beside a different line.
/// </para>
/// <para>
/// The lines and their candidates travel together in a SOURCE segment, because which keys are offered depends on
/// which line it is. The body has no inputs at all: there is nothing here the server could render that is not either
/// a person's words or a per-line list.
/// </para>
/// </remarks>
internal sealed partial class RecipeLineParseHandler(
    IRecipeDraftGateway recipes,
    IAiCompletionGateway completions,
    IClock clock,
    ILogger<RecipeLineParseHandler> logger) : IAiTaskHandler
{
    /// <summary>Its catalogue entry, as a capability declares itself.</summary>
    public static AiTaskDescriptor Descriptor { get; } = new(
        AiTaskKinds.RecipeLineParse,
        "recipe.line-parse",
        AiGeneratedKind.Read,

        // The ingredient a line names is what a recipe's allergen flags are computed from, so the model is given the
        // caution that names diets and allergens outright — including that it may not describe a reading as making
        // the dish suitable for anybody.
        Prompts.PromptSafetyClass.DietaryOrAllergen);

    public string Kind => AiTaskKinds.RecipeLineParse;

    public async Task<AiTaskHandlerOutcome> HandleAsync(
        AiTaskExecutionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var (draft, failure) = await RecipeAssistRun
            .ReadAsync(recipes, context, cancellationToken)
            .ConfigureAwait(false);

        if (failure is not null)
        {
            return failure;
        }

        var lines = RecipeAssistRun.LinesNeedingReading(draft!);

        if (lines.Count == 0)
        {
            // Nothing to choose between. Recipes does not normally ask in this case — it knows which lines need
            // reading, because it found the candidates — so this is the race where a draft was saved between the ask
            // and the run. Refused before any provider call, so the hold goes back whole: spending an allowance to
            // ask a model about nothing is the one thing a metered hold must not pay for.
            return RecipeAssistRun.Fail(
                AiFailureCategory.Validation,
                RecipeAssistFailures.NoLinesNeedReading,
                "no line of this recipe is waiting to be read",
                correctable: false);
        }

        var envelope = PromptEnvelopeBuilder.For(context.Owner, context.Template)
            .WithTask(context.Template.Render(new Dictionary<string, string>()))
            .WithOutputSchema(
                AiOutputSchemaExporter.Export(typeof(RecipeLineParseDocument)), context.Template.OutputSchemaVersion)
            .WithSource(context.Owner, RecipeAssistRun.DescribeForLineParse(lines))
            .Build();

        var outcome = await completions.CompleteAsync(
            new AiCompletionRequest<RecipeLineParseDocument>(
                envelope,
                context.Kind,
                context.Template.OutputSchemaVersion,
                context.Template.Id,
                context.Template.Version.ToString(),
                context.Template.BodyChecksum,
                context.CorrelationId,
                RecipeLineParseValidator.Against(lines)),
            cancellationToken).ConfigureAwait(false);

        if (!outcome.Succeeded)
        {
            return AiTaskHandlerOutcome.Failed(outcome.Failure!, outcome.Attempts);
        }

        var document = outcome.Document!;
        var accepted = outcome.Attempts[^1];

        var provenance = new AiProvenance(
            Descriptor.GeneratedKind,
            accepted.ModelName,
            accepted.PromptTemplateId,
            accepted.PromptTemplateVersion,
            accepted.PromptBodyChecksum,
            accepted.CompletedAt,
            outcome.Attempts.Any(attempt => attempt.WasSchemaCorrection));

        // AiSafetyWarnings.CarryForward is not called: the answer is a set of catalogue keys the server supplied and
        // reproduces no part of the recipe's own words, so there is no caution of the source's for it to drop
        // (PC-276). What stands in its place is that nothing here decides anything about an allergen — PantryCooks
        // computes a recipe's flags from Catalog's answers about the ingredient, and only once a person has confirmed
        // which ingredient it is.
        var proposed = Resolve(lines, document);

        LogProposed(logger, draft!.RecipeId, lines.Count, proposed.Count);

        return AiTaskHandlerOutcome.Answered(
            provenance,
            outcome.Attempts,
            new RecipeLineParsesProposedV1(
                context.TaskId,
                draft.RecipeId,
                context.Owner.Id.ToString(),
                proposed,
                accepted.ModelName,
                accepted.PromptTemplateId,
                accepted.PromptTemplateVersion,
                clock.UtcNow));
    }

    /// <summary>
    /// The answers that chose a candidate, mapped back from the number and key the model answered with to the line
    /// and ingredient Recipes named.
    /// </summary>
    /// <remarks>
    /// An empty key is dropped here rather than travelling as a proposal of nothing: "none of these" is the parser's
    /// existing answer, so there is nothing for the author to accept. The validator has already refused any key that
    /// was not a candidate of that line, so the lookup below cannot miss.
    /// </remarks>
    private static IReadOnlyList<ProposedLineIngredientV1> Resolve(
        IReadOnlyList<Recipes.Contracts.RecipeAssistLineV1> lines, RecipeLineParseDocument document)
    {
        var proposed = new List<ProposedLineIngredientV1>(document.Lines.Count);

        foreach (var answer in document.Lines)
        {
            if (answer.Key.Length == 0)
            {
                continue;
            }

            var line = lines[answer.Line - 1];
            var candidate = line.Candidates.First(
                offered => string.Equals(offered.Key, answer.Key, StringComparison.Ordinal));

            // The words this reading was made of, as a hash. Recipes holds the reading to them, so one accepted onto
            // a line its author rewrote in the meantime confirms nothing (RP.3.6, the AI-safety review's D1).
            proposed.Add(new ProposedLineIngredientV1(
                line.Id,
                candidate.Id,
                candidate.Key,
                Recipes.Contracts.RecipeAssistFingerprint.Of(line.Text)));
        }

        return proposed;
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Ingredient lines were read for a draft recipe. recipeId={RecipeId} asked={Asked} proposed={Proposed}")]
    private static partial void LogProposed(ILogger logger, Guid recipeId, int asked, int proposed);
}
