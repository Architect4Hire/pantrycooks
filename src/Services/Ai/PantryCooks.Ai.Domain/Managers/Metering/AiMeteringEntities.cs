using PantryCooks.BuildingBlocks.Persistence;

namespace PantryCooks.Ai.Domain.Managers.Metering;

/// <summary>The lengths the AI service's columns are bounded by.</summary>
public static class AiLengths
{
    /// <summary>A task kind, a status, a provider name, a failure category: a value from a published list.</summary>
    public const int Code = 60;

    /// <summary>A model name or a deployment name, as a provider reports it.</summary>
    public const int ModelName = 120;

    /// <summary>A prompt template's id.</summary>
    public const int TemplateId = 120;

    /// <summary><c>major.minor.patch</c>.</summary>
    public const int TemplateVersion = 20;

    /// <summary><c>sha256:</c> and 64 hex characters.</summary>
    public const int Checksum = 71;

    /// <summary>An IANA zone identifier.</summary>
    public const int TimeZoneId = 60;

    /// <summary>A sanitized failure summary. Never a provider payload, a prompt or a transcript.</summary>
    public const int Summary = 400;

    /// <summary>A stable <c>ai.*</c> reason code.</summary>
    public const int ReasonCode = 80;
}

/// <summary>
/// One account's own allowance settings, where they differ from the deployment's
/// (<see cref="AiQuotaOptions"/>).
/// </summary>
/// <remarks>
/// <para>
/// A row exists only for an account somebody has set something for; everything else reads the configured default. That
/// is why <see cref="Allowance"/> is nullable: domain code has nothing to fall back from, so the number comes from
/// configuration and this row is an override rather than a copy of it.
/// </para>
/// <para>
/// Premium (ED-07) raises an allowance by writing here, from Commerce's <c>EntitlementChanged</c> projection, when
/// that prompt arrives. It never removes the hold (<c>.claude/rules/ai.md</c>, "Metering").
/// </para>
/// </remarks>
internal sealed class AiAllowance : IAccountOwned
{
    public Guid AccountId { get; set; }

    /// <summary>The allowance per period, or null to take the deployment's.</summary>
    public decimal? Allowance { get; set; }

    /// <summary>The unit new periods are denominated in, or null to take the deployment's.</summary>
    public AiQuotaUnit? Unit { get; set; }

    public AiQuotaPeriodLength? PeriodLength { get; set; }

    public int? PeriodAnchor { get; set; }

    public string? TimeZoneId { get; set; }

    /// <summary>
    /// Whether AI is switched off for this account entirely.
    /// </summary>
    /// <remarks>
    /// Distinct from a spent allowance: a refusal says what is exhausted and when it resets, and a suspension has no
    /// reset time to offer. One flag could not produce both answers, which is why
    /// <see cref="AiAdmissionOutcome.Suspended"/> is its own outcome.
    /// </remarks>
    public bool IsSuspended { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public int Version { get; set; }
}

/// <summary>
/// One account's allowance for one period: what it was given, what is held against it, and what has been spent.
/// </summary>
/// <remarks>
/// <para>
/// The allowance and the unit are <b>copied onto the period when it opens</b> and never read from the account's row
/// again. A period's totals were accumulated against the figure that was in force, and re-reading a changed figure
/// would silently re-price a period that is already half spent.
/// </para>
/// <para>
/// <see cref="Version"/> is a concurrency token because two runs reserving for one account must not both read the same
/// remaining balance and both be admitted. The loser re-reads and tries again, up to
/// <see cref="AiQuotaPolicy.ContendedWriteAttempts"/> times. A single atomic decrement would avoid the retry, and is
/// not available: a bulk update bypasses every save interceptor this schema depends on.
/// </para>
/// </remarks>
internal sealed class AiAllowancePeriod : IAccountOwned
{
    public Guid Id { get; set; }

    public Guid AccountId { get; set; }

    public DateTimeOffset StartsAt { get; set; }

    public DateTimeOffset EndsAt { get; set; }

    /// <summary>What this period was given, frozen when it opened.</summary>
    public decimal Allowance { get; set; }

    /// <summary>The unit this period's figures are in, frozen when it opened.</summary>
    public AiQuotaUnit Unit { get; set; }

    /// <summary>What outstanding holds have reserved and not yet settled.</summary>
    public decimal Held { get; set; }

    /// <summary>What settled calls have actually cost.</summary>
    public decimal Spent { get; set; }

    public DateTimeOffset OpenedAt { get; set; }

    public int Version { get; set; }

    /// <summary>What is left to admit against: the allowance less what is spent and what is held.</summary>
    public decimal Remaining => Allowance - Spent - Held;
}

/// <summary>
/// One run's reservation against a period: taken before a provider is called, settled at what the calls actually cost.
/// </summary>
/// <remarks>
/// <para>
/// <b>This row is what "no provider call without a metered hold" means</b> (<c>.claude/rules/ai.md</c>). The gateway
/// is not reachable without one: a task is admitted, which writes this, and only then may a call be made. A hold whose
/// run died is released by the sweep, so a crash costs an account nothing.
/// </para>
/// <para>
/// One task has at most one hold — <see cref="TaskId"/> is unique — so a replayed admission finds the hold it already
/// took rather than taking a second. That is what makes admission idempotent in the database and not only in the code
/// above it.
/// </para>
/// </remarks>
internal sealed class AiHold : IAccountOwned
{
    public Guid Id { get; set; }

    public Guid AccountId { get; set; }

    /// <summary>The task this hold was taken for. One hold per task.</summary>
    public Guid TaskId { get; set; }

    public Guid PeriodId { get; set; }

    /// <summary>What was reserved: the per-call estimate times the calls the run may make.</summary>
    public decimal Estimate { get; set; }

    public AiHoldStatus Status { get; set; }

    public DateTimeOffset TakenAt { get; set; }

    /// <summary>When the run's lease lapses, so the sweep knows a hold is stale without asking the worker.</summary>
    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }

    /// <summary>What the calls actually cost, once settled. Null while held.</summary>
    public decimal? Settled { get; set; }

    public int Version { get; set; }
}

/// <summary>
/// One provider attempt: what it cost, how long it took, and which exact prompt body produced it.
/// </summary>
/// <remarks>
/// <para>
/// <b>No content, by construction.</b> There is no column here for a prompt, a rendered envelope or a model response —
/// <c>.claude/rules/ai.md</c> forbids logging those by default, and a table with nowhere to put them cannot accumulate
/// them. <see cref="FailureSummary"/> is a short sanitized reason, never a payload.
/// </para>
/// <para>
/// One row per call, not one per run: a retried transport failure and a corrected schema failure are separate rows, and
/// an attempt with <see cref="WasSchemaCorrection"/> set came from the template <em>plus</em> a message naming what was
/// wrong with the first reply, which provenance must not misreport as the template alone.
/// </para>
/// </remarks>
internal sealed class AiCallRecord : IAccountOwned
{
    public Guid Id { get; set; }

    public Guid AccountId { get; set; }

    public Guid TaskId { get; set; }

    public int AttemptNumber { get; set; }

    public required string ProviderName { get; set; }

    public required string ModelName { get; set; }

    public string? ModelDeployment { get; set; }

    public required string PromptTemplateId { get; set; }

    public required string PromptTemplateVersion { get; set; }

    /// <summary>The <c>sha256:</c> of the exact body rendered, so an answer stays explainable after a template moves.</summary>
    public required string PromptBodyChecksum { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset CompletedAt { get; set; }

    public int LatencyMilliseconds { get; set; }

    /// <summary>Null when the provider did not report usage, which is not the same as zero.</summary>
    public int? InputTokens { get; set; }

    /// <inheritdoc cref="InputTokens"/>
    public int? OutputTokens { get; set; }

    /// <summary>What this attempt is charged against the allowance, in the period's unit.</summary>
    public decimal Charged { get; set; }

    /// <summary>Whether the charge came from reported usage or fell back to the configured estimate.</summary>
    public bool ChargedFromEstimate { get; set; }

    public bool SafetyBlocked { get; set; }

    /// <summary>Null when the attempt succeeded.</summary>
    public Output.AiFailureCategory? FailureCategory { get; set; }

    /// <summary>A short sanitized reason. Never a provider payload or a transcript.</summary>
    public string? FailureSummary { get; set; }

    public Guid CorrelationId { get; set; }

    /// <summary>Whether this attempt was a correction of the previous one rather than a fresh ask.</summary>
    public bool WasSchemaCorrection { get; set; }
}
