using Microsoft.EntityFrameworkCore;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Data;

/// <summary>
/// The desk's EF Core queries and writes, and nothing else (<c>.claude/rules/backend.md</c>, AD-01, RP.4.1).
/// </summary>
internal interface IEditorialItemRepository
{
    /// <summary>One piece, tracked, for a write.</summary>
    Task<EditorialItem?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>One piece, untracked, for a read.</summary>
    Task<EditorialItem?> ReadAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Whether another piece of the same kind already holds that slug.</summary>
    Task<bool> SlugTakenAsync(string kind, string slug, Guid? exceptId, CancellationToken cancellationToken);

    /// <summary>
    /// One page of the desk, newest change first; one more than asked for, so the next cursor is written only when
    /// there really is a next page.
    /// </summary>
    Task<List<EditorialItem>> PageAsync(
        string? state, string? kind, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken);

    /// <summary>Adds a piece, in the caller's transaction.</summary>
    void Add(EditorialItem item);

    /// <summary>
    /// The scheduled pieces whose instant has come, oldest instant first, at most <paramref name="take"/> of them.
    /// Tracked, because the sweep publishes them.
    /// </summary>
    Task<List<EditorialItem>> DueAsync(DateTimeOffset asOf, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Clears a deleted account from every piece it wrote, and the editor's words written to it with it. Answers how
    /// many rows lost the account.
    /// </summary>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class EditorialItemRepository(EditorialDbContext context) : IEditorialItemRepository
{
    public Task<EditorialItem?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        context.EditorialItems.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

    public Task<EditorialItem?> ReadAsync(Guid id, CancellationToken cancellationToken) =>
        context.EditorialItems.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

    public Task<bool> SlugTakenAsync(
        string kind, string slug, Guid? exceptId, CancellationToken cancellationToken) =>
        context.EditorialItems.AsNoTracking().AnyAsync(
            item => item.Kind == kind && item.Slug == slug && (exceptId == null || item.Id != exceptId),
            cancellationToken);

    public Task<List<EditorialItem>> PageAsync(
        string? state, string? kind, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken)
    {
        var rows = context.EditorialItems.AsNoTracking();

        if (state is not null)
        {
            rows = rows.Where(item => item.State == state);
        }

        if (kind is not null)
        {
            rows = rows.Where(item => item.Kind == kind);
        }

        if (after is { } cursor)
        {
            rows = rows.Where(item =>
                item.UpdatedAt < cursor.At || (item.UpdatedAt == cursor.At && item.Id.CompareTo(cursor.Id) > 0));
        }

        return rows
            .OrderByDescending(item => item.UpdatedAt)
            .ThenBy(item => item.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public void Add(EditorialItem item) => context.EditorialItems.Add(item);

    public Task<List<EditorialItem>> DueAsync(DateTimeOffset asOf, int take, CancellationToken cancellationToken) =>
        context.EditorialItems
            .Where(item => item.State == EditorialStates.Scheduled
                && item.ScheduledFor != null
                && item.ScheduledFor <= asOf)
            .OrderBy(item => item.ScheduledFor)
            .ThenBy(item => item.Id)
            .Take(take)
            .ToListAsync(cancellationToken);

    public Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        // The row stays and loses whom it names (PC-137's rule). The editor's note goes with the writer: it was
        // written to them, and there is nobody left to read it.
        context.EditorialItems
            .Where(item => item.WriterAccountId == accountId)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(item => item.WriterAccountId, (Guid?)null)
                    .SetProperty(item => item.ReviewNote, (string?)null),
                cancellationToken);
}
