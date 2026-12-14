namespace PantryCooks.Ai.Domain.Managers.Metering;

/// <summary>
/// What one account's AI allowance looks like now (<c>GET /api/v1/me/ai/allowance</c>).
/// </summary>
/// <remarks>
/// <para>
/// The caller's own figures and nobody else's (<c>.claude/rules/api-contract.md</c>: a public response never carries
/// another account's data). It says nothing about what the platform has spent, what the deployment's default is, or
/// what any other account has left.
/// </para>
/// <para>
/// <see cref="IsNearlySpent"/> is the server's answer, not a figure a page divides for itself: the line is drawn once,
/// in <c>Ai:Quota:NearlySpentFraction</c>, so two surfaces cannot disagree about when to warn somebody. The browser
/// does no domain arithmetic (<c>.claude/rules/frontend.md</c>).
/// </para>
/// </remarks>
/// <param name="Unit">What the figures are in — <c>credits</c> or <c>tokens</c>.</param>
/// <param name="Allowance">What this period was given.</param>
/// <param name="Spent">What settled calls have cost.</param>
/// <param name="Held">What runs in flight have reserved and not yet settled.</param>
/// <param name="Remaining">What is left to admit against: the allowance less what is spent and what is held.</param>
/// <param name="PeriodStartsAt">When this period opened.</param>
/// <param name="ResetsAt">When it closes and a fresh allowance opens.</param>
/// <param name="IsNearlySpent">Whether the server considers it nearly spent.</param>
/// <param name="IsSuspended">Whether AI is switched off for this account entirely.</param>
public sealed record AiAllowanceServiceModel(
    string Unit,
    decimal Allowance,
    decimal Spent,
    decimal Held,
    decimal Remaining,
    DateTimeOffset PeriodStartsAt,
    DateTimeOffset ResetsAt,
    bool IsNearlySpent,
    bool IsSuspended);

/// <summary>Whether a run may call a provider, and what it reserved.</summary>
/// <param name="Outcome">Admitted, or why not.</param>
/// <param name="HoldId">The hold taken, when it was admitted.</param>
/// <param name="Unit">
/// The unit the hold was taken in, frozen from the period. Carried so settlement charges in the unit the run reserved
/// in rather than re-reading a figure that may have moved.
/// </param>
/// <param name="Estimate">What the hold reserved.</param>
/// <param name="Remaining">What is left in the period after the hold.</param>
/// <param name="ResetsAt">When the period closes, which a refusal says so a cook knows when to come back.</param>
public sealed record AiAdmission(
    AiAdmissionOutcome Outcome,
    Guid? HoldId,
    AiQuotaUnit Unit,
    decimal Estimate,
    decimal Remaining,
    DateTimeOffset? ResetsAt)
{
    public bool Admitted => Outcome is AiAdmissionOutcome.Admitted;

    /// <summary>The stable error code a refusal carries, or null when it was admitted.</summary>
    public string? ErrorCode => Outcome switch
    {
        AiAdmissionOutcome.Admitted => null,
        AiAdmissionOutcome.AllowanceSpent => AiErrorCodes.AllowanceExhausted,
        AiAdmissionOutcome.Suspended => AiErrorCodes.AllowanceSuspended,
        AiAdmissionOutcome.Contended => AiErrorCodes.AllowanceConflict,
        _ => AiErrorCodes.AllowanceConflict,
    };
}

/// <summary>What one provider attempt is charged, and whether the figure came from reported usage or an estimate.</summary>
/// <param name="Charged">The amount, in the period's unit.</param>
/// <param name="FromEstimate">
/// True when the provider reported no usable usage, or the model has no configured rate, so the configured per-call
/// estimate was charged instead. An unknown cost is never charged as nothing.
/// </param>
public sealed record AiCallCharge(decimal Charged, bool FromEstimate);

/// <summary>
/// Turns what a provider reported into what a period is charged, using configuration and nothing else.
/// </summary>
/// <remarks>
/// Deterministic domain code, as every figure a cook is shown must be (<c>.claude/rules/ai.md</c>: pricing and totals
/// are code's, never a model's). A model never sees a balance and never takes part in this.
/// </remarks>
public static class AiCallCharges
{
    private const decimal TokensPerMillion = 1_000_000m;

    /// <summary>What one attempt costs the period.</summary>
    /// <param name="options">The deployment's rates.</param>
    /// <param name="unit">The unit the period is denominated in, frozen when it opened.</param>
    /// <param name="kind">The task kind, whose per-call estimate is the fallback.</param>
    /// <param name="modelName">The model that answered, as the provider reported it.</param>
    /// <param name="inputTokens">Reported input tokens, or null when the provider said none.</param>
    /// <param name="outputTokens">Reported output tokens, or null when the provider said none.</param>
    /// <param name="reachedProvider">
    /// Whether the request actually left. False only where nothing was sent — an open circuit shedding the call, a
    /// host with no model configured — and then it costs nothing (PC-278). Most failures <em>did</em> reach a
    /// provider: a timeout waited for an answer, a rate limit and a safety block came back, a malformed reply is a
    /// reply, and all of those are charged.
    /// </param>
    public static AiCallCharge For(
        AiQuotaOptions options,
        AiQuotaUnit unit,
        string kind,
        string? modelName,
        int? inputTokens,
        int? outputTokens,
        bool reachedProvider = true)
    {
        ArgumentNullException.ThrowIfNull(options);

        // Nothing was sent, so there is nothing to pay for. Checked before the estimate, because the estimate is what
        // an unmeasured call falls back to and a call that never happened is not an unmeasured one.
        if (!reachedProvider)
        {
            return new AiCallCharge(0m, FromEstimate: false);
        }

        var estimate = Estimate(options, unit, kind);

        // No usage reported means no measurement, which is not the same as nothing spent: a call was made and a
        // provider will bill for it. The estimate is charged rather than zero.
        if (inputTokens is null && outputTokens is null)
        {
            return new AiCallCharge(estimate, FromEstimate: true);
        }

        var input = inputTokens ?? 0;
        var output = outputTokens ?? 0;

        if (unit is AiQuotaUnit.Tokens)
        {
            // Already the unit: no rate table to miss, and no weighting to apply.
            return new AiCallCharge(input + output, FromEstimate: false);
        }

        if (modelName is null || !options.ModelRates.TryGetValue(modelName, out var rate))
        {
            // A deployment repointed at a model nobody rated. The call still ran, so it is charged the estimate —
            // visibly incomplete rather than quietly free.
            return new AiCallCharge(estimate, FromEstimate: true);
        }

        var credits = (input / TokensPerMillion * rate.CreditsPerMillionInputTokens)
            + (output / TokensPerMillion * rate.CreditsPerMillionOutputTokens);

        // Four places, matching the column. A short call costs a fraction of a credit, and rounding to whole credits
        // would record every one of them as nothing.
        return new AiCallCharge(Math.Round(credits, 4, MidpointRounding.AwayFromZero), FromEstimate: false);
    }

    /// <summary>The configured per-call estimate for <paramref name="kind"/>, in <paramref name="unit"/>.</summary>
    public static decimal Estimate(AiQuotaOptions options, AiQuotaUnit unit, string kind)
    {
        ArgumentNullException.ThrowIfNull(options);

        var credits = options.EstimateFor(kind);
        return unit is AiQuotaUnit.Tokens ? credits * options.TokensPerCredit : credits;
    }

    /// <summary>The whole hold one admitted run takes, in <paramref name="unit"/>.</summary>
    public static decimal Hold(AiQuotaOptions options, AiQuotaUnit unit, string kind)
    {
        ArgumentNullException.ThrowIfNull(options);

        return Estimate(options, unit, kind) * options.EstimatedCallsPerRun;
    }
}
