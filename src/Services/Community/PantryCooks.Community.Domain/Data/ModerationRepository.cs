using Microsoft.EntityFrameworkCore;
using PantryCooks.Community.Domain.Managers.Moderation;

namespace PantryCooks.Community.Domain.Data;

/// <summary>The queue's EF Core queries and writes, and nothing else (<c>.claude/rules/backend.md</c>).</summary>
internal interface IModerationRepository
{
    /// <summary>One item with every decision ever taken on it, untracked, or null when there is none.</summary>
    Task<ModerationItem?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>One page of the queue in <paramref name="query"/>'s order: oldest first, by when it was queued.</summary>
    Task<List<ModerationItem>> ListAsync(ModerationQuery query, CancellationToken cancellationToken);

    /// <summary>How many items are waiting for a moderator, whatever a page shows.</summary>
    Task<int> WaitingCountAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Puts <paramref name="intake"/> in the queue: a new item, or an existing one that changes were asked for coming
    /// back. Nothing is written for an item already waiting or already judged.
    /// </summary>
    Task<IntakeOutcome> QueueAsync(ModerationIntake intake, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the decision Business decided, from the version the moderator read: the item's state and the row in its
    /// history. Nothing is written unless the answer is <see cref="DecisionWrite.Written"/>.
    /// </summary>
    Task<DecisionWrite> DecideAsync(
        Guid id, int version, string decision, string? reason, Guid? moderatorAccountId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Clears <paramref name="accountId"/> from everything it wrote and everything it decided, keeping every row
    /// (<c>AccountErasure.Anonymize</c>). Answers how many rows lost the account.
    /// </summary>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class ModerationRepository(CommunityDbContext context) : IModerationRepository
{
    public Task<ModerationItem?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        context.ModerationItems
            .AsNoTracking()
            .Include(item => item.Decisions)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

    public Task<List<ModerationItem>> ListAsync(ModerationQuery query, CancellationToken cancellationToken)
    {
        var rows = context.ModerationItems.AsNoTracking();

        if (query.State is { } state)
        {
            rows = rows.Where(item => item.State == state);
        }

        if (query.Kind is { } kind)
        {
            rows = rows.Where(item => item.Kind == kind);
        }

        if (query.After is { } after)
        {
            // Seek by the same pair the order is on, so a row added while the moderator reads cannot repeat one.
            rows = rows.Where(item =>
                item.QueuedAt > after.QueuedAt || (item.QueuedAt == after.QueuedAt && item.Id.CompareTo(after.Id) > 0));
        }

        return rows
            .OrderBy(item => item.QueuedAt)
            .ThenBy(item => item.Id)
            .Take(query.Take)
            .ToListAsync(cancellationToken);
    }

    public Task<int> WaitingCountAsync(CancellationToken cancellationToken) =>
        context.ModerationItems.CountAsync(item => item.State == ModerationStates.Pending, cancellationToken);

    public async Task<IntakeOutcome> QueueAsync(
        ModerationIntake intake, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var existing = await context.ModerationItems.SingleOrDefaultAsync(
            item => item.SubjectService == intake.SubjectService
                && item.SubjectId == intake.SubjectId
                && item.SubjectVersion == intake.SubjectVersion,
            cancellationToken).ConfigureAwait(false);

        if (existing is not null)
        {
            if (existing.State == ModerationStates.Pending)
            {
                return IntakeOutcome.AlreadyQueued;
            }

            if (existing.State != ModerationStates.ChangesRequested)
            {
                // Approved or refused: this version has been judged, and a producer saying so again changes nothing.
                return IntakeOutcome.AlreadyDecided;
            }

            // The author sent it back. The decision in force is cleared — it is waiting again — and its row in the
            // history stays, so what was asked for is still readable beside what happens next.
            existing.State = ModerationStates.Pending;
            existing.Decision = null;
            existing.Reason = null;
            existing.DecidedByAccountId = null;
            existing.DecidedAt = null;
            existing.Title = intake.Title;
            existing.QueuedAt = now;
            existing.Version++;

            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return IntakeOutcome.Requeued;
        }

        context.ModerationItems.Add(new ModerationItem
        {
            Id = Guid.CreateVersion7(now),
            Kind = intake.Kind,
            SubjectService = intake.SubjectService,
            SubjectId = intake.SubjectId,
            SubjectVersion = intake.SubjectVersion,
            AuthorAccountId = intake.AuthorAccountId,
            Title = intake.Title,
            SubmittedAt = intake.SubmittedAt,
            QueuedAt = now,
            State = ModerationStates.Pending,
            Version = 1,
        });

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return IntakeOutcome.Queued;
    }

    public async Task<DecisionWrite> DecideAsync(
        Guid id, int version, string decision, string? reason, Guid? moderatorAccountId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var item = await context.ModerationItems
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken).ConfigureAwait(false);

        if (item is null)
        {
            return DecisionWrite.Unknown;
        }

        if (item.Version != version)
        {
            return DecisionWrite.Stale;
        }

        if (item.State != ModerationStates.Pending)
        {
            return DecisionWrite.AlreadyDecided;
        }

        item.State = ModerationStates.For(decision);
        item.Decision = decision;
        item.Reason = reason;
        item.DecidedByAccountId = moderatorAccountId;
        item.DecidedAt = now;
        item.Version++;

        context.ModerationDecisions.Add(new ModerationDecisionRow
        {
            Id = Guid.CreateVersion7(now),
            ItemId = item.Id,
            Decision = decision,
            Reason = reason,
            DecidedByAccountId = moderatorAccountId,
            DecidedAt = now,
        });

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return DecisionWrite.Written;
    }

    public async Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        // The rows stay and lose whom they name: what moderation did outlives the people in it.
        var authored = await context.ModerationItems
            .Where(item => item.AuthorAccountId == accountId)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.AuthorAccountId, (Guid?)null), cancellationToken)
            .ConfigureAwait(false);

        var decided = await context.ModerationItems
            .Where(item => item.DecidedByAccountId == accountId)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.DecidedByAccountId, (Guid?)null), cancellationToken)
            .ConfigureAwait(false);

        var history = await context.ModerationDecisions
            .Where(decision => decision.DecidedByAccountId == accountId)
            .ExecuteUpdateAsync(set => set.SetProperty(decision => decision.DecidedByAccountId, (Guid?)null), cancellationToken)
            .ConfigureAwait(false);

        return authored + decided + history;
    }
}
