namespace PantryCooks.Ai.Domain.Managers.Metering;

/// <summary>
/// The deployment's allowance settings (RP.3.3): what an account gets each period, what a run of each capability is
/// estimated at, and how reported tokens become the unit a period is denominated in.
/// </summary>
/// <remarks>
/// <para>
/// <b>Rates are configuration, and there is no price literal in code</b> (<c>.claude/rules/ai.md</c>, "Metering").
/// An account's own row may override the allowance; the number here is what an account with no row of its own gets,
/// and it stops being a default the moment a period opens and freezes it onto that period.
/// </para>
/// <para>
/// Every number here is read by domain code, never by a model. A model never takes part in an admission decision and
/// never sees a balance.
/// </para>
/// </remarks>
public sealed class AiQuotaOptions
{
    public const string SectionName = "Ai:Quota";

    /// <summary>The allowance per period for an account with no row of its own.</summary>
    public decimal DefaultAllowance { get; set; } = 1_000m;

    /// <inheritdoc cref="DefaultAllowance"/>
    public AiQuotaUnit DefaultUnit { get; set; } = AiQuotaUnit.Credits;

    /// <summary>How long a period runs. Monthly, so a cook's allowance reads as a month's worth.</summary>
    public AiQuotaPeriodLength DefaultPeriodLength { get; set; } = AiQuotaPeriodLength.Monthly;

    /// <summary>
    /// Which day a default period starts on: unused for daily, a <see cref="DayOfWeek"/> for weekly, a day of the
    /// month up to <see cref="AiQuotaPolicy.MonthlyAnchorMax"/> for monthly.
    /// </summary>
    public int DefaultPeriodAnchor { get; set; } = 1;

    /// <summary>
    /// The zone a default period's boundaries are computed in.
    /// </summary>
    /// <remarks>
    /// An IANA identifier, validated before a period is opened with it. It is the platform's calendar, not the
    /// server's: a household's own zone matters for a meal plan's days (<c>.claude/rules/api-contract.md</c>), and an
    /// allowance period is not a plan.
    /// </remarks>
    public string DefaultTimeZoneId { get; set; } = "Etc/UTC";

    /// <summary>
    /// What one provider call of a given capability is estimated at, in <see cref="AiQuotaUnit.Credits"/>, keyed by
    /// the kind from <c>AiTaskKinds</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A configured number, never a learned one.</b> A trailing average of an account's own history would make two
    /// identical requests answerable differently, would make admission depend on unrelated past traffic, and would
    /// make a race between two workers irreproducible. This is auditable and the same for everyone.
    /// </para>
    /// <para>
    /// Empty today, because RP.3.3 builds no capability. A kind absent from here is estimated at
    /// <see cref="DefaultTaskEstimate"/>, and the first capability adds its own figure beside its handler.
    /// </para>
    /// </remarks>
    public Dictionary<string, decimal> TaskEstimates { get; } = new(StringComparer.Ordinal);

    /// <summary>What a capability not listed in <see cref="TaskEstimates"/> is estimated at, per provider call.</summary>
    /// <remarks>
    /// Must be above zero. A zero default would make an unpriced capability unmetered, which is the one thing "no
    /// provider call without a metered hold" cannot allow: an unknown cost is not a free one, so admission reserves
    /// this rather than nothing.
    /// </remarks>
    public decimal DefaultTaskEstimate { get; set; } = 10m;

    /// <summary>How many provider calls one admitted run is estimated to be permitted.</summary>
    /// <remarks>
    /// <para>
    /// A run may legitimately call a provider more than once — a corrective re-ask after a schema failure is the
    /// ordinary case — so the hold taken at admission is this many times the per-call estimate. Admitting for one call
    /// while permitting several is admitting past the allowance by construction.
    /// </para>
    /// <para>
    /// It must be at least <c>Ai:Gateway:MaxSchemaCorrections</c> plus one, and
    /// <c>AiQuotaOptionsValidator</c> refuses a host where it is not: a smaller value under-reserves every corrected
    /// run, which settlement would record honestly and admission would already have let through.
    /// </para>
    /// </remarks>
    public int EstimatedCallsPerRun { get; set; } = 2;

    /// <summary>Credits per million reported tokens, by model name.</summary>
    /// <remarks>
    /// The weighting that makes a credit mean the same thing whichever model served a request — output tokens cost
    /// several times input tokens, and one model costs an order of magnitude more than another, neither of which a
    /// cook chooses or sees. A model absent from here cannot be converted, and settlement charges the estimate rather
    /// than nothing.
    /// </remarks>
    public Dictionary<string, AiQuotaModelRate> ModelRates { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How many tokens one credit represents, for a period denominated in <see cref="AiQuotaUnit.Tokens"/>.</summary>
    /// <remarks>
    /// The bridge that keeps the declared-but-unused token unit coherent: the estimates above are written in credits,
    /// and a token-denominated period needs them in tokens. Reported usage needs no bridge there — it is already
    /// tokens.
    /// </remarks>
    public decimal TokensPerCredit { get; set; } = 1_000m;

    /// <summary>
    /// The share of a period's allowance at or below which it counts as nearly spent, which the server says and a page
    /// renders.
    /// </summary>
    /// <remarks>
    /// <b>The one place this line is drawn.</b> The allowance read answers <c>isNearlySpent</c>, so a surface never
    /// works it out and two surfaces cannot disagree. A product decision, not a limit: nothing is refused at it. A
    /// fifth is the point at which telling somebody is still useful rather than merely alarming.
    /// </remarks>
    public decimal NearlySpentFraction { get; set; } = 0.2m;

    /// <summary>The credits one call of <paramref name="kind"/> is estimated at.</summary>
    public decimal EstimateFor(string kind) =>
        TaskEstimates.TryGetValue(kind, out var estimate) ? estimate : DefaultTaskEstimate;

    /// <summary>The whole hold one admitted run of <paramref name="kind"/> takes: the per-call estimate times the calls it may make.</summary>
    public decimal HoldFor(string kind) => EstimateFor(kind) * EstimatedCallsPerRun;
}

/// <param name="CreditsPerMillionInputTokens">Credits charged per million reported input tokens.</param>
/// <param name="CreditsPerMillionOutputTokens">Credits charged per million reported output tokens.</param>
public sealed record AiQuotaModelRate(
    decimal CreditsPerMillionInputTokens,
    decimal CreditsPerMillionOutputTokens);
