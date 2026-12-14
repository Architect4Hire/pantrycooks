using Microsoft.Extensions.DependencyInjection;
using PantryCooks.Ai.Domain.Gateways;
using PantryCooks.Ai.Domain.Managers.Envelope;
using PantryCooks.Ai.Domain.Managers.Generated;
using PantryCooks.Ai.Domain.Managers.Output;
using PantryCooks.Ai.Domain.Managers.Prompts;
using PantryCooks.Ai.Domain.Managers.Tasks;

namespace PantryCooks.Ai.Tests.Support;

/// <summary>
/// A capability standing in for a real one, written exactly as RP.3.4's will be: it builds an envelope, calls the
/// gateway, carries forward the source's safety cautions and reports a labelled answer.
/// </summary>
/// <remarks>
/// RP.3.3 registers no capability, so the run pipeline has nothing to run in a live deployment. This is what proves
/// the pipeline end to end — the hold, the ceiling, the correction, the guardrails, the charge, the provenance and the
/// answering event — and it is the pattern the next prompt copies.
/// </remarks>
public sealed class TestTaskHandler(IServiceScopeFactory scopes) : IAiTaskHandler
{
    /// <summary>The kind this deployment is asked for in the tests.</summary>
    public const string TaskKind = "test.guardrail-check";

    /// <summary>The schema version the template declares.</summary>
    public const string SchemaVersion = "test.guardrail-check.v1";

    /// <summary>Its catalogue entry, as a capability declares itself.</summary>
    public static AiTaskDescriptor Descriptor { get; } = new(
        TaskKind, TestTemplates.GuardrailCheck, AiGeneratedKind.Read, PromptSafetyClass.DietaryOrAllergen);

    /// <summary>The safety cautions the recipe this is derived from carries, which the answer must keep (AI-09).</summary>
    public List<Domain.Managers.Guardrails.AiSafetyWarning> SourceWarnings { get; } = [];

    /// <summary>What the handler was given, for a test to assert the pipeline resolved it rather than the message.</summary>
    public List<AiTaskExecutionContext> Handled { get; } = [];

    /// <summary>
    /// Run at the top of the handler, for a test that needs the capability itself to fail rather than the provider.
    /// </summary>
    /// <remarks>
    /// A failure the gateway classifies is not the same thing: the gateway catches it, the handler reports it, and the
    /// pipeline is never asked to cope with an exception. What both reviews found is the other case — a capability's
    /// own code throwing, with the attempts lost and nobody told.
    /// </remarks>
    public Action? Before { get; set; }

    public string Kind => TaskKind;

    public async Task<AiTaskHandlerOutcome> HandleAsync(
        AiTaskExecutionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        Handled.Add(context);
        Before?.Invoke();

        // The owner key the pipeline resolved, on every data segment: the last place a retrieval bug that answered
        // for a neighbour can be caught before the content reaches a model.
        var envelope = PromptEnvelopeBuilder.For(context.Owner, context.Template)
            .WithTask(context.Template.Render(new Dictionary<string, string> { ["itemKind"] = "recipe" }))
            .WithOutputSchema(AiOutputSchemaExporter.Export(typeof(TestOutputDocument)), SchemaVersion)
            .WithSource(context.Owner, "Ingredients: 200 g flour, 300 ml buttermilk")
            .Build();

        await using var scope = scopes.CreateAsyncScope();
        var gateway = scope.ServiceProvider.GetRequiredService<IAiCompletionGateway>();

        var outcome = await gateway.CompleteAsync(
            new AiCompletionRequest<TestOutputDocument>(
                envelope,
                context.Kind,
                SchemaVersion,
                context.Template.Id,
                context.Template.Version.ToString(),
                context.Template.BodyChecksum,
                context.CorrelationId,
                TestOutputValidator.Validate),
            cancellationToken).ConfigureAwait(false);

        if (!outcome.Succeeded)
        {
            // Every attempt, including the failed ones: each cost a provider call, and the hold settles at what every
            // call cost.
            return AiTaskHandlerOutcome.Failed(outcome.Failure!, outcome.Attempts);
        }

        // The guardrail that keeps an allergen warning visible on derived content (AI-09). A capability that drops
        // one is refused rather than quietly shown with less caution than its source.
        var (_, dropped) = Domain.Managers.Guardrails.AiSafetyWarnings.CarryForward(
            SourceWarnings, TestOutputValidator.WarningsOf(outcome.Document!));

        if (dropped.Count > 0)
        {
            return AiTaskHandlerOutcome.Failed(
                Domain.Managers.Guardrails.AiSafetyWarnings.Refusal(dropped), outcome.Attempts);
        }

        var accepted = outcome.Attempts[^1];

        return AiTaskHandlerOutcome.Answered(
            new AiProvenance(
                Descriptor.GeneratedKind,
                accepted.ModelName,
                accepted.PromptTemplateId,
                accepted.PromptTemplateVersion,
                accepted.PromptBodyChecksum,
                accepted.CompletedAt,
                outcome.Attempts.Any(attempt => attempt.WasSchemaCorrection)),
            outcome.Attempts);
    }
}
