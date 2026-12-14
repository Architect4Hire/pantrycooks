namespace PantryCooks.Ai.Domain.Gateways;

/// <summary>What the gateway needs that is deployment configuration rather than per-request.</summary>
/// <remarks>
/// The resilience thresholds are deliberately absent: timeout, backoff and breaker windows belong to the named
/// pipeline the host builds, and having them in two places would mean two answers.
/// </remarks>
public sealed class AiGatewayOptions
{
    public const string SectionName = "Ai:Gateway";

    /// <summary>The name of the resilience pipeline provider calls run inside.</summary>
    public string ResiliencePipelineKey { get; set; } = AiResilience.PipelineKey;

    /// <summary>Recorded on every attempt, for provenance.</summary>
    public string ProviderName { get; set; } = "unknown";

    /// <summary>The model recorded when the provider's response does not name one itself.</summary>
    /// <remarks>
    /// A fallback, not the source of truth. The response's own model id is preferred, because a deployment can be
    /// repointed at a different model without this configuration changing.
    /// </remarks>
    public string ModelName { get; set; } = "unknown";

    public string? ModelDeployment { get; set; }

    /// <summary>How many times a schema failure may be met with a corrective re-ask. One, and one is the intent.</summary>
    /// <remarks>
    /// Higher numbers spend a cook's allowance converging on an answer a model has already shown it will not produce.
    /// Zero turns the correction off entirely, which is a legitimate setting for a cost-sensitive deployment. The
    /// allowance's <c>EstimatedCallsPerRun</c> must be at least this plus one, and startup refuses a host where it is
    /// not.
    /// </remarks>
    public int MaxSchemaCorrections { get; set; } = 1;

    /// <summary>
    /// The most output tokens one call may produce, for a kind with no entry in <see cref="MaxOutputTokensByKind"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Every call has an output ceiling</b> (<c>.claude/rules/ai.md</c>, "Metering"). It bounds what one call can
    /// spend on output; input is not covered, and a correction re-sends the prompt, so the hold is a sized reservation
    /// rather than a guarantee of the charge. On a reasoning model the ceiling covers hidden reasoning as well as the
    /// answer.
    /// </para>
    /// <para>
    /// Deployment configuration, never a request field: nothing a cook sends can raise it. An answer the provider cuts
    /// off here is <c>ai.output.truncated</c>, not a success.
    /// </para>
    /// </remarks>
    public int MaxOutputTokens { get; set; } = 4_000;

    /// <summary>A capability's own ceiling where the default does not fit it, keyed by kind.</summary>
    /// <remarks>
    /// Empty today, because RP.3.3 builds no capability. A capability that writes more per call than the default
    /// allows — a long summary, a whole adapted method — adds its figure here in the change that adds the capability.
    /// </remarks>
    public Dictionary<string, int> MaxOutputTokensByKind { get; } = new(StringComparer.Ordinal);

    /// <summary>The ceiling a call for <paramref name="kind"/> is sent with.</summary>
    public int MaxOutputTokensFor(string kind) =>
        MaxOutputTokensByKind.TryGetValue(kind, out var ceiling) ? ceiling : MaxOutputTokens;
}

/// <summary>The name of the resilience pipeline the gateway's provider calls run inside.</summary>
/// <remarks>
/// Declared in the domain and built by the host, so neither side hard-codes the other's string. Its thresholds —
/// a per-attempt timeout, jittered backoff, a circuit breaker — are the host's to set.
/// </remarks>
public static class AiResilience
{
    public const string PipelineKey = "pantrycooks-ai-provider";
}
