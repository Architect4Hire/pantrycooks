using Microsoft.EntityFrameworkCore;
using PantryCooks.Community.Domain.Managers.Reports;

namespace PantryCooks.Community.Domain.Data;

/// <summary>
/// The reports' EF Core queries and writes, and nothing else (<c>.claude/rules/backend.md</c>, CM-13, RP.3.10).
/// </summary>
/// <remarks>
/// It also resolves what a report is about, which reads the reviews', the check-ins' and the profiles' own tables.
/// All three are in the <c>community</c> schema and all three belong to this service, so this is a read of its own
/// store, as <c>ProfileRepository</c> reads the reviews and the gallery for a profile's sections.
/// </remarks>
internal interface IReportRepository
{
    /// <summary>This account's report of one thing, tracked for a write, or null when it has not reported it.</summary>
    Task<ContentReport?> FindForWriteAsync(
        Guid reporterAccountId, string subjectKind, Guid subjectId, CancellationToken cancellationToken);

    /// <summary>Adds a report this account had not sent, in the caller's transaction.</summary>
    void Add(ContentReport report);

    /// <summary>
    /// How many <b>different</b> things this account has reported since <paramref name="since"/>, which the daily
    /// allowance is counted from (PC-307's rule): reporting the same thing again replaces a row and costs nothing.
    /// </summary>
    Task<int> ReportsSentSinceAsync(
        Guid reporterAccountId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>
    /// One page of what this account has reported, newest first; one more than asked for, so the next cursor is
    /// written only when there really is a next page.
    /// </summary>
    Task<List<ContentReport>> PageForReporterAsync(
        Guid reporterAccountId, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken);

    /// <summary>Every report about one thing, newest first: what the moderators' detail read draws.</summary>
    Task<List<ContentReport>> ForSubjectAsync(
        string subjectKind, Guid subjectId, int take, CancellationToken cancellationToken);

    /// <summary>
    /// The review a report names, or null when there is no such review. <c>ItemVersion</c> is the reading of its
    /// words the public can read, and the one waiting where none is public.
    /// </summary>
    Task<ReportSubject?> FindReviewAsync(Guid reviewId, CancellationToken cancellationToken);

    /// <summary>The check-in a report names, or null; <c>ItemVersion</c> likewise.</summary>
    Task<ReportSubject?> FindMadeItAsync(Guid madeItId, CancellationToken cancellationToken);

    /// <summary>
    /// The cook a report names by handle, or null when no profile holds it.
    /// </summary>
    /// <remarks>
    /// <b>Any profile with that handle</b>, whatever a moderator has decided about its page (PC-361): public,
    /// private, waiting and refused all answer alike, and only a handle nobody has taken is not found. Resolving a
    /// passed profile alone would have made the report button a way to learn that the cook at this handle has a page
    /// a moderator approved — the thing the public read's 404 withholds for a private profile and PC-348's rule
    /// withholds for a refused one.
    /// </remarks>
    Task<ReportSubject?> FindCookAsync(string handle, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes every report this account sent (<c>AccountErasure.Delete</c>). Answers how many rows went.
    /// </summary>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class ReportRepository(CommunityDbContext context) : IReportRepository
{
    public Task<ContentReport?> FindForWriteAsync(
        Guid reporterAccountId, string subjectKind, Guid subjectId, CancellationToken cancellationToken) =>
        context.ContentReports.SingleOrDefaultAsync(
            report => report.ReporterAccountId == reporterAccountId
                && report.SubjectKind == subjectKind
                && report.SubjectId == subjectId,
            cancellationToken);

    public void Add(ContentReport report) => context.ContentReports.Add(report);

    public Task<int> ReportsSentSinceAsync(
        Guid reporterAccountId, DateTimeOffset since, CancellationToken cancellationToken) =>
        context.ContentReports.AsNoTracking().CountAsync(
            report => report.ReporterAccountId == reporterAccountId && report.ReportedAt >= since,
            cancellationToken);

    public Task<List<ContentReport>> PageForReporterAsync(
        Guid reporterAccountId, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken)
    {
        var rows = context.ContentReports.AsNoTracking()
            .Where(report => report.ReporterAccountId == reporterAccountId);

        if (after is { } cursor)
        {
            rows = rows.Where(report =>
                report.ReportedAt < cursor.At
                || (report.ReportedAt == cursor.At && report.Id.CompareTo(cursor.Id) > 0));
        }

        return rows
            .OrderByDescending(report => report.ReportedAt)
            .ThenBy(report => report.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public Task<List<ContentReport>> ForSubjectAsync(
        string subjectKind, Guid subjectId, int take, CancellationToken cancellationToken) =>
        context.ContentReports.AsNoTracking()
            .Where(report => report.SubjectKind == subjectKind && report.SubjectId == subjectId)
            .OrderByDescending(report => report.ReportedAt)
            .ThenBy(report => report.Id)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<ReportSubject?> FindReviewAsync(Guid reviewId, CancellationToken cancellationToken)
    {
        var found = await context.RecipeReviews.AsNoTracking()
            .Where(review => review.Id == reviewId)
            .Select(review => new
            {
                review.Id,
                review.AuthorAccountId,
                review.BodyVersion,
                review.PublishedBodyVersion,
                HasBody = review.Body != null,
            })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        // A rating with no words has never been in the queue and has nothing on any screen to take down: it is
        // reported without an item, which is recorded and moves nothing.
        return found is null
            ? null
            : new ReportSubject(
                found.Id,
                found.AuthorAccountId,
                found.PublishedBodyVersion ?? (found.HasBody ? found.BodyVersion : null));
    }

    public async Task<ReportSubject?> FindMadeItAsync(Guid madeItId, CancellationToken cancellationToken)
    {
        var found = await context.RecipeMadeIts.AsNoTracking()
            .Where(madeIt => madeIt.Id == madeItId)
            .Select(madeIt => new
            {
                madeIt.Id,
                madeIt.AuthorAccountId,
                madeIt.ContentVersion,
                madeIt.PublishedContentVersion,
                HasContent = madeIt.Note != null || madeIt.Photos.Any(),
            })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return found is null
            ? null
            : new ReportSubject(
                found.Id,
                found.AuthorAccountId,
                found.PublishedContentVersion ?? (found.HasContent ? found.ContentVersion : null));
    }

    public async Task<ReportSubject?> FindCookAsync(string handle, CancellationToken cancellationToken)
    {
        var found = await context.Profiles.AsNoTracking()
            .Where(profile => profile.Handle == handle)
            .Select(profile => new
            {
                profile.Id,
                profile.AccountId,
                profile.ContentVersion,
                profile.PublishedContentVersion,
            })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        // The reading a moderator will decide about: the one the public can read, or the one waiting where none is
        // public — as a review's and a check-in's are read.
        return found is null
            ? null
            : new ReportSubject(
                found.Id, found.AccountId, found.PublishedContentVersion ?? found.ContentVersion);
    }

    public Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        // Deleted, as every record of an account's having sent something is (ProfileEdits, PC-308's rule): a report
        // is an act of the member's rather than content. What outlives it is what moderation decided — the item's
        // decisions and the admin audit log — and the item's own count, which is a fact about the thing.
        context.ContentReports
            .Where(report => report.ReporterAccountId == accountId)
            .ExecuteDeleteAsync(cancellationToken);
}
