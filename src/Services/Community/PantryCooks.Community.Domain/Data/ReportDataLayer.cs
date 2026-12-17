using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Community.Domain.Managers.Reports;

namespace PantryCooks.Community.Domain.Data;

/// <summary>
/// The reports' complete persistence operations, and the transactions they belong in (CM-13, RP.3.10).
/// </summary>
/// <remarks>
/// <para>
/// A report writes two things at once: the row, and the queue item of the thing it is about, put back in front of a
/// moderator and counted. All of it or none of it — a report recorded without reopening the item would be a member
/// told "received" about something nobody will look at again, and an item reopened without the row would be a
/// moderator asked to judge something with no reason on it.
/// </para>
/// <para>
/// <b>No event and no audit row.</b> Nothing outside Community holds a report or the figure, so there is nothing to
/// publish (<c>.claude/rules/messaging.md</c>: events carry the facts consumers need, and nobody consumes this); and
/// the admin audit log is what <em>staff</em> did, every action naming the platform role it was taken in (PC-309), so
/// a member's own report records nothing in it. What moderation then does about it is audited where every decision
/// already is.
/// </para>
/// </remarks>
internal interface IReportDataLayer
{
    /// <summary>
    /// Records one member's report and reopens what it is about. Writes nothing unless the answer is
    /// <see cref="ReportWriteOutcome.Written"/>.
    /// </summary>
    Task<ReportWriteResult> WriteAsync(ReportWrite write, CancellationToken cancellationToken);

    /// <summary>One page of what this account has reported, newest first.</summary>
    Task<(IReadOnlyList<ContentReport> Reports, bool More)> ReadForReporterAsync(
        Guid reporterAccountId, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken);

    /// <summary>Every report about one thing, newest first: what a moderator reads beside it.</summary>
    Task<IReadOnlyList<ContentReport>> ForSubjectAsync(
        string subjectKind, Guid subjectId, CancellationToken cancellationToken);

    /// <summary>Community's part of an account's deletion for its reports. Answers how many rows went.</summary>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class ReportDataLayer(
    CommunityDbContext context,
    IReportRepository reports,
    IModerationRepository items,
    IOptions<CommunityReportOptions> options,
    IClock clock) : IReportDataLayer
{
    /// <summary>How many reports a moderator is shown about one thing. Enough to see a pattern, not a scroll.</summary>
    private const int ReportsPerItem = 20;

    public async Task<ReportWriteResult> WriteAsync(ReportWrite write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);

        var result = new ReportWriteResult(ReportWriteOutcome.Written);

        await InTransactionAsync(async ct =>
        {
            var subject = await FindSubjectAsync(write, ct).ConfigureAwait(false);

            if (subject is null)
            {
                result = new ReportWriteResult(ReportWriteOutcome.SubjectNotFound);
                return false;
            }

            if (subject.AuthorAccountId == write.ReporterAccountId)
            {
                result = new ReportWriteResult(ReportWriteOutcome.Own);
                return false;
            }

            var now = clock.UtcNow;

            var held = await reports
                .FindForWriteAsync(write.ReporterAccountId, write.SubjectKind, subject.SubjectId, ct)
                .ConfigureAwait(false);

            if (held is null)
            {
                // Only a thing this account has not reported before counts against the allowance, and the count is
                // read inside the write so two requests cannot each see the last one free (PC-307's rule).
                var sent = await reports
                    .ReportsSentSinceAsync(write.ReporterAccountId, now.AddDays(-1), ct)
                    .ConfigureAwait(false);

                if (sent >= Math.Max(1, options.Value.MaxReportsADay))
                {
                    result = new ReportWriteResult(ReportWriteOutcome.TooManyReports);
                    return false;
                }
            }

            var report = held;
            if (report is null)
            {
                report = new ContentReport
                {
                    Id = Guid.CreateVersion7(now),
                    ReporterAccountId = write.ReporterAccountId,
                    SubjectKind = write.SubjectKind,
                    SubjectId = subject.SubjectId,
                    Category = write.Category,
                    Note = write.Note,
                    ReportedAt = now,
                    UpdatedAt = now,
                };

                reports.Add(report);
            }
            else
            {
                // Pressing the button again says the same thing differently. It replaces what was said and leaves
                // the item alone: the figure a moderator reads is how many people objected, not how many times.
                report.Category = write.Category;
                report.Note = write.Note;
                report.UpdatedAt = now;
            }

            await context.SaveChangesAsync(ct).ConfigureAwait(false);

            if (held is null && subject.ItemVersion is { } version)
            {
                await items
                    .RequeueForReportAsync(
                        ReportSubjectKinds.ItemKind(write.SubjectKind), subject.SubjectId, version, now, ct)
                    .ConfigureAwait(false);

                await context.SaveChangesAsync(ct).ConfigureAwait(false);
            }

            result = new ReportWriteResult(ReportWriteOutcome.Written, report);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return result;
    }

    public async Task<(IReadOnlyList<ContentReport> Reports, bool More)> ReadForReporterAsync(
        Guid reporterAccountId, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken)
    {
        var page = await reports
            .PageForReporterAsync(reporterAccountId, after, take + 1, cancellationToken)
            .ConfigureAwait(false);

        return ([.. page.Take(take)], page.Count > take);
    }

    public async Task<IReadOnlyList<ContentReport>> ForSubjectAsync(
        string subjectKind, Guid subjectId, CancellationToken cancellationToken) =>
        await reports
            .ForSubjectAsync(subjectKind, subjectId, ReportsPerItem, cancellationToken)
            .ConfigureAwait(false);

    public Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        reports.EraseAccountAsync(accountId, cancellationToken);

    /// <summary>
    /// What the report is about: a review or a check-in by Community's id for it, a cook by their handle. Read
    /// inside the write, so one deleted between the check and the row cannot be reported.
    /// </summary>
    private Task<ReportSubject?> FindSubjectAsync(ReportWrite write, CancellationToken cancellationToken) =>
        write.SubjectKind switch
        {
            ReportSubjectKinds.Review when write.SubjectId is { } id => reports.FindReviewAsync(id, cancellationToken),
            ReportSubjectKinds.MadeIt when write.SubjectId is { } id => reports.FindMadeItAsync(id, cancellationToken),
            ReportSubjectKinds.Cook when write.Handle is { } handle => reports.FindCookAsync(handle, cancellationToken),
            _ => Task.FromResult<ReportSubject?>(null),
        };

    /// <summary>
    /// Runs <paramref name="work"/> in one transaction, rolling back and clearing what it tracked when it answers
    /// false — which is what makes a refused report write nothing.
    /// </summary>
    private Task<bool> InTransactionAsync(
        Func<CancellationToken, Task<bool>> work, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is not null)
        {
            return work(cancellationToken);
        }

        var strategy = context.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(async ct =>
        {
            context.ChangeTracker.Clear();
            await using var transaction = await context.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

            if (!await work(ct).ConfigureAwait(false))
            {
                await transaction.RollbackAsync(ct).ConfigureAwait(false);
                context.ChangeTracker.Clear();
                return false;
            }

            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken);
    }
}
