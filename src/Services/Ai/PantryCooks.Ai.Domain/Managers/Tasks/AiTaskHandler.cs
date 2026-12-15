using PantryCooks.Ai.Domain.Gateways;
using PantryCooks.Ai.Domain.Managers.Envelope;
using PantryCooks.Ai.Domain.Managers.Generated;
using PantryCooks.Ai.Domain.Managers.Output;
using PantryCooks.Ai.Domain.Managers.Prompts;
using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Ai.Domain.Managers.Tasks;

/// <summary>
/// What one capability does, once its task has been claimed and its hold taken.
/// </summary>
/// <remarks>
/// <para>
/// A handler is reached only through the run pipeline: the task is claimed under a lease, a hold is taken against the
/// account's allowance, and only then is the handler called. That ordering is what makes "no provider call without a
/// metered hold" structural rather than a rule to remember — a handler has no way to reach a model except
/// <c>IAiCompletionGateway</c>, which is itself only reachable from inside a run.
/// </para>
/// <para>
/// <b>No handler exists yet.</b> RP.3.3 builds the foundation and no capability; moderation pre-scoring (AI-07,
/// RP.3.4) implements the first one. A handler is registered keyed by its kind, beside its entry in
/// <see cref="AiTaskCatalog"/>.
/// </para>
/// <para>
/// A handler calls facades, never a <c>DbContext</c>, a repository or a gateway of another service's
/// (<c>.claude/rules/ai.md</c>), and never takes an account or household id from a model: its context already carries
/// the one it is running for.
/// </para>
/// </remarks>
public interface IAiTaskHandler
{
    /// <summary>The kind this handler answers for, matching its <see cref="AiTaskDescriptor.Kind"/>.</summary>
    string Kind { get; }

    /// <summary>Does the work and reports what happened.</summary>
    Task<AiTaskHandlerOutcome> HandleAsync(AiTaskExecutionContext context, CancellationToken cancellationToken);
}

/// <summary>
/// What a handler is given: the task it is running, the owner it is running for, and the template it renders.
/// </summary>
/// <remarks>
/// <see cref="Owner"/> is resolved by the pipeline from the revalidated message, never by the handler and never from a
/// model's argument. It is the same key the handler must pass to every envelope segment, which is what lets the
/// builder catch retrieval that answered for somebody else.
/// </remarks>
/// <param name="TaskId">The task, as the asking service named it.</param>
/// <param name="Kind">The kind being run.</param>
/// <param name="Owner">The account this run is for, and whose allowance pays for it.</param>
/// <param name="SubjectId">What the work is about, as the asking service named it.</param>
/// <param name="CorrelationId">Ties this run's calls, logs and traces together.</param>
/// <param name="Template">The prompt template the catalogue named for this kind, already loaded and validated.</param>
public sealed record AiTaskExecutionContext(
    Guid TaskId,
    string Kind,
    PromptOwnerKey Owner,
    Guid? SubjectId,
    Guid CorrelationId,
    PromptTemplate Template);

/// <summary>What a handler produced: a labelled answer, or the reason there isn't one.</summary>
/// <remarks>
/// <para>
/// A handler never publishes, never settles the hold and never writes the task's final state: it reports, and the run
/// pipeline does those three things in one transaction. A handler that wrote them itself could leave a hold standing
/// after a failure it reported, which is the leak the sweep exists to catch rather than to cover for.
/// </para>
/// <para>
/// <see cref="Provenance"/> is required on success, so an answer cannot reach a cook unlabelled: it is what a page
/// draws <c>pc-generated-label</c> from (<c>.claude/rules/ai.md</c>, "Output lifecycle and labeling").
/// </para>
/// </remarks>
public sealed record AiTaskHandlerOutcome
{
    private AiTaskHandlerOutcome(
        AiProvenance? provenance,
        AiOutputFailure? failure,
        IReadOnlyList<AiAttemptRecord> attempts,
        IIntegrationEvent? result = null) =>
        (Provenance, Failure, Attempts, Result) = (provenance, failure, attempts, result);

    /// <summary>What produced the answer, for the label and the record. Null when it failed.</summary>
    public AiProvenance? Provenance { get; }

    /// <summary>
    /// The capability's own result, for the pipeline to write to the outbox beside <c>Ai.AiTaskCompleted</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// RP.3.3 left this open deliberately: <c>Ai.AiTaskCompleted</c> says that there is a result and not what it is,
    /// because the shape of a result is the capability's (PC-270). This is how one travels — the handler names the
    /// event and the <b>pipeline</b> enqueues it, inside the transaction that writes the task's final state, the call
    /// records and the settled hold. A handler that published for itself could announce a result the run then rolled
    /// back.
    /// </para>
    /// <para>
    /// Null is ordinary: a capability whose asking service needs nothing but "it finished" reports none, and a
    /// failure never carries one.
    /// </para>
    /// </remarks>
    public IIntegrationEvent? Result { get; }

    /// <summary>Why there is no answer. Null when it succeeded.</summary>
    public AiOutputFailure? Failure { get; }

    /// <summary>
    /// Every provider call the handler made, exactly as <c>IAiCompletionGateway</c> reported them — including the ones
    /// that failed.
    /// </summary>
    /// <remarks>
    /// <b>All of them, not just the last.</b> A retried transport failure and a corrected schema failure each cost a
    /// provider call, and the pipeline settles the hold at what every call cost. A handler that reported only its
    /// successful attempt would be asking an account to pay for one call and the platform to absorb the rest.
    /// </remarks>
    public IReadOnlyList<AiAttemptRecord> Attempts { get; }

    public bool Succeeded => Failure is null && Provenance is not null;

    /// <summary>
    /// The handler produced a labelled answer.
    /// </summary>
    /// <remarks>
    /// It publishes nothing and settles nothing: the pipeline writes the task's state, the call records, the hold,
    /// the answering event and <paramref name="result"/> together, in one transaction. What a capability's result is
    /// stored as remains the asking service's, which reads that event and owns the outcome.
    /// </remarks>
    /// <param name="provenance">What produced the answer, for its label.</param>
    /// <param name="attempts">Every provider call made, the failed ones included.</param>
    /// <param name="result">
    /// The capability's own result event, or null where the asking service needs only to know it finished.
    /// </param>
    public static AiTaskHandlerOutcome Answered(
        AiProvenance provenance, IReadOnlyList<AiAttemptRecord> attempts, IIntegrationEvent? result = null)
    {
        ArgumentNullException.ThrowIfNull(provenance);
        ArgumentNullException.ThrowIfNull(attempts);

        if (provenance.Kind is AiGeneratedKind.Unspecified)
        {
            throw new ArgumentException(
                "An answer carries the words its label uses. An unlabelled AI output is the one thing AI-09 forbids.",
                nameof(provenance));
        }

        return new AiTaskHandlerOutcome(provenance, null, attempts, result);
    }

    /// <summary>The handler could not produce an answer, for a reason the asking service is told.</summary>
    /// <param name="failure">Why.</param>
    /// <param name="attempts">
    /// Every provider call made before it gave up. Empty when none was: a failure that reached no provider costs
    /// nothing, and the hold goes back whole.
    /// </param>
    public static AiTaskHandlerOutcome Failed(
        AiOutputFailure failure, IReadOnlyList<AiAttemptRecord>? attempts = null)
    {
        ArgumentNullException.ThrowIfNull(failure);

        return new AiTaskHandlerOutcome(null, failure, attempts ?? []);
    }
}
