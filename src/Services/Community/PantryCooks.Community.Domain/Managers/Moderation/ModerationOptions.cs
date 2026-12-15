namespace PantryCooks.Community.Domain.Managers.Moderation;

/// <summary>
/// What a deployment decides about the moderation queue (AI-07, RP.3.4).
/// </summary>
/// <remarks>
/// Only the scoring, so far. The queue itself has nothing to configure: its page sizes are the Business's and its
/// states are the three decisions a moderator may take.
/// </remarks>
public sealed class CommunityModerationOptions
{
    public const string SectionName = "Community:Moderation";

    /// <summary>
    /// Whether a queued item is sent to the AI service to be scored.
    /// </summary>
    /// <remarks>
    /// On by default, and the AI service's own switches decide whether anything comes back: a host with
    /// <c>Foundry:Azure</c> off answers <c>ai.provider.not_configured</c>, which Community records as
    /// <c>unavailable</c> rather than as a clean score (<c>.claude/rules/aspire.md</c>). Turning it off here stops
    /// the command being written at all, which is what a deployment that wants no model in its moderation path sets.
    /// </remarks>
    public bool ScoringEnabled { get; set; } = true;

    /// <summary>
    /// The account whose AI allowance pays for scoring.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Not the author's.</b> Scoring is the platform policing a submission, so charging the cook who submitted it
    /// would make a cook's own allowance pay to be moderated — and an author who had spent their month adapting
    /// recipes would silently stop being scored, which is the one thing a moderation queue cannot have happen
    /// quietly. It is a reserved id that names no person: no account deletion ever carries it, so the AI service's
    /// record of this platform work outlives the authors it was about.
    /// </para>
    /// <para>
    /// An operator raises what scoring may spend by writing that account's <c>AiAllowance</c> row in the <c>ai</c>
    /// schema, which is the same override premium uses — the hold itself is never removed
    /// (<c>.claude/rules/ai.md</c>, "Metering").
    /// </para>
    /// <para>
    /// A deployment may point it somewhere else; what it may not be is empty, which
    /// <see cref="ModerationScoringAccount.Resolve"/> refuses.
    /// </para>
    /// </remarks>
    public Guid ScoringAccountId { get; set; } = ModerationScoringAccount.Default;
}

/// <summary>The reserved account platform moderation work is metered against.</summary>
internal static class ModerationScoringAccount
{
    /// <summary>
    /// The default, a fixed reserved id. Written out rather than generated, because two services have to agree on it
    /// and a value a host invented at startup would be a different account after every restart.
    /// </summary>
    public static readonly Guid Default = new("0191a1a7-0000-7000-8000-5c0de0000001");

    /// <summary>
    /// The account to meter against, or null when the configured one is empty — which is a misconfiguration, not a
    /// reason to charge somebody else.
    /// </summary>
    public static Guid? Resolve(CommunityModerationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return options.ScoringAccountId == Guid.Empty ? null : options.ScoringAccountId;
    }
}
