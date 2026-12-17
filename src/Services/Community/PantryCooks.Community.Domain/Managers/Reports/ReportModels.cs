namespace PantryCooks.Community.Domain.Managers.Reports;

/// <summary>
/// What a member sends to report something (<c>POST /api/v1/me/reports</c>, CM-13, RP.3.10).
/// </summary>
/// <remarks>
/// <para>
/// <b>Idempotent by shape.</b> One row per account per thing: sending it twice replaces what was said rather than
/// reporting it again, so a retry whose first answer was lost costs nothing and the figure a moderator reads stays
/// the number of <em>people</em> who objected (<c>.claude/rules/api-contract.md</c>, "Resource conventions").
/// </para>
/// <para>
/// <see cref="SubjectId"/> names a review or a check-in; <see cref="Handle"/> names a cook. Exactly one of the two
/// belongs with each kind, and sending the wrong one is refused rather than ignored.
/// </para>
/// </remarks>
/// <param name="Kind">One of <see cref="ReportSubjectKinds"/>: what sort of thing is being reported.</param>
/// <param name="SubjectId">Community's id for a review or a check-in; null when reporting a cook.</param>
/// <param name="Handle">The cook's handle; null for anything else.</param>
/// <param name="Category">One of <see cref="ReportCategories"/>.</param>
/// <param name="Note">What the reporter adds, required of <c>other</c> and optional otherwise.</param>
public sealed record WriteReportViewModel(
    string? Kind, Guid? SubjectId, string? Handle, string? Category, string? Note);

/// <summary>
/// One thing this account has reported (CM-13, RP.3.10), as its own list reads it.
/// </summary>
/// <remarks>
/// <b>Nothing of what moderation did.</b> No state, no decision and no reason: the answer to a report is the same
/// whatever the queue already holds, so a reporter cannot learn from it that something was refused, that it was
/// never public, or that somebody else had reported it first. What a member is owed is that their report was
/// received, which is what this says.
/// </remarks>
/// <param name="SubjectKind">One of <see cref="ReportSubjectKinds"/>.</param>
/// <param name="SubjectId">Community's id for the thing, as the account named it or as the handle resolved to.</param>
/// <param name="Category">What they said was wrong with it.</param>
/// <param name="Note">What they added, or null.</param>
/// <param name="ReportedAt">When they first reported it.</param>
public sealed record MyReportServiceModel(
    string SubjectKind, Guid SubjectId, string Category, string? Note, DateTimeOffset ReportedAt);

/// <summary>One page of what this account has reported, newest first.</summary>
/// <param name="Reports">The rows on this page.</param>
/// <param name="NextCursor">What to ask for the next page, or null on the last.</param>
public sealed record MyReportsPageServiceModel(
    IReadOnlyList<MyReportServiceModel> Reports, string? NextCursor);

/// <summary>
/// One cook this account has blocked (CM-13, RP.3.10): the handle it was blocked by and the name, where there is one
/// to show.
/// </summary>
/// <remarks>
/// <see cref="DisplayName"/> is the name a moderator passed, and it is here for a private profile as well as a
/// public one — a private profile shows nothing beyond the display name, and this is a list its own owner reads of
/// people they chose. It is null for an account whose profile was refused or deleted since, which leaves the block
/// standing: unblocking is the blocker's own act and never something that happens to them quietly.
/// </remarks>
/// <param name="Handle">The handle the block was written against.</param>
/// <param name="DisplayName">The name a moderator passed, or null where there is none to show.</param>
/// <param name="BlockedAt">When it was blocked.</param>
public sealed record BlockedCookServiceModel(string Handle, string? DisplayName, DateTimeOffset BlockedAt);

/// <summary>One page of the cooks this account has blocked, newest first.</summary>
/// <param name="Blocks">The rows on this page.</param>
/// <param name="NextCursor">What to ask for the next page, or null on the last.</param>
public sealed record MyBlocksPageServiceModel(
    IReadOnlyList<BlockedCookServiceModel> Blocks, string? NextCursor);

/// <summary>
/// One report as a moderator reads it (CM-13, RP.3.10): what a member said is wrong with the thing in front of them.
/// </summary>
/// <remarks>
/// Untrusted text, wherever it is read: a note is a stranger's words, on a moderator's screen and in a prompt alike
/// (<c>.claude/rules/ai.md</c>, "Grounding"). The reporter is named for the same reason the author and the deciding
/// moderator are — one account reporting everything is the thing a queue cannot see without it.
/// </remarks>
/// <param name="Category">One of <see cref="ReportCategories"/>.</param>
/// <param name="Note">What the reporter added, in full, or null.</param>
/// <param name="ReportedByAccountId">Who reported it.</param>
/// <param name="ReportedAt">When they first reported it.</param>
public sealed record ModerationReportServiceModel(
    string Category, string? Note, Guid ReportedByAccountId, DateTimeOffset ReportedAt);

/// <summary>What the reports' own module decides about a deployment (CM-13, RP.3.10).</summary>
public sealed class CommunityReportOptions
{
    public const string SectionName = "Community:Reports";

    /// <summary>
    /// How many things one account may report in a rolling day.
    /// </summary>
    /// <remarks>
    /// Counted from the account's own rows rather than a counter in memory a restart forgets, as every other
    /// allowance in this service is (PC-307's rule). Reporting the same thing again is a replace and costs nothing:
    /// what is bounded is how many <em>different</em> things one account can put in front of a moderator in a day,
    /// which is the shape report-brigading takes.
    /// </remarks>
    public int MaxReportsADay { get; set; } = 20;
}

/// <summary>What the blocks' own module decides about a deployment (CM-13, RP.3.10).</summary>
public sealed class CommunityBlockOptions
{
    public const string SectionName = "Community:Blocks";

    /// <summary>
    /// How many cooks one account may block altogether.
    /// </summary>
    /// <remarks>
    /// Not a daily rate but a ceiling: blocking is a lasting setting, and the reason to bound it is that every
    /// public read carries the set as a filter. A member who has reached it has a list to prune, which their own
    /// read answers.
    /// </remarks>
    public int MaxBlocks { get; set; } = 500;
}

/// <summary>How a report's rows become what its reporter and a moderator read (CM-13, RP.3.10).</summary>
internal static class ReportMapping
{
    /// <summary>
    /// One report as its own reporter reads it. Nothing of what moderation did: the answer to a report is the same
    /// whatever the queue holds, so it can never be read as an answer about somebody else's content.
    /// </summary>
    public static MyReportServiceModel ToMyModel(ContentReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        return new MyReportServiceModel(
            report.SubjectKind, report.SubjectId, report.Category, report.Note, report.ReportedAt);
    }

    /// <summary>One report as a moderator reads it, beside the thing itself.</summary>
    public static ModerationReportServiceModel ToModerationModel(ContentReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        return new ModerationReportServiceModel(
            report.Category, report.Note, report.ReporterAccountId, report.ReportedAt);
    }
}
