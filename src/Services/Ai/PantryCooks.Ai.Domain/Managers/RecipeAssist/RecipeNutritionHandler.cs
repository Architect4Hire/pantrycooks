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
/// Estimates what each ingredient line of a member's own draft contributes, so Recipes can total it per serving
/// (AI-04, RP.3.6).
/// </summary>
/// <remarks>
/// <para>
/// <b>Per line, because the arithmetic is not the model's.</b> The policy segment every prompt carries forbids a
/// model to add figures up or scale them between serving sizes, and a nutrition estimate is arithmetic. Asking about
/// one line at a time is how the two are reconciled: the model recalls what a quantity of an ingredient contributes,
/// Recipes adds the known lines up and divides by the serving count its author entered, and nothing a cook is shown
/// was computed by a model (<c>.claude/rules/ai.md</c>, "Deterministic work stays deterministic").
/// </para>
/// <para>
/// <b>Unknown is an answer.</b> A line the model could not read reports so, and Recipes shows it as missing — never
/// as zero, which is the one thing <c>.claude/rules/recipes.md</c> says a nutrition figure may not do.
/// </para>
/// <para>
/// It is asked for only where the author has said how many the recipe serves, because without that there is nothing
/// to divide by and an estimate for "the whole pot" is a figure nobody can use. Recipes does not ask without one;
/// this refuses the race.
/// </para>
/// </remarks>
internal sealed partial class RecipeNutritionHandler(
    IRecipeDraftGateway recipes,
    IAiCompletionGateway completions,
    IClock clock,
    ILogger<RecipeNutritionHandler> logger) : IAiTaskHandler
{
    /// <summary>Its catalogue entry, as a capability declares itself.</summary>
    public static AiTaskDescriptor Descriptor { get; } = new(
        AiTaskKinds.RecipeNutrition,
        "recipe.nutrition",
        AiGeneratedKind.Read,

        // The one class RP.3.3 wrote and nothing used: every figure is an estimate, says so, and reports missing
        // data as missing; nothing here is dietary or medical advice and no figure is anybody's target (PC-274).
        Prompts.PromptSafetyClass.NutritionEstimate);

    public string Kind => AiTaskKinds.RecipeNutrition;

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

        if (draft!.Servings is not > 0)
        {
            return RecipeAssistRun.Fail(
                AiFailureCategory.Validation,
                RecipeAssistFailures.ServingsMissing,
                "the recipe does not say how many it serves",
                correctable: false);
        }

        var lines = RecipeAssistRun.LinesToEstimate(draft);

        if (lines.Count == 0)
        {
            return RecipeAssistRun.Fail(
                AiFailureCategory.Validation,
                RecipeAssistFailures.NothingToRead,
                "the recipe has no ingredient lines with anything written on them",
                correctable: false);
        }

        var envelope = PromptEnvelopeBuilder.For(context.Owner, context.Template)
            .WithTask(context.Template.Render(new Dictionary<string, string>
            {
                // The bounds the validator enforces, rendered rather than restated in the body, so the figures the
                // model is held to and the figures it is told about cannot drift apart. Both are server-chosen
                // numbers, which is the only thing a template input may be (PC-284).
                ["maxKcal"] = RecipeAssistLimits.MaxKcalPerLine.ToString(
                    System.Globalization.CultureInfo.InvariantCulture),
                ["maxGrams"] = RecipeAssistLimits.MaxGramsPerLine.ToString(
                    System.Globalization.CultureInfo.InvariantCulture),
            }))
            .WithOutputSchema(
                AiOutputSchemaExporter.Export(typeof(RecipeNutritionDocument)), context.Template.OutputSchemaVersion)

            // The lines only, and no serving count: anything about the dish is a total, and a total is Recipes'.
            .WithSource(context.Owner, RecipeAssistRun.DescribeForNutrition(lines))
            .Build();

        var outcome = await completions.CompleteAsync(
            new AiCompletionRequest<RecipeNutritionDocument>(
                envelope,
                context.Kind,
                context.Template.OutputSchemaVersion,
                context.Template.Id,
                context.Template.Version.ToString(),
                context.Template.BodyChecksum,
                context.CorrelationId,
                RecipeNutritionValidator.Against(lines.Count)),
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

        // AiSafetyWarnings.CarryForward is not called: the answer is five whole numbers a line and carries no word of
        // the recipe, so there is no caution of the source's to drop (PC-276). What the source's cautions bear on is
        // the recipe's own page, which this changes nothing about.
        var estimated = Resolve(lines, document);

        LogEstimated(logger, draft.RecipeId, lines.Count, estimated.Count(line => line.Known));

        return AiTaskHandlerOutcome.Answered(
            provenance,
            outcome.Attempts,
            new RecipeNutritionEstimatedV1(
                context.TaskId,
                draft.RecipeId,
                context.Owner.Id.ToString(),
                estimated,
                accepted.ModelName,
                accepted.PromptTemplateId,
                accepted.PromptTemplateVersion,
                clock.UtcNow));
    }

    /// <summary>
    /// Every line asked about, mapped from the number the model answered by to the line Recipes named.
    /// </summary>
    /// <remarks>
    /// <b>Every line, not only the answered ones.</b> A line the model left out of its reply is reported as unknown,
    /// because Recipes must be able to say how many of the recipe's lines went into the total — and a line silently
    /// absent from the estimate would make the total read as complete when it is not.
    /// </remarks>
    private static IReadOnlyList<EstimatedLineNutritionV1> Resolve(
        IReadOnlyList<Recipes.Contracts.RecipeAssistLineV1> lines, RecipeNutritionDocument document)
    {
        var answers = document.Lines.ToDictionary(line => line.Line);

        return
        [
            .. lines.Select((line, index) =>
                answers.TryGetValue(index + 1, out var answer) && answer.Known
                    ? new EstimatedLineNutritionV1(
                        line.Id, true, answer.Kcal, answer.ProteinGrams, answer.FatGrams, answer.CarbohydrateGrams)
                    : new EstimatedLineNutritionV1(line.Id, false, 0, 0, 0, 0)),
        ];
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "A draft recipe's lines were estimated. recipeId={RecipeId} asked={Asked} known={Known}")]
    private static partial void LogEstimated(ILogger logger, Guid recipeId, int asked, int known);
}
