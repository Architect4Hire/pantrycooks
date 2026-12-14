using PantryCooks.Ai.Domain.Managers.Envelope;
using PantryCooks.Ai.Domain.Managers.Output;

namespace PantryCooks.Ai.Domain.Gateways;

/// <summary>One request for a completion, already assembled and already bounded.</summary>
/// <param name="Envelope">The built prompt. The gateway sends it and never rewrites it.</param>
/// <param name="Kind">The task kind, which decides this call's output ceiling.</param>
/// <param name="ExpectedSchemaVersion">The output schema version the answer is held to.</param>
/// <param name="PromptTemplateId">Recorded per attempt, for provenance.</param>
/// <param name="PromptTemplateVersion">Recorded per attempt, for provenance.</param>
/// <param name="PromptBodyChecksum">
/// The exact body that was rendered, so an answer stays explainable after the template moves.
/// </param>
/// <param name="CorrelationId">Ties every attempt to the task that caused it.</param>
/// <param name="Validate">
/// How the provider's raw text becomes <typeparamref name="TDocument"/>. The gateway calls this rather than
/// hard-coding a validator, so each capability is held to its own schema and its own domain rules.
/// </param>
public sealed record AiCompletionRequest<TDocument>(
    PromptEnvelope Envelope,
    string Kind,
    string ExpectedSchemaVersion,
    string PromptTemplateId,
    string PromptTemplateVersion,
    string PromptBodyChecksum,
    Guid CorrelationId,
    AiOutputValidatorDelegate<TDocument> Validate)
    where TDocument : class;

/// <summary>What one provider attempt cost and how it ended.</summary>
/// <remarks>
/// <b>No content, by construction.</b> There is no field here for a prompt, a rendered envelope or a model response —
/// <c>.claude/rules/ai.md</c> forbids logging those by default, and a record with nowhere to put them cannot
/// accumulate them. <see cref="FailureSummary"/> is a short sanitized reason, never a payload.
/// </remarks>
public sealed record AiAttemptRecord
{
    public required int AttemptNumber { get; init; }

    public required string ProviderName { get; init; }

    public required string ModelName { get; init; }

    public string? ModelDeployment { get; init; }

    public required string PromptTemplateId { get; init; }

    public required string PromptTemplateVersion { get; init; }

    public required string PromptBodyChecksum { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    public required DateTimeOffset CompletedAt { get; init; }

    public required int LatencyMilliseconds { get; init; }

    /// <summary>Null when the provider did not report usage, which is not the same as zero.</summary>
    public int? InputTokens { get; init; }

    /// <inheritdoc cref="InputTokens"/>
    public int? OutputTokens { get; init; }

    public bool SafetyBlocked { get; init; }

    /// <summary>
    /// Whether the request actually left for a provider.
    /// </summary>
    /// <remarks>
    /// <b>What decides whether the account pays for it.</b> PC-278 says a failure that reached no provider costs
    /// nothing, and most failures did reach one — a timeout waited for an answer, a rate limit and a safety block came
    /// back from the provider, a malformed reply is a reply. An attempt the circuit breaker shed, or one made on a
    /// host with no model configured, sent nothing at all, and charging a cook the per-call estimate for it was the
    /// gap the architecture review found.
    /// </remarks>
    public bool ReachedProvider { get; init; } = true;

    /// <summary>Null when the attempt succeeded.</summary>
    public AiFailureCategory? FailureCategory { get; init; }

    /// <summary>A short sanitized reason. Never a provider payload or a transcript.</summary>
    public string? FailureSummary { get; init; }

    public required Guid CorrelationId { get; init; }

    /// <summary>Whether this attempt was a correction of the previous one rather than a fresh ask.</summary>
    public bool WasSchemaCorrection { get; init; }
}

/// <summary>
/// The result of a completion: a validated document of the capability's own shape, or the failure that stopped it —
/// plus one <see cref="AiAttemptRecord"/> per provider call made along the way.
/// </summary>
public sealed record AiCompletionOutcome<TDocument>
    where TDocument : class
{
    public TDocument? Document { get; init; }

    public AiOutputFailure? Failure { get; init; }

    /// <summary>Every attempt, in order. Never empty: a call that reached no provider is not an outcome.</summary>
    public required IReadOnlyList<AiAttemptRecord> Attempts { get; init; }

    public bool Succeeded => Failure is null && Document is not null;
}
