using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Results;

namespace PantryCooks.BuildingBlocks.Persistence.Audit;

/// <summary>
/// The read view's seam, which the building blocks own end to end (RP.3.1): the table is the platform's, the
/// vocabulary is the catalogue's, and every service answers the same page of its own rows. A service adds the route
/// and nothing else.
/// </summary>
internal sealed class AdminAuditFacade(IAdminAuditBusiness audit) : IAdminAuditFacade
{
    public Task<OperationResult<AdminAuditPageServiceModel>> ReadAsync(
        AdminAuditQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return audit.ReadAsync(query, cancellationToken);
    }
}

internal interface IAdminAuditBusiness
{
    Task<OperationResult<AdminAuditPageServiceModel>> ReadAsync(AdminAuditQuery query, CancellationToken cancellationToken);
}

/// <summary>
/// What the view will answer: the catalogue's own vocabulary for <c>action</c> and <c>subject</c>, a range that ends
/// after it starts, a cursor this view wrote, and a page no larger than the policy's.
/// </summary>
internal sealed class AdminAuditBusiness(
    IAdminAuditDataLayer audit, IOptions<ServicePersistenceOptions> service) : IAdminAuditBusiness
{
    public async Task<OperationResult<AdminAuditPageServiceModel>> ReadAsync(
        AdminAuditQuery query, CancellationToken cancellationToken)
    {
        var mine = AdminAuditActions.For(service.Value.ServiceName);

        if (query.Action is { } action)
        {
            if (AdminAuditActions.Of(action) is not { } declared)
            {
                return Invalid("action", $"There is no such action. This service records: {Names(mine)}.");
            }

            // Another service's action is not a mystery and not a secret: it is simply not in this service's log.
            if (!string.Equals(declared.Service, service.Value.ServiceName, StringComparison.OrdinalIgnoreCase))
            {
                return Invalid("action", $"{declared.Name} is {declared.Service}'s action. Ask {declared.Service} for it.");
            }
        }

        if (query.Subject is { } subject
            && !mine.Any(entry => string.Equals(entry.Subject, subject, StringComparison.OrdinalIgnoreCase)))
        {
            return Invalid("subject",
                $"There is no such subject. This service records actions on: {string.Join(", ", mine.Select(entry => entry.Subject).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))}.");
        }

        if (query.From is { } start && query.To is { } end && end <= start)
        {
            return Invalid("to", "The range ends before it starts.");
        }

        if (query.Limit is { } limit && (limit < 1 || limit > AdminAuditPolicy.MaxPageSize))
        {
            return Invalid("limit", $"Ask for between 1 and {AdminAuditPolicy.MaxPageSize} rows.");
        }

        (DateTimeOffset At, Guid Id)? after = null;
        if (!string.IsNullOrWhiteSpace(query.Cursor))
        {
            if (AdminAuditCursor.Read(query.Cursor) is not { } parsed)
            {
                return Invalid("cursor", "Send the nextCursor of the page before.");
            }

            after = parsed;
        }

        var take = query.Limit ?? AdminAuditPolicy.DefaultPageSize;
        var rows = await audit.ReadAsync(
            query.Action, query.Subject, query.SubjectId, query.Actor, query.From, query.To, after, take + 1,
            cancellationToken).ConfigureAwait(false);

        var page = rows.Count > take ? rows.Take(take).ToList() : rows;
        var next = rows.Count > take ? AdminAuditCursor.Write(page[^1].At, page[^1].Id) : null;

        return new AdminAuditPageServiceModel([.. page], next);
    }

    private static string Names(IReadOnlyList<AdminAuditAction> actions) =>
        string.Join(", ", actions.Select(action => action.Name));

    private static OperationError Invalid(string field, string message) =>
        new(AdminAuditErrorCodes.QueryInvalid, "That is not a question the audit log can answer.",
            new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] });
}

internal interface IAdminAuditDataLayer
{
    Task<IReadOnlyList<AdminAuditEntryServiceModel>> ReadAsync(
        string? action, string? subject, Guid? subjectId, Guid? actor, DateTimeOffset? from, DateTimeOffset? to,
        (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken);
}

internal sealed class AdminAuditDataLayer(IAdminAuditRepository audit) : IAdminAuditDataLayer
{
    public Task<IReadOnlyList<AdminAuditEntryServiceModel>> ReadAsync(
        string? action, string? subject, Guid? subjectId, Guid? actor, DateTimeOffset? from, DateTimeOffset? to,
        (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken) =>
        audit.ReadAsync(action, subject, subjectId, actor, from, to, after, take, cancellationToken);
}

internal interface IAdminAuditRepository
{
    Task<IReadOnlyList<AdminAuditEntryServiceModel>> ReadAsync(
        string? action, string? subject, Guid? subjectId, Guid? actor, DateTimeOffset? from, DateTimeOffset? to,
        (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken);
}

internal sealed class AdminAuditRepository(ServiceDbContext context) : IAdminAuditRepository
{
    public async Task<IReadOnlyList<AdminAuditEntryServiceModel>> ReadAsync(
        string? action, string? subject, Guid? subjectId, Guid? actor, DateTimeOffset? from, DateTimeOffset? to,
        (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken)
    {
        var rows = context.AdminAuditEntries.AsNoTracking();

        if (action is not null)
        {
            rows = rows.Where(row => row.Action == action);
        }

        if (subject is not null)
        {
            rows = rows.Where(row => row.Subject == subject);
        }

        if (subjectId is { } id)
        {
            rows = rows.Where(row => row.SubjectId == id);
        }

        if (actor is { } account)
        {
            rows = rows.Where(row => row.ActorAccountId == account);
        }

        if (from is { } start)
        {
            rows = rows.Where(row => row.At >= start);
        }

        if (to is { } end)
        {
            rows = rows.Where(row => row.At < end);
        }

        // Newest first, and the id breaks a tie, so two actions recorded in the same tick keep a stable order and
        // the cursor can never skip or repeat one.
        if (after is { } mark)
        {
            rows = rows.Where(row => row.At < mark.At || (row.At == mark.At && row.Id.CompareTo(mark.Id) < 0));
        }

        var page = await rows
            .OrderByDescending(row => row.At).ThenByDescending(row => row.Id)
            .Take(take)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return [.. page.Select(row => new AdminAuditEntryServiceModel(
            row.Id, row.Action, row.Service, row.Subject, row.SubjectId, row.SubjectKey, row.ActorAccountId,
            row.ActorRole, row.Reason, row.FromState, row.ToState, row.CorrelationId, row.At))];
    }
}

/// <summary>
/// The view's cursor: the last row's instant and id, opaque to the caller. Ticks rather than a formatted time, so it
/// reads back to exactly the instant it was written from.
/// </summary>
internal static class AdminAuditCursor
{
    public static string Write(DateTimeOffset at, Guid id) =>
        string.Create(CultureInfo.InvariantCulture, $"{at.UtcTicks}.{id:N}");

    public static (DateTimeOffset At, Guid Id)? Read(string cursor)
    {
        var parts = cursor.Split('.');

        return parts.Length == 2
            && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            && ticks >= DateTimeOffset.MinValue.UtcTicks && ticks <= DateTimeOffset.MaxValue.UtcTicks
            && Guid.TryParseExact(parts[1], "N", out var id)
                ? (new DateTimeOffset(ticks, TimeSpan.Zero), id)
                : null;
    }
}
