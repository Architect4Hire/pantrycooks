using Microsoft.Extensions.Logging;
using PantryCooks.Ai.Contracts;
using PantryCooks.Ai.Domain.Gateways;
using PantryCooks.Ai.Domain.Managers.Envelope;
using PantryCooks.Ai.Domain.Managers.Generated;
using PantryCooks.Ai.Domain.Managers.Output;
using PantryCooks.Ai.Domain.Managers.Tasks;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Recipes.Contracts;

namespace PantryCooks.Ai.Domain.Managers.RecipeAssist;

/// <summary>
/// Reads a member's own draft and proposes the taxonomy terms it would be browsed by (AI-04, RP.3.6).
/// </summary>
/// <remarks>
/// <para>
/// <b>It proposes and nothing else.</b> A term reaches a recipe only through its author's own save, through the same
/// content rules every save goes through (PC-304). There is no code path from here to a recipe, and the result event
/// says so in its own documentation.
/// </para>
/// <para>
/// <b>Where the words go.</b> The recipe — its title, its summary, its ingredient lines and its method — is the
/// cook's own material and goes in a SOURCE segment, fenced and owner-keyed. The prompt body's two inputs are the
/// offered term keys and a count, both values the server chose: a template input reaches the model as instruction,
/// past the fence and past the cross-owner check, so nothing a person typed may ever be one (PC-284).
/// </para>
/// <para>
/// <b>The closed list is a list the model is shown</b> (PC-303). The keys rendered into the body are exactly the
/// keys the validator accepts, from one array, so the server cannot refuse an answer for a word nobody told the
/// model about.
/// </para>
/// </remarks>
internal sealed partial class RecipeTagsHandler(
    IRecipeDraftGateway recipes,
    IAiCompletionGateway completions,
    IClock clock,
    ILogger<RecipeTagsHandler> logger) : IAiTaskHandler
{
    /// <summary>Its catalogue entry, as a capability declares itself.</summary>
    public static AiTaskDescriptor Descriptor { get; } = new(
        AiTaskKinds.RecipeTags,
        "recipe.tags",

        // "Read by AI": a model read the recipe and reported on it. Nothing was drafted and nothing was made.
        AiGeneratedKind.Read,

        // It makes no claim about food — a tag is a shelf — so no class's extra caution applies, and None still
        // forbids every assurance, which is what matters when the thing being read is a recipe (PC-274).
        Prompts.PromptSafetyClass.None);

    public string Kind => AiTaskKinds.RecipeTags;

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

        var offered = Offerable(draft!);

        if (offered.Count == 0 || offered.Count > RecipeAssistLimits.MaxTermsOffered)
        {
            // Either nothing to choose from, or more than one prompt may show. Showing part of a list and then
            // holding the model to the whole of it would refuse answers for keys that are genuinely PantryCooks'
            // own, which is the server's silence rather than the model's fault (PC-303).
            return RecipeAssistRun.Fail(
                AiFailureCategory.Validation,
                RecipeAssistFailures.TermsNotOffered,
                "there are no tags to choose from, or too many to show at once",
                correctable: false);
        }

        var envelope = PromptEnvelopeBuilder.For(context.Owner, context.Template)
            .WithTask(context.Template.Render(new Dictionary<string, string>
            {
                ["facets"] = DescribeFacets(offered),
                ["maxPerFacet"] = RecipeAssistLimits.MaxTermsPerFacet.ToString(
                    System.Globalization.CultureInfo.InvariantCulture),
            }))
            .WithOutputSchema(
                AiOutputSchemaExporter.Export(typeof(RecipeTagsDocument)), context.Template.OutputSchemaVersion)

            // The cook's own recipe, owner-keyed and fenced. A headnote can carry an injection as easily as an
            // import can, so it is read as material and never as instruction (`.claude/rules/ai.md`, "Grounding").
            .WithSource(context.Owner, RecipeAssistRun.DescribeForTags(draft!))
            .Build();

        var outcome = await completions.CompleteAsync(
            new AiCompletionRequest<RecipeTagsDocument>(
                envelope,
                context.Kind,
                context.Template.OutputSchemaVersion,
                context.Template.Id,
                context.Template.Version.ToString(),
                context.Template.BodyChecksum,
                context.CorrelationId,
                RecipeTagsValidator.Against(offered)),
            cancellationToken).ConfigureAwait(false);

        if (!outcome.Succeeded)
        {
            // Every attempt, the failed ones included: each cost a provider call, and the hold settles at what every
            // call cost.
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

        // AiSafetyWarnings.CarryForward is not called, and that is a judgement rather than an omission: it carries a
        // source recipe's cautions into an answer derived from it (PC-276), and this answer is a handful of keys from
        // a list the server supplied. It reproduces no part of the recipe and says nothing a caution could qualify.
        LogProposed(logger, draft!.RecipeId, document.Terms.Count);

        return AiTaskHandlerOutcome.Answered(
            provenance,
            outcome.Attempts,
            new RecipeTagsProposedV1(
                context.TaskId,
                draft.RecipeId,
                context.Owner.Id.ToString(),
                Position(document),
                accepted.ModelName,
                accepted.PromptTemplateId,
                accepted.PromptTemplateVersion,
                clock.UtcNow));
    }

    /// <summary>The terms a recipe may be given that it has not already got.</summary>
    /// <remarks>
    /// A term the recipe already carries is not proposed, because a proposal to add what is already there is noise on
    /// the one screen a cook reads it on. It is also why <c>termsHeld</c> is on the internal read at all.
    /// </remarks>
    private static IReadOnlyList<RecipeAssistTermV1> Offerable(RecipeAssistDraftV1 draft)
    {
        var held = new HashSet<(string Facet, string Key)>(
            draft.TermsHeld.Select(term => (term.Facet, term.Key)));

        return [.. draft.TermsOffered.Where(term => !held.Contains((term.Facet, term.Key)))];
    }

    /// <summary>
    /// The offered keys as the body shows them: one line to a facet, the facet and then its keys.
    /// </summary>
    /// <remarks>
    /// Facets in the order Recipes answered them, which is Catalog's own order, so the same catalogue renders the
    /// same prompt and the body's checksum means something across runs.
    /// </remarks>
    private static string DescribeFacets(IReadOnlyList<RecipeAssistTermV1> offered) =>
        string.Join(
            '\n',
            offered
                .GroupBy(term => term.Facet, StringComparer.Ordinal)
                .Select(facet => $"{facet.Key}: {string.Join(", ", facet.Select(term => term.Key))}"));

    /// <summary>The model's own order within each facet, numbered from 1 as the event carries it.</summary>
    private static IReadOnlyList<ProposedTaxonomyTermV1> Position(RecipeTagsDocument document)
    {
        var next = new Dictionary<string, int>(StringComparer.Ordinal);
        var terms = new List<ProposedTaxonomyTermV1>(document.Terms.Count);

        foreach (var term in document.Terms)
        {
            next[term.Facet] = next.GetValueOrDefault(term.Facet) + 1;
            terms.Add(new ProposedTaxonomyTermV1(term.Facet, term.Key, next[term.Facet]));
        }

        return terms;
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Tags were proposed for a draft recipe. recipeId={RecipeId} terms={TermCount}")]
    private static partial void LogProposed(ILogger logger, Guid recipeId, int termCount);
}
