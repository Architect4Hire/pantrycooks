using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Managers.Contributors;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Data;

/// <summary>What a write to the desk did.</summary>
internal enum EditorialWriteOutcome
{
    /// <summary>It was written.</summary>
    Written,

    /// <summary>There is no such piece.</summary>
    NotFound,

    /// <summary>The piece changed under the caller. Nothing was written.</summary>
    Stale,

    /// <summary>
    /// The piece is no longer in the state the move starts from. Another publisher got there first, or an editor
    /// sent it back while this caller was reading it.
    /// </summary>
    WrongState,

    /// <summary>Another piece of the same kind already holds that slug.</summary>
    SlugTaken,

    /// <summary>
    /// The byline named something that is not a contributor's page: an id of another kind, or one the desk does not
    /// hold at all. Nothing was written (ED-09, RP.4.3).
    /// </summary>
    BylineUnknown,
}

/// <summary>A write, and the piece as it stands afterwards.</summary>
internal sealed record EditorialWrite(EditorialWriteOutcome Outcome, EditorialItem? Item)
{
    public static EditorialWrite Refused(EditorialWriteOutcome outcome) => new(outcome, null);
}

/// <summary>
/// The desk's complete persistence operations, and the transactions they belong in (AD-01, RP.4.1). Every state
/// change writes two things at once — the piece's new state and its row in the append-only admin audit log — so a
/// transition and the record of it can never disagree, and a refused transition records nothing.
/// </summary>
/// <remarks>
/// The version is checked inside the transaction, not above it: a caller who read a piece and then asked to move it
/// is racing every other member of the desk, and the check that settles the race has to be the one the write is made
/// under.
/// </remarks>
internal interface IEditorialItemDataLayer
{
    /// <summary>One piece, as a read.</summary>
    Task<EditorialItem?> ReadAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>One page of the desk, newest change first, and whether there is another.</summary>
    Task<(IReadOnlyList<EditorialItem> Items, bool More)> PageAsync(
        string? state, string? kind, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken);

    /// <summary>Creates a draft, with its audit row, in one transaction.</summary>
    Task<EditorialWrite> CreateAsync(
        string kind, string title, string slug, string? summary, Guid writerAccountId, AdminAuditEntryDraft audit,
        CancellationToken cancellationToken);

    /// <summary>
    /// Saves a draft's fields from the version the caller read, with its audit row. Writes nothing unless the answer
    /// is <see cref="EditorialWriteOutcome.Written"/>.
    /// </summary>
    /// <param name="writeBody">
    /// Each kind's own body, written <b>inside this save's transaction</b> once the version, the state and the slug
    /// have all been settled (ED-02, RP.4.4), or null for a piece whose head is all there is. It is here rather than
    /// in a save of its own so that there is one answer to what saving a piece does: one version check, one
    /// draft-only rule, one slug rule, and a body that cannot be written without them.
    /// </param>
    Task<EditorialWrite> SaveAsync(
        Guid id, int version, string title, string? slug, string? summary, IReadOnlyList<Guid>? byline,
        AdminAuditEntryDraft audit, Func<EditorialItem, CancellationToken, Task>? writeBody,
        CancellationToken cancellationToken);

    /// <summary>
    /// The bylines of <paramref name="itemIds"/>, in reading order (ED-09, RP.4.3). One query for a whole page of
    /// pieces, never one per piece.
    /// </summary>
    Task<IReadOnlyList<BylineRow>> BylinesAsync(
        IReadOnlyList<Guid> itemIds, CancellationToken cancellationToken);

    /// <summary>
    /// Takes one move through the workflow from the version the caller read, with its audit row. Writes nothing
    /// unless the answer is <see cref="EditorialWriteOutcome.Written"/>.
    /// </summary>
    Task<EditorialWrite> TransitionAsync(
        Guid id, int version, EditorialTransition move, string? note, DateTimeOffset? publishAt,
        AdminAuditEntryDraft audit, CancellationToken cancellationToken);

    /// <summary>
    /// Publishes every scheduled piece whose instant has come, each with its own audit row, recorded as the service
    /// (<c>service:editorial</c>) because nobody was asking. One transaction for the batch.
    /// </summary>
    Task<int> PublishDueAsync(int batch, CancellationToken cancellationToken);

    /// <summary>
    /// Clears the account from every piece it wrote and from Editorial's transport rows, and publishes Editorial's
    /// answer in the same transaction, so Identity is told only if the erasure committed.
    /// </summary>
    /// <returns>How many rows lost the account.</returns>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed partial class EditorialItemDataLayer(
    EditorialDbContext context,
    IEditorialItemRepository items,
    IRecipeTestRepository tests,
    IContributorRepository contributors,
    IAdminAuditLog audit,
    IOutbox outbox,
    IOptions<EditorialScheduleOptions> schedule,
    IClock clock,
    ILogger<EditorialItemDataLayer> logger) : EditorialWrites(context, audit), IEditorialItemDataLayer
{
    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "A scheduled-publishing pass lost its batch to another writer; the next pass reads what is due.")]
    private static partial void LogRaced(ILogger logger);

    public Task<EditorialItem?> ReadAsync(Guid id, CancellationToken cancellationToken) =>
        items.ReadAsync(id, cancellationToken);

    public async Task<(IReadOnlyList<EditorialItem> Items, bool More)> PageAsync(
        string? state, string? kind, (DateTimeOffset At, Guid Id)? after, int take, CancellationToken cancellationToken)
    {
        var page = await items.PageAsync(state, kind, after, take + 1, cancellationToken).ConfigureAwait(false);
        return ([.. page.Take(take)], page.Count > take);
    }

    public async Task<EditorialWrite> CreateAsync(
        string kind, string title, string slug, string? summary, Guid writerAccountId, AdminAuditEntryDraft recorded,
        CancellationToken cancellationToken)
    {
        var write = EditorialWrite.Refused(EditorialWriteOutcome.NotFound);

        await InTransactionAsync(async ct =>
        {
            if (await items.SlugTakenAsync(kind, slug, exceptId: null, ct).ConfigureAwait(false))
            {
                write = EditorialWrite.Refused(EditorialWriteOutcome.SlugTaken);
                return false;
            }

            var now = clock.UtcNow;
            var item = new EditorialItem
            {
                Id = Guid.CreateVersion7(now),
                Kind = kind,
                State = EditorialStates.Draft,
                Title = title,
                Slug = slug,
                Summary = summary,
                WriterAccountId = writerAccountId,
                CreatedAt = now,
                UpdatedAt = now,
                Version = 1,
            };

            // Recorded immediately before the write and inside its transaction, as IOutbox.Enqueue is (RP.3.1,
            // AD-09). A creation refused below rolls the row back with itself.
            //
            // The Business decided the action, and the id is this layer's to decide — so the subject it keyed by the
            // slug is rewritten here with the piece's own id. Without it, the one row that says a piece was created
            // would be the one row an administrator could not find by asking for that piece's history.
            Audit.Record(recorded with { Subject = AdminAuditSubject.Of(item.Id, slug) });

            items.Add(item);

            try
            {
                await Context.SaveChangesAsync(ct).ConfigureAwait(false);
            }
            catch (DbUpdateException exception) when (IsDuplicate(exception))
            {
                // Two editors chose the same slug at the same instant and the unique index refused the second —
                // which is what an index over (kind, slug) is for. The answer is the one the check above would have
                // given, so an editor reads the same refusal whichever way they lost.
                write = EditorialWrite.Refused(EditorialWriteOutcome.SlugTaken);
                return false;
            }

            write = new EditorialWrite(EditorialWriteOutcome.Written, item);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return write;
    }

    public async Task<IReadOnlyList<BylineRow>> BylinesAsync(
        IReadOnlyList<Guid> itemIds, CancellationToken cancellationToken) =>
        itemIds.Count == 0
            ? []
            : await contributors.BylinesAsync(itemIds, cancellationToken).ConfigureAwait(false);

    public async Task<EditorialWrite> SaveAsync(
        Guid id, int version, string title, string? slug, string? summary, IReadOnlyList<Guid>? byline,
        AdminAuditEntryDraft recorded, Func<EditorialItem, CancellationToken, Task>? writeBody,
        CancellationToken cancellationToken)
    {
        var write = EditorialWrite.Refused(EditorialWriteOutcome.NotFound);

        await InTransactionAsync(async ct =>
        {
            Audit.Record(recorded);

            var item = await items.FindAsync(id, ct).ConfigureAwait(false);

            if (item is null)
            {
                write = EditorialWrite.Refused(EditorialWriteOutcome.NotFound);
                return false;
            }

            if (item.Version != version)
            {
                write = EditorialWrite.Refused(EditorialWriteOutcome.Stale);
                return false;
            }

            // Only a draft's fields may change. Checked again here, under the transaction, because the Business read
            // the piece before this call and an editor may have sent it on meanwhile. What settles a race is not
            // this read but the version's own concurrency token below: a caller that lost writes nothing.
            if (!string.Equals(item.State, EditorialStates.Draft, StringComparison.Ordinal))
            {
                write = EditorialWrite.Refused(EditorialWriteOutcome.WrongState);
                return false;
            }

            // An omitted slug keeps the current one: an omission must not destroy a URL (the rule RP.1.4 set for the
            // editors' PUT, PC-116).
            var wanted = slug ?? item.Slug;

            if (!string.Equals(wanted, item.Slug, StringComparison.Ordinal)
                && await items.SlugTakenAsync(item.Kind, wanted, item.Id, ct).ConfigureAwait(false))
            {
                write = EditorialWrite.Refused(EditorialWriteOutcome.SlugTaken);
                return false;
            }

            // An omitted byline leaves the names exactly as they are, and an explicit empty list clears them: an
            // omission must not destroy what cannot be put back (PC-116's rule), and a save that is only about the
            // standfirst must not silently un-credit anybody.
            if (byline is not null && !await SetBylineAsync(item, byline, ct).ConfigureAwait(false))
            {
                write = EditorialWrite.Refused(EditorialWriteOutcome.BylineUnknown);
                return false;
            }

            // The kind's own body, in this transaction: a body written without the version's own check beside it
            // would be a body that outlived the save it belonged to.
            if (writeBody is not null)
            {
                await writeBody(item, ct).ConfigureAwait(false);
            }

            item.Title = title;
            item.Slug = wanted;
            item.Summary = summary;
            item.UpdatedAt = clock.UtcNow;
            item.Version++;

            try
            {
                await Context.SaveChangesAsync(ct).ConfigureAwait(false);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Somebody moved the piece on between this read and this write. The version's token refused the
                // update, so nothing was written and the caller reads it again.
                write = EditorialWrite.Refused(EditorialWriteOutcome.Stale);
                return false;
            }
            catch (DbUpdateException exception) when (IsDuplicate(exception))
            {
                write = EditorialWrite.Refused(EditorialWriteOutcome.SlugTaken);
                return false;
            }

            write = new EditorialWrite(EditorialWriteOutcome.Written, item);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return write;
    }

    public async Task<EditorialWrite> TransitionAsync(
        Guid id, int version, EditorialTransition move, string? note, DateTimeOffset? publishAt,
        AdminAuditEntryDraft recorded, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(move);
        var write = EditorialWrite.Refused(EditorialWriteOutcome.NotFound);

        await InTransactionAsync(async ct =>
        {
            Audit.Record(recorded);

            var item = await items.FindAsync(id, ct).ConfigureAwait(false);

            if (item is null)
            {
                write = EditorialWrite.Refused(EditorialWriteOutcome.NotFound);
                return false;
            }

            if (item.Version != version)
            {
                write = EditorialWrite.Refused(EditorialWriteOutcome.Stale);
                return false;
            }

            if (!string.Equals(item.State, move.From, StringComparison.Ordinal))
            {
                write = EditorialWrite.Refused(EditorialWriteOutcome.WrongState);
                return false;
            }

            Apply(item, move, note, publishAt, clock.UtcNow);

            try
            {
                await Context.SaveChangesAsync(ct).ConfigureAwait(false);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Two members of the desk acted on the same reading. The version's token let exactly one of them
                // write, so the other's audit row rolls back with its change and they read the piece again.
                write = EditorialWrite.Refused(EditorialWriteOutcome.Stale);
                return false;
            }

            write = new EditorialWrite(EditorialWriteOutcome.Written, item);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return write;
    }

    public async Task<int> PublishDueAsync(int batch, CancellationToken cancellationToken)
    {
        var count = 0;

        await InTransactionAsync(async ct =>
        {
            var now = clock.UtcNow;
            var due = await items
                .DueAsync(now, Math.Clamp(batch, 1, Math.Max(1, schedule.Value.Batch)), ct)
                .ConfigureAwait(false);

            if (due.Count == 0)
            {
                // Nothing to do, and nothing recorded: a pass that published nothing is not an action.
                return false;
            }

            var published = new List<EditorialItem>(due.Count);

            foreach (var item in due)
            {
                // One row per piece, recorded as the service, because nobody was asking: ICurrentCaller carries no
                // account here, so the log writes `service:editorial` with no actor (RP.3.1). The same action a
                // publisher's own `publish` records, because the same thing happened to the piece.
                Audit.Record(new AdminAuditEntryDraft(
                    EditorialTransitions.ScheduledPublish.AuditAction,
                    AdminAuditSubject.Of(item.Id, item.Slug),
                    From: item.State,
                    To: EditorialStates.Published));

                Apply(item, EditorialTransitions.ScheduledPublish, note: null, publishAt: null, now);
                published.Add(item);
            }

            try
            {
                await Context.SaveChangesAsync(ct).ConfigureAwait(false);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Another host's pass, or a publisher taking a piece off the schedule, got there first. The
                // version's token refused this pass's whole batch, which is what keeps a piece from going live
                // twice; nothing was written, and the next pass reads what is actually due.
                LogRaced(logger);
                return false;
            }

            count = published.Count;
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return count;
    }

    public async Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var cleared = 0;

        await InTransactionAsync(async ct =>
        {
            // Every piece this account wrote loses its writer and keeps its place in the workflow: a published
            // article is content the site keeps and it loses its byline (PC-137's rule), and a draft deleted out from
            // under an editor's review would be a URL that stopped working because somebody closed their account.
            cleared += await items.EraseAccountAsync(accountId, ct).ConfigureAwait(false);

            // And every verdict this account recorded in the test kitchen (ED-01, RP.4.2), which loses the tester
            // and keeps what the kitchen found: the notes are about the recipe, and whose hand wrote them is the
            // person's. Cleared here rather than in its own data layer, because Identity is owed one answer and it
            // must not arrive while a table still names the account.
            cleared += await tests.EraseAccountAsync(accountId, ct).ConfigureAwait(false);

            // And every contributor page this account said was its own byline (ED-09, RP.4.3), which keeps the page
            // and loses the account: the desk published it and the desk answers for it, unlike a cook's own profile,
            // which is the person and goes with them (PC-350).
            cleared += await contributors.EraseAccountAsync(accountId, ct).ConfigureAwait(false);

            await AdminAuditDataErasure.EraseAccountAsync(Context, accountId, ct).ConfigureAwait(false);
            await TransportDataErasure.EraseAccountAsync(Context, accountId.ToString(), ct).ConfigureAwait(false);

            // Editorial records anonymous counts only, having never declared ErasesAnalyticsAccounts (PC-82), so
            // there is nothing of the account's in its funnel. Called all the same: the day it does declare it, this
            // is already here.
            await AnalyticsDataErasure.EraseAccountAsync(Context, accountId, ct).ConfigureAwait(false);

            outbox.Enqueue(new AccountDataErasedV1(accountId.ToString(), clock.UtcNow));
            await Context.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return cleared;
    }

    /// <summary>
    /// Replaces a piece's byline with <paramref name="wanted"/>, in the caller's transaction, or answers false when
    /// one of the ids is not a contributor's page.
    /// </summary>
    /// <remarks>
    /// The ids are checked against what the desk holds <b>here</b>, inside the transaction, rather than above it:
    /// the Business checked the shape of the list — how many, and no name twice — and whether a thing exists is the
    /// database's answer, as a taken slug is.
    /// </remarks>
    private async Task<bool> SetBylineAsync(
        EditorialItem item, IReadOnlyList<Guid> wanted, CancellationToken cancellationToken)
    {
        if (wanted.Count > 0)
        {
            var known = await contributors.ContributorIdsAsync(wanted, cancellationToken).ConfigureAwait(false);

            if (known.Count != wanted.Count)
            {
                return false;
            }
        }

        var held = await contributors.FindBylineAsync(item.Id, cancellationToken).ConfigureAwait(false);

        // Replaced wholesale rather than reconciled: the order is part of the byline, so a save that kept a row and
        // moved another would have to renumber them anyway.
        contributors.RemoveByline(held);
        contributors.AddByline(wanted.Select((contributorItemId, position) => new EditorialByline
        {
            ItemId = item.Id,
            ContributorItemId = contributorItemId,
            Position = position,
        }));

        return true;
    }

    /// <summary>
    /// What a move does to the piece itself. One place, so the publisher's <c>publish</c> and the Worker's scheduled
    /// one leave a piece in exactly the same condition.
    /// </summary>
    private static void Apply(
        EditorialItem item, EditorialTransition move, string? note, DateTimeOffset? publishAt, DateTimeOffset now)
    {
        item.State = move.To;
        item.UpdatedAt = now;
        item.Version++;

        switch (move.To)
        {
            case EditorialStates.Scheduled:
                item.ScheduledFor = publishAt;
                break;

            case EditorialStates.Published:
                // The instant is cleared on the way out, so a stale one can never make the sweep publish a piece
                // twice, and PublishedAt is set once and never moved: it is when the piece first became public, and
                // archiving does not unsay that.
                item.ScheduledFor = null;
                item.PublishedAt ??= now;
                break;

            case EditorialStates.Approved:
                // Unscheduling. The instant goes with the schedule.
                item.ScheduledFor = null;
                break;

            default:
                break;
        }

        if (move.RequiresNote)
        {
            // An editor's words to the piece's writer, kept until the next decision replaces them.
            item.ReviewNote = note;
        }
        else if (string.Equals(move.Verb, EditorialTransitions.Submit, StringComparison.Ordinal))
        {
            // Sending it back round clears the last round's note: it was about a reading that has been changed.
            item.ReviewNote = null;
        }
    }

    /// <summary>
    /// Whether a failed save was a unique index refusing a second row. Narrow on purpose: a
    /// <see cref="DbUpdateConcurrencyException"/> is a <see cref="DbUpdateException"/> too, and answering
    /// "that slug is taken" to a lost race would send an editor to change a URL that was never the problem.
    /// </summary>
    private static bool IsDuplicate(DbUpdateException exception) => exception is not DbUpdateConcurrencyException;
}
