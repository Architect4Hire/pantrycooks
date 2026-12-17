using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Community.Domain.Data;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Profiles;
using PantryCooks.Community.Domain.Managers.Reports;

namespace PantryCooks.Community.Domain.Business;

/// <summary>
/// What a report may be (CM-13, RP.3.10): what can be reported, how it is named, what a member must say, and what
/// they are told back. The rows and the re-queue are the data layer's; the rules are here.
/// </summary>
internal interface IReportBusiness
{
    /// <summary>Records one member's report of one thing.</summary>
    Task<OperationResult<MyReportServiceModel>> WriteAsync(
        Guid accountId, WriteReportViewModel input, CancellationToken cancellationToken);

    /// <summary>One page of what this account has reported, newest first.</summary>
    Task<OperationResult<MyReportsPageServiceModel>> ReadAsync(
        Guid accountId, string? cursor, int? limit, CancellationToken cancellationToken);
}

internal sealed class ReportBusiness(IReportDataLayer reports) : IReportBusiness
{
    public async Task<OperationResult<MyReportServiceModel>> WriteAsync(
        Guid accountId, WriteReportViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var kind = input.Kind?.Trim();

        if (!ReportSubjectKinds.IsKnown(kind))
        {
            return OperationError.ForField(
                CommunityErrorCodes.ReportInvalid,
                "That is not something you can report.",
                "kind",
                $"Send one of {string.Join(", ", ReportSubjectKinds.All)}.");
        }

        var category = input.Category?.Trim();

        if (!ReportCategories.IsKnown(category))
        {
            return OperationError.ForField(
                CommunityErrorCodes.ReportInvalid,
                "Say what is wrong with it.",
                "category",
                $"Send one of {string.Join(", ", ReportCategories.All)}.");
        }

        var note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();

        if (note is { Length: > ReportLengths.Note })
        {
            return OperationError.ForField(
                CommunityErrorCodes.ReportInvalid,
                "That is longer than a report holds.",
                "note",
                $"Use at most {ReportLengths.Note} characters.");
        }

        // "Something else" says nothing on its own, and a moderator cannot act on it.
        if (note is null && ReportCategories.NeedsNote(category!))
        {
            return OperationError.ForField(
                CommunityErrorCodes.ReportInvalid,
                "Say what is wrong with it, in your own words.",
                "note",
                "A moderator reads this and decides.");
        }

        string? handle = null;
        Guid? subjectId = null;

        if (ReportSubjectKinds.IsNamedByHandle(kind!))
        {
            handle = ProfileHandles.Read(input.Handle);

            if (handle is null)
            {
                return OperationError.ForField(
                    CommunityErrorCodes.ReportInvalid,
                    "Say which cook.",
                    "handle",
                    "Send the handle their profile is read at.");
            }

            if (input.SubjectId is not null)
            {
                // Refused rather than ignored: a client sending both has one of the two wrong, and answering the
                // handle would quietly report somebody other than whoever the id named.
                return OperationError.ForField(
                    CommunityErrorCodes.ReportInvalid,
                    "A cook is named by their handle.",
                    "subjectId",
                    "Leave it out and send the handle alone.");
            }
        }
        else
        {
            subjectId = input.SubjectId;

            if (subjectId is null || subjectId == Guid.Empty)
            {
                return OperationError.ForField(
                    CommunityErrorCodes.ReportInvalid,
                    "Say which one.",
                    "subjectId",
                    "Send the id of the review or check-in you are reporting.");
            }

            if (input.Handle is not null)
            {
                return OperationError.ForField(
                    CommunityErrorCodes.ReportInvalid,
                    "A review and a check-in are named by their id.",
                    "handle",
                    "Leave it out and send the id alone.");
            }
        }

        var written = await reports
            .WriteAsync(new ReportWrite(accountId, kind!, subjectId, handle, category!, note), cancellationToken)
            .ConfigureAwait(false);

        return written.Outcome switch
        {
            ReportWriteOutcome.Written => ReportMapping.ToMyModel(written.Report!),

            ReportWriteOutcome.SubjectNotFound => OperationError.Of(
                CommunityErrorCodes.ReportSubjectNotFound, "There is no such thing to report."),

            ReportWriteOutcome.Own => OperationError.ForField(
                CommunityErrorCodes.ReportOwn,
                "That is yours.",
                ReportSubjectKinds.IsNamedByHandle(kind!) ? "handle" : "subjectId",
                "Change it or take it down yourself."),

            _ => OperationError.ForField(
                CommunityErrorCodes.ReportTooMany,
                "You have reported as many things today as PantryCooks takes from one account.",
                "kind",
                "Try again tomorrow."),
        };
    }

    public async Task<OperationResult<MyReportsPageServiceModel>> ReadAsync(
        Guid accountId, string? cursor, int? limit, CancellationToken cancellationToken)
    {
        if (limit is { } size && (size < 1 || size > ReportPaging.MaxPageSize))
        {
            return OperationError.ForField(
                CommunityErrorCodes.ReportInvalid,
                "That is not a page size.",
                "limit",
                $"Ask for between 1 and {ReportPaging.MaxPageSize}.");
        }

        (DateTimeOffset At, Guid Id)? after = null;
        if (!string.IsNullOrWhiteSpace(cursor))
        {
            after = ReportCursor.Read(cursor);
            if (after is null)
            {
                return OperationError.ForField(
                    CommunityErrorCodes.CursorInvalid,
                    "That is not a cursor this page wrote.",
                    "cursor",
                    "Leave it out to read from the start.");
            }
        }

        var take = limit ?? ReportPaging.DefaultPageSize;

        var (page, more) = await reports
            .ReadForReporterAsync(accountId, after, take, cancellationToken)
            .ConfigureAwait(false);

        return new MyReportsPageServiceModel(
            [.. page.Select(ReportMapping.ToMyModel)],
            more ? ReportCursor.Write(page[^1].ReportedAt, page[^1].Id) : null);
    }
}
