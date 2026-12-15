using Microsoft.Extensions.Logging;
using PantryCooks.Ai.Contracts;
using PantryCooks.Ai.Domain.Gateways;
using PantryCooks.Ai.Domain.Managers.Envelope;
using PantryCooks.Ai.Domain.Managers.Generated;
using PantryCooks.Ai.Domain.Managers.Output;
using PantryCooks.Ai.Domain.Managers.Tasks;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Community.Contracts;

namespace PantryCooks.Ai.Domain.Managers.Moderation;

/// <summary>
/// The first AI capability (AI-07, RP.3.4): it reads one thing waiting in the moderation queue and scores it for
/// spam and toxicity, so a moderator can see the worst of a queue first.
/// </summary>
/// <remarks>
/// <para>
/// <b>It decides nothing and publishes nothing.</b> Its answer is a score Community stores beside the item; the item
/// is waiting when the run starts and waiting when it ends, and the only thing that moves it is a moderator's
/// decision (<c>.claude/rules/community.md</c>, "Moderation"). There is no field in its output for a decision and no
/// code path from here to one.
/// </para>
/// <para>
/// Reached only through the run pipeline, which has already recorded the task, claimed it under a lease and taken a
/// metered hold. A model is reachable only through <see cref="IAiCompletionGateway"/>, so "no provider call without a
/// metered hold" holds by construction rather than by this file remembering it.
/// </para>
/// <para>
/// <b>What it reads, and where that lands.</b> One hop to Community for the item it was told to read, and the title
/// goes into the UNTRUSTED_TEXT segment — never into the prompt body. A title is a person's words, and a template
/// input reaches the model as instruction, past the fence and past the cross-owner check (PC-284). The body's one
/// input is the item's kind, a value from Community's published closed list.
/// </para>
/// <para>
/// <b>The owner key is the platform's, and what that costs.</b> The run acts for the account its command named, which
/// for this capability is the reserved platform account rather than the author's: the platform pays to moderate a
/// submission, not the cook who made it. So the envelope's cross-owner check cannot catch retrieval that answered
/// about a different item, because every item would carry the same key. What replaces it is narrower and exact: the
/// handler asks for one id and refuses an answer whose own id is not that id.
/// </para>
/// </remarks>
internal sealed partial class ModerationScoreHandler(
    IModerationQueueGateway queue,
    IAiCompletionGateway completions,
    IClock clock,
    ILogger<ModerationScoreHandler> logger) : IAiTaskHandler
{
    /// <summary>Its catalogue entry, as a capability declares itself.</summary>
    public static AiTaskDescriptor Descriptor { get; } = new(
        AiTaskKinds.ModerationScore,
        "moderation.score",

        // "Read by AI": a model read the item and reported on it. Nothing was drafted and nothing was made.
        AiGeneratedKind.Read,

        // It makes no claim about food, so no class's extra caution applies — and None still forbids every assurance,
        // which is the paragraph that matters when the thing being read is a stranger's words (PC-274).
        Prompts.PromptSafetyClass.None);

    public string Kind => AiTaskKinds.ModerationScore;

    public async Task<AiTaskHandlerOutcome> HandleAsync(
        AiTaskExecutionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.SubjectId is not { } itemId || itemId == Guid.Empty)
        {
            return AiTaskHandlerOutcome.Failed(new AiOutputFailure(
                AiFailureCategory.Validation,
                ModerationScoreFailures.NoSubject,
                "the command named no queued item to read",
                IsCorrectableByReprompt: false));
        }

        ModerationQueueItemV1? item;

        try
        {
            item = await queue.FindAsync(itemId, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (
            exception is HttpRequestException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // Community is down, refused, or did not answer in time. Worth another delivery: nothing is wrong with
            // the ask. A client timeout arrives as a cancellation rather than as an HTTP failure, which is why it is
            // named here — without it a slow Community read was reported as the capability's own bug (found by the
            // AI-safety review). A cancellation of *this* run is the host stopping, and is left to the pipeline to
            // re-throw.
            LogQueueUnreachable(logger, itemId, exception);

            return AiTaskHandlerOutcome.Failed(new AiOutputFailure(
                AiFailureCategory.Provider,
                ModerationScoreFailures.QueueUnavailable,
                "the moderation queue could not be read",
                IsCorrectableByReprompt: true));
        }

        if (item is null)
        {
            // Gone since the work was asked for. Not an error and not worth retrying: there is nothing to score.
            return AiTaskHandlerOutcome.Failed(new AiOutputFailure(
                AiFailureCategory.Validation,
                ModerationScoreFailures.ItemNotFound,
                "the queued item this was asked about no longer exists",
                IsCorrectableByReprompt: false));
        }

        if (item.Id != itemId)
        {
            // The guard that stands in for the envelope's cross-owner check here: this run asked about one item, and
            // an answer about another is retrieval that went wrong, whatever it carries.
            return AiTaskHandlerOutcome.Failed(new AiOutputFailure(
                AiFailureCategory.Validation,
                ModerationScoreFailures.ItemMismatch,
                "the moderation queue answered about a different item",
                IsCorrectableByReprompt: false));
        }

        if (!ModerationKinds.All.Contains(item.Kind, StringComparer.Ordinal))
        {
            // The one template input, and it may only ever be a value from a closed list the server chose (PC-284).
            // A kind Community has started publishing and this deployment has not heard of is refused rather than
            // rendered into the instruction position.
            return AiTaskHandlerOutcome.Failed(new AiOutputFailure(
                AiFailureCategory.Validation,
                ModerationScoreFailures.KindUnknown,
                "the queued item is of a kind this capability does not know",
                IsCorrectableByReprompt: false));
        }

        var envelope = PromptEnvelopeBuilder.For(context.Owner, context.Template)
            .WithTask(context.Template.Render(new Dictionary<string, string>
            {
                ["itemKind"] = item.Kind,

                // The reasons the validator will accept, rendered rather than restated in the body, so the words the
                // model is shown and the words it is held to cannot drift apart. Both inputs are values the server
                // chose from a closed list, which is the only thing a template input may be (PC-284): without this
                // one the model was asked to pick from a list it could not see, and every invented reason refused an
                // answer for something nobody had told it (found by the AI-safety review).
                ["reasons"] = string.Join(", ", ModerationScoreFlags.All),
            }))
            .WithOutputSchema(
                AiOutputSchemaExporter.Export(typeof(ModerationScoreDocument)), context.Template.OutputSchemaVersion)

            // The author's own words, fenced and assumed hostile — which for this capability is not a precaution but
            // the point: the text being scored is text somebody may well have written to get past a moderator.
            .WithUntrustedText(context.Owner, item.Title)
            .Build();

        var outcome = await completions.CompleteAsync(
            new AiCompletionRequest<ModerationScoreDocument>(
                envelope,
                context.Kind,
                context.Template.OutputSchemaVersion,
                context.Template.Id,
                context.Template.Version.ToString(),
                context.Template.BodyChecksum,
                context.CorrelationId,
                ModerationScoreValidator.Validate),
            cancellationToken).ConfigureAwait(false);

        if (!outcome.Succeeded)
        {
            // Every attempt, the failed ones included: each cost a provider call, and the hold settles at what every
            // call cost.
            return AiTaskHandlerOutcome.Failed(outcome.Failure!, outcome.Attempts);
        }

        // AiSafetyWarnings.CarryForward is not called, and that is a judgement rather than an omission: it carries a
        // source recipe's cautions into an answer derived from it (PC-276), and this answer is derived from a title
        // and carries no recipe's words at all. Nothing of what a cook will cook passes through here.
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

        LogScored(logger, itemId, document.Spam, document.Toxicity, document.Flags.Count);

        return AiTaskHandlerOutcome.Answered(
            provenance,
            outcome.Attempts,
            new ModerationScoredV1(
                context.TaskId,
                itemId,
                document.Spam,
                document.Toxicity,
                document.Flags,
                string.IsNullOrWhiteSpace(document.Note) ? null : document.Note.Trim(),
                accepted.ModelName,
                accepted.PromptTemplateId,
                accepted.PromptTemplateVersion,
                clock.UtcNow));
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The moderation queue could not be read for a scoring run. itemId={ItemId}")]
    private static partial void LogQueueUnreachable(ILogger logger, Guid itemId, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "A moderation item was scored. itemId={ItemId} spam={Spam} toxicity={Toxicity} flags={FlagCount}")]
    private static partial void LogScored(ILogger logger, Guid itemId, int spam, int toxicity, int flagCount);
}

/// <summary>
/// Why a scoring run could not answer (AI-07, RP.3.4): stable codes the asking service reads off
/// <c>Ai.AiTaskFailed</c>.
/// </summary>
/// <remarks>
/// Each says what went wrong and nothing about the item: a reason travels to Community, which already holds the
/// title, and a code is not where a cook's words belong.
/// </remarks>
public static class ModerationScoreFailures
{
    /// <summary>The command named no item.</summary>
    public const string NoSubject = "ai.moderation-score.subject_missing";

    /// <summary>Community could not be reached. Worth another delivery.</summary>
    public const string QueueUnavailable = "ai.moderation-score.queue_unavailable";

    /// <summary>The item is gone. There is nothing to score and nothing to retry.</summary>
    public const string ItemNotFound = "ai.moderation-score.item_not_found";

    /// <summary>The queue answered about a different item than the one asked about.</summary>
    public const string ItemMismatch = "ai.moderation-score.item_mismatch";

    /// <summary>The item is of a kind this deployment's capability does not know.</summary>
    public const string KindUnknown = "ai.moderation-score.kind_unknown";
}
