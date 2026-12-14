using PantryCooks.Ai.Domain.Managers.Output;

namespace PantryCooks.Ai.Domain.Managers.Tasks;

/// <summary>One piece of AI work as its account reads it back.</summary>
/// <remarks>
/// Provenance and state, never the answer: what a model produced belongs to the service that asked for it, and the
/// account reads it there. What this says is that a model was involved, which one, from which prompt version, and
/// whether a correction was spent — the facts a label and a provenance line are drawn from.
/// </remarks>
/// <param name="Id">The task's id, which the asking service chose.</param>
/// <param name="Kind">One of <c>AiTaskKinds</c>.</param>
/// <param name="Status">Where it is: <c>requested</c>, <c>running</c>, <c>completed</c> or <c>failed</c>.</param>
/// <param name="RequestedAt">When the command was written.</param>
/// <param name="CompletedAt">When it finished or stopped.</param>
/// <param name="FailureReason">A stable <c>ai.*</c> code, when it failed.</param>
/// <param name="ModelName">The model that answered, when one did.</param>
/// <param name="PromptTemplateId">The template the accepted answer came from.</param>
/// <param name="PromptTemplateVersion">Its version.</param>
/// <param name="WasCorrected">Whether the accepted answer came after a correction.</param>
public sealed record AiTaskServiceModel(
    Guid Id,
    string Kind,
    string Status,
    DateTimeOffset RequestedAt,
    DateTimeOffset? CompletedAt,
    string? FailureReason,
    string? ModelName,
    string? PromptTemplateId,
    string? PromptTemplateVersion,
    bool WasCorrected);

/// <summary>How a run ended, as the pipeline reports it to the consumer that drove it.</summary>
public enum AiRunOutcome
{
    /// <summary>Not declared.</summary>
    Unspecified = 0,

    /// <summary>The handler answered; the hold is settled and <c>AiTaskCompleted</c> is on the outbox.</summary>
    Completed = 1,

    /// <summary>
    /// It failed for a reason another attempt cannot cure; the hold is settled or released and <c>AiTaskFailed</c> is
    /// on the outbox. The message is completed rather than retried.
    /// </summary>
    Failed = 2,

    /// <summary>
    /// It failed transiently — a provider outage, a contended period — and the task is left claimable. The consumer
    /// lets the message be redelivered, and Service Bus's delivery count is what eventually dead-letters it.
    /// </summary>
    Retry = 3,

    /// <summary>
    /// The task was already finished, so this delivery did nothing. The message is completed: a redelivery of work
    /// already done must never pay a provider twice.
    /// </summary>
    AlreadyFinished = 4,

    /// <summary>Another worker holds the lease. The message is completed; that worker will answer.</summary>
    Claimed = 5,
}

/// <summary>What one run did, and why.</summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Failure">The failure, when there was one.</param>
public sealed record AiRunResult(AiRunOutcome Outcome, AiOutputFailure? Failure = null);
