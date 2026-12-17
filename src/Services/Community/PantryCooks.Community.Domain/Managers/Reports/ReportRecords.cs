namespace PantryCooks.Community.Domain.Managers.Reports;

/// <summary>
/// One report to write, after Business has checked it (CM-13, RP.3.10).
/// </summary>
/// <param name="ReporterAccountId">The session's account. Never a request field.</param>
/// <param name="SubjectKind">One of <see cref="ReportSubjectKinds"/>.</param>
/// <param name="SubjectId">Community's id for a review or a check-in; null when a handle names the subject.</param>
/// <param name="Handle">The cook's handle, folded; null for anything else.</param>
/// <param name="Category">One of <see cref="ReportCategories"/>.</param>
/// <param name="Note">What the reporter added, trimmed, or null.</param>
internal sealed record ReportWrite(
    Guid ReporterAccountId,
    string SubjectKind,
    Guid? SubjectId,
    string? Handle,
    string Category,
    string? Note);

/// <summary>What a report write did.</summary>
internal enum ReportWriteOutcome
{
    /// <summary>It was written, and the thing it is about is in front of a moderator again if anything is public.</summary>
    Written,

    /// <summary>
    /// There is no such thing. The same answer for one that never existed and one nobody may read: a report must
    /// never tell a member which (<c>.claude/rules/api-contract.md</c>, "Shapes").
    /// </summary>
    SubjectNotFound,

    /// <summary>It is this account's own. Nothing was written: a member edits or deletes their own content.</summary>
    Own,

    /// <summary>The account has reported as many things today as this deployment takes. Nothing was written.</summary>
    TooManyReports,
}

/// <summary>What one report write changed.</summary>
/// <param name="Outcome">What it did.</param>
/// <param name="Report">The row as it now stands, where one was written.</param>
internal sealed record ReportWriteResult(ReportWriteOutcome Outcome, ContentReport? Report = null);

/// <summary>What a block write did.</summary>
internal enum BlockWriteOutcome
{
    /// <summary>It was written, or was already there, which is the same state.</summary>
    Written,

    /// <summary>
    /// There is no cook with that handle. The same answer for a handle nobody has taken, one whose profile a
    /// moderator has not read, one that was refused and one whose account is gone (PC-348's rule).
    /// </summary>
    CookNotFound,

    /// <summary>It is the caller's own handle. Nothing was written.</summary>
    Own,

    /// <summary>The account has blocked as many cooks as this deployment holds. Nothing was written.</summary>
    TooManyBlocks,
}

/// <summary>
/// The thing a report is about, as the data layer resolved it (CM-13, RP.3.10): what the queue item the report puts
/// back in front of a moderator is keyed on.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ItemVersion"/> is the reading the <b>public</b> can see, and the reading waiting for a moderator where
/// none is public yet. A report is about what is on screen, and where nothing is on screen yet it is about what a
/// moderator is going to read — either way it is the item they will decide, and either way the report is on it when
/// they do.
/// </para>
/// <para>
/// It is null only where the thing has no reading in the queue at all: a rating that is stars and no words, or a
/// check-in with neither a note nor a photograph. The report is still recorded, and no item moves, because there is
/// nothing for a moderator to take down.
/// </para>
/// </remarks>
/// <param name="SubjectId">Community's id for the review, the check-in or the profile.</param>
/// <param name="AuthorAccountId">Whose it is, so nobody reports their own content.</param>
/// <param name="ItemVersion">The reading a moderator will decide about, or null where there is none.</param>
internal sealed record ReportSubject(Guid SubjectId, Guid? AuthorAccountId, int? ItemVersion);

/// <summary>
/// What a report did to the queue item of the thing it is about (CM-13, RP.3.10).
/// </summary>
internal enum ReportRequeue
{
    /// <summary>
    /// There is no item for that reading. Nothing of the thing is public and nothing is waiting — a rating that is
    /// stars and no words, or a check-in with neither a note nor a photograph. The report is recorded all the same.
    /// </summary>
    NoItem,

    /// <summary>
    /// The item was counted and left where it is: it is already waiting for a moderator, or it was refused or sent
    /// back, in which case nothing of it is public and there is nothing to take down. A decided item is never
    /// reopened by a report about content nobody can read.
    /// </summary>
    Counted,

    /// <summary>
    /// It had been passed and is waiting again, with every decision ever taken on it kept (PC-256's rule). A
    /// refusal now takes down the reading it was passed in.
    /// </summary>
    Requeued,
}

/// <summary>
/// One blocked cook as a repository reads it (CM-13, RP.3.10): the handle, the name a moderator passed, when the
/// block was written, and Community's own id for the profile, which is what a page's cursor ends on.
/// </summary>
/// <remarks>
/// The cursor's id is the <b>profile's</b> and never the blocked account's: a cursor is opaque to a reader but it is
/// still characters in their hands, and an account id has no business travelling in one
/// (<c>.claude/rules/api-contract.md</c>, "Shapes").
/// </remarks>
/// <param name="ProfileId">Community's id for the blocked cook's profile.</param>
/// <param name="Handle">The handle the block was written against.</param>
/// <param name="DisplayName">The name a moderator passed, or null where there is none to show.</param>
/// <param name="BlockedAt">When it was blocked.</param>
internal sealed record BlockedCookRecord(
    Guid ProfileId, string Handle, string? DisplayName, DateTimeOffset BlockedAt);
