using PantryCooks.Ai.Domain.Managers.Metering;
using PantryCooks.Ai.Domain.Managers.Output;
using PantryCooks.BuildingBlocks.Persistence;

namespace PantryCooks.Ai.Domain.Managers.Tasks;

/// <summary>
/// Where one piece of AI work is (RP.3.3). A task arrives <see cref="Requested"/> and leaves by finishing or failing;
/// nothing here is a judgement about the answer's meaning, which belongs to the service that asked.
/// </summary>
public enum AiTaskStatus
{
    /// <summary>Not declared. Never valid on a stored row.</summary>
    Unspecified = 0,

    /// <summary>Recorded from the command, waiting for a worker to claim it.</summary>
    Requested = 1,

    /// <summary>Claimed under a lease, with a hold taken. The only state in which a provider may be called.</summary>
    Running = 2,

    /// <summary>Finished, the hold settled, and the asking service told.</summary>
    Completed = 3,

    /// <summary>Stopped, the hold settled or released, and the asking service told why.</summary>
    Failed = 4,
}

/// <summary>
/// One piece of AI work, as the AI service records it: what was asked, for which account, how it went, and nothing of
/// what the answer said.
/// </summary>
/// <remarks>
/// <para>
/// <b>The answer is not here and never will be.</b> A capability's result belongs to the service that asked for it —
/// a score to Community, an adapted recipe to Recipes — and the AI service keeps the provenance and the metering
/// (<c>.claude/rules/ai.md</c>: the AI service "returns results by event to the service that asked, which stores and
/// owns the outcome"). A column here for the answer would be the AI service quietly becoming a second owner of every
/// capability's data.
/// </para>
/// <para>
/// <see cref="Id"/> is the asking service's own id for the work, carried on <c>Ai.RunAiTask</c>. Chosen by the asker
/// so a redelivery and a retry name one task, which is what makes the whole run idempotent: a second delivery finds
/// the row and answers from it rather than paying a provider again.
/// </para>
/// <para>
/// Account-owned (<see cref="IAccountOwned"/>), so the context filters it to the caller's account and refuses a write
/// for any other. The worker that runs it is not the account, so it sets the caller it is acting for from the
/// revalidated message before reading anything — see <c>AiWorkerCaller</c>.
/// </para>
/// </remarks>
internal sealed class AiTask : IAccountOwned
{
    /// <summary>The asking service's id for this work, which is also the AI service's.</summary>
    public Guid Id { get; set; }

    public Guid AccountId { get; set; }

    /// <summary>One of <c>AiTaskKinds</c>, as the asking service named it.</summary>
    public required string Kind { get; set; }

    /// <summary>The service that asked, as that service names itself.</summary>
    public required string RequestedByService { get; set; }

    /// <summary>What the work is about, as the asking service names it. Opaque here.</summary>
    public Guid? SubjectId { get; set; }

    public AiTaskStatus Status { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public DateTimeOffset? StartedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    /// <summary>Ties every call record, every log line and every trace of this run together.</summary>
    public Guid CorrelationId { get; set; }

    /// <summary>The claim a worker is running it under, so a second worker cannot take it.</summary>
    public Guid? LeaseToken { get; set; }

    public DateTimeOffset? LeaseExpiresAt { get; set; }

    /// <summary>
    /// How many times it has been claimed. A run abandoned more often than the bound allows fails as
    /// <see cref="AiFailureCategory.LeaseAbandoned"/> rather than being claimed for ever.
    /// </summary>
    public int ClaimCount { get; set; }

    public AiFailureCategory? FailureCategory { get; set; }

    /// <summary>A stable <c>ai.*</c> code. Never a provider's words.</summary>
    public string? FailureReason { get; set; }

    /// <summary>A short sanitized summary, for an operator. Never a prompt, an answer or a provider payload.</summary>
    public string? FailureSummary { get; set; }

    /// <summary>The model that answered, once one has. Provenance, read back with the task.</summary>
    public string? ModelName { get; set; }

    /// <summary>The template the accepted answer came from.</summary>
    public string? PromptTemplateId { get; set; }

    public string? PromptTemplateVersion { get; set; }

    /// <summary>The <c>sha256:</c> of the exact body that produced it.</summary>
    public string? PromptBodyChecksum { get; set; }

    /// <summary>Whether the accepted answer came after a correction.</summary>
    public bool WasCorrected { get; set; }

    public int Version { get; set; }

    /// <summary>Every provider call made for this task, in order.</summary>
    public List<AiCallRecord> Calls { get; } = [];
}
