using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Data;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Business;

/// <summary>Who is asking, as the gateway's token says it: their account and the platform roles they hold.</summary>
/// <param name="AccountId">The session's account.</param>
/// <param name="Roles">The platform roles on the token — never a request field.</param>
public sealed record EditorialActor(Guid AccountId, IReadOnlyList<string> Roles)
{
    public bool Holds(string role) => Roles.Contains(role, StringComparer.Ordinal);

    public bool HoldsAny(IReadOnlyList<string> roles) => roles.Any(Holds);
}

/// <summary>
/// What a piece of editorial content may be and what may happen to it next (AD-01, RP.4.1). The rows are the data
/// layer's; the workflow is here.
/// </summary>
/// <remarks>
/// <para>
/// <b>One state machine, read from one table</b> (<see cref="EditorialTransitions"/>). This Business asks it what a
/// move goes from and to, who may take it and whether it needs words, so adding a transition is a row there rather
/// than a branch here.
/// </para>
/// <para>
/// <b>Who may do what depends on the piece</b>, which is why it is here rather than on the route
/// (<c>.claude/rules/tenancy.md</c>, "Authorization"): the role decides which moves exist for a caller, and whose
/// piece it is decides whether a writer may take one at all.
/// </para>
/// </remarks>
internal interface IEditorialItemBusiness
{
    /// <summary>One page of the desk, newest change first.</summary>
    Task<OperationResult<EditorialDeskServiceModel>> ListAsync(
        EditorialActor actor, string? state, string? kind, string? cursor, int? limit,
        CancellationToken cancellationToken);

    /// <summary>One piece, and the editor's last words about it.</summary>
    Task<OperationResult<EditorialItemDetailServiceModel>> GetAsync(
        EditorialActor actor, Guid id, CancellationToken cancellationToken);

    /// <summary>Creates a draft, written by the caller.</summary>
    Task<OperationResult<EditorialItemDetailServiceModel>> CreateAsync(
        EditorialActor actor, CreateEditorialItemViewModel input, CancellationToken cancellationToken);

    /// <summary>Saves a draft's own fields.</summary>
    Task<OperationResult<EditorialItemDetailServiceModel>> SaveAsync(
        EditorialActor actor, Guid id, SaveEditorialItemViewModel input, CancellationToken cancellationToken);

    /// <summary>Takes one move through the workflow.</summary>
    Task<OperationResult<EditorialItemDetailServiceModel>> TransitionAsync(
        EditorialActor actor, Guid id, TakeEditorialTransitionViewModel input, CancellationToken cancellationToken);

    /// <summary>One pass of the scheduled-publishing sweep, which the Worker runs.</summary>
    Task<ScheduledPublishPass> PublishDueAsync(int batch, CancellationToken cancellationToken);

    /// <summary>Editorial's part of an account's deletion.</summary>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class EditorialItemBusiness(IEditorialItemDataLayer items, IClock clock) : IEditorialItemBusiness
{
    public async Task<OperationResult<EditorialDeskServiceModel>> ListAsync(
        EditorialActor actor, string? state, string? kind, string? cursor, int? limit,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);

        if (state is not null && !EditorialStates.IsKnown(state))
        {
            return OperationError.ForField(
                EditorialErrorCodes.DeskInvalid,
                "The desk does not hold that state.",
                "state",
                $"Ask for one of: {string.Join(", ", EditorialStates.All)}.");
        }

        if (kind is not null && !EditorialKinds.IsKnown(kind))
        {
            return OperationError.ForField(
                EditorialErrorCodes.DeskInvalid,
                "The desk does not publish that kind of thing.",
                "kind",
                $"Ask for one of: {string.Join(", ", EditorialKinds.All)}.");
        }

        if (limit is { } size && (size < 1 || size > EditorialPaging.MaxPageSize))
        {
            return OperationError.ForField(
                EditorialErrorCodes.DeskInvalid,
                "That is not a page size.",
                "limit",
                $"Ask for between 1 and {EditorialPaging.MaxPageSize}.");
        }

        (DateTimeOffset At, Guid Id)? after = null;
        if (!string.IsNullOrWhiteSpace(cursor))
        {
            after = EditorialCursor.Read(cursor);
            if (after is null)
            {
                return OperationError.ForField(
                    EditorialErrorCodes.CursorInvalid,
                    "That is not a cursor this page wrote.",
                    "cursor",
                    "Leave it out to read from the start.");
            }
        }

        var take = limit ?? EditorialPaging.DefaultPageSize;
        var (page, more) = await items
            .PageAsync(state, kind, after, take, cancellationToken)
            .ConfigureAwait(false);

        return new EditorialDeskServiceModel(
            [.. page.Select(item => Describe(item, actor))],
            more ? EditorialCursor.Write(page[^1].UpdatedAt, page[^1].Id) : null);
    }

    public async Task<OperationResult<EditorialItemDetailServiceModel>> GetAsync(
        EditorialActor actor, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);

        return await items.ReadAsync(id, cancellationToken).ConfigureAwait(false) is { } item
            ? Detail(item, actor)
            : NotFound();
    }

    public async Task<OperationResult<EditorialItemDetailServiceModel>> CreateAsync(
        EditorialActor actor, CreateEditorialItemViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(input);

        // Writing is the writer's and the editor's. A publisher who wants to write a piece is given the writer role
        // as well, which is a decision somebody made and audited rather than one this code made for them.
        if (!actor.HoldsAny(EditorialTransitions.WritingRoles))
        {
            return NotTheirs("Writing a piece is a writer's or an editor's.");
        }

        if (!EditorialKinds.IsKnown(input.Kind))
        {
            return OperationError.ForField(
                EditorialErrorCodes.ItemInvalid,
                "The desk does not publish that kind of thing.",
                "kind",
                $"Choose one of: {string.Join(", ", EditorialKinds.All)}.");
        }

        if (ReadTitle(input.Title) is not { } title)
        {
            return BadTitle();
        }

        var summary = Trimmed(input.Summary);

        if (summary is { Length: > EditorialLengths.Summary })
        {
            return BadSummary();
        }

        if (!EditorialSlugs.IsWellFormed(input.Slug))
        {
            return BadSlug();
        }

        var written = await items.CreateAsync(
            input.Kind!,
            title,
            input.Slug!,
            summary,
            actor.AccountId,
            new AdminAuditEntryDraft(
                AdminAuditActions.EditorialCreated,
                AdminAuditSubject.Keyed(input.Slug!),
                To: EditorialStates.Draft),
            cancellationToken).ConfigureAwait(false);

        return written.Outcome is EditorialWriteOutcome.Written
            ? Detail(written.Item!, actor)
            : Refused(written.Outcome);
    }

    public async Task<OperationResult<EditorialItemDetailServiceModel>> SaveAsync(
        EditorialActor actor, Guid id, SaveEditorialItemViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(input);

        if (await items.ReadAsync(id, cancellationToken).ConfigureAwait(false) is not { } item)
        {
            return NotFound();
        }

        if (MayWrite(item, actor) is { } refusal)
        {
            return refusal;
        }

        // Only a draft's fields may change. An edit to something further on is a new round of review, and until the
        // workflow's own prompt for that exists there is one way back: an editor asks for changes, which returns the
        // piece to its writer as a draft.
        if (!string.Equals(item.State, EditorialStates.Draft, StringComparison.Ordinal))
        {
            return OperationError.Of(
                EditorialErrorCodes.StateConflict,
                "This piece is no longer a draft, so its fields cannot be changed. An editor sends it back to change it.");
        }

        if (ReadTitle(input.Title) is not { } title)
        {
            return BadTitle();
        }

        var summary = Trimmed(input.Summary);

        if (summary is { Length: > EditorialLengths.Summary })
        {
            return BadSummary();
        }

        if (input.Slug is not null && !EditorialSlugs.IsWellFormed(input.Slug))
        {
            return BadSlug();
        }

        var written = await items.SaveAsync(
            id,
            input.Version,
            title,
            input.Slug,
            summary,
            new AdminAuditEntryDraft(
                AdminAuditActions.EditorialSaved,
                AdminAuditSubject.Of(item.Id, input.Slug ?? item.Slug),
                From: item.State,
                To: item.State),
            cancellationToken).ConfigureAwait(false);

        return written.Outcome is EditorialWriteOutcome.Written
            ? Detail(written.Item!, actor)
            : Refused(written.Outcome);
    }

    public async Task<OperationResult<EditorialItemDetailServiceModel>> TransitionAsync(
        EditorialActor actor, Guid id, TakeEditorialTransitionViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(input);

        if (EditorialTransitions.Of(input.Verb) is not { } move)
        {
            return OperationError.ForField(
                EditorialErrorCodes.TransitionInvalid,
                "The desk does not make that move.",
                "verb",
                $"Ask for one of: {string.Join(", ", EditorialTransitions.Verbs)}.");
        }

        if (await items.ReadAsync(id, cancellationToken).ConfigureAwait(false) is not { } item)
        {
            return NotFound();
        }

        if (MayTake(item, actor, move) is { } refusal)
        {
            return refusal;
        }

        var note = Trimmed(input.Note);

        if (move.RequiresNote && note is null)
        {
            return OperationError.ForField(
                EditorialErrorCodes.TransitionInvalid,
                "Say what has to change.",
                "note",
                "Its writer reads these words, so a piece sent back without them is one nobody knows how to fix.");
        }

        if (note is { Length: > EditorialLengths.Note })
        {
            return OperationError.ForField(
                EditorialErrorCodes.TransitionInvalid,
                "Those words are longer than the desk holds.",
                "note",
                $"Keep it to {EditorialLengths.Note} characters.");
        }

        if (!move.RequiresInstant && input.PublishAt is not null)
        {
            // Refused rather than ignored: a publisher who sent an instant with the wrong verb believes they have
            // scheduled something.
            return OperationError.ForField(
                EditorialErrorCodes.TransitionInvalid,
                "Only scheduling takes an instant.",
                "publishAt",
                $"Leave it out, or ask for {EditorialTransitions.Schedule}.");
        }

        if (move.RequiresInstant && ReadSchedule(input.PublishAt) is { } badSchedule)
        {
            return badSchedule;
        }

        var written = await items.TransitionAsync(
            id,
            input.Version,
            move,
            note,
            input.PublishAt,
            new AdminAuditEntryDraft(
                move.AuditAction,
                AdminAuditSubject.Of(item.Id, item.Slug),
                // Only where the move takes words. An approval that happened to carry a comment would put a
                // sentence in the append-only log that the account's erasure cannot clear (PC-367).
                Reason: move.RequiresNote ? note : null,
                From: move.From,
                To: move.To),
            cancellationToken).ConfigureAwait(false);

        return written.Outcome is EditorialWriteOutcome.Written
            ? Detail(written.Item!, actor)
            : Refused(written.Outcome);
    }

    public async Task<ScheduledPublishPass> PublishDueAsync(int batch, CancellationToken cancellationToken) =>
        new(await items.PublishDueAsync(batch, cancellationToken).ConfigureAwait(false));

    public Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        items.EraseAccountAsync(accountId, cancellationToken);

    /// <summary>
    /// Whether this caller may take <paramref name="move"/> on this piece, or the refusal.
    /// </summary>
    /// <remarks>
    /// <b>One answer, read twice</b>: by the transition itself, and by the <c>available</c> every read carries. A
    /// desk that offered a move the next request would refuse would be a button that does nothing, and one that
    /// hid a move the caller may take would be a workflow nobody could get through.
    /// </remarks>
    private static OperationError? MayTake(EditorialItem item, EditorialActor actor, EditorialTransition move)
    {
        if (!actor.HoldsAny(move.Roles))
        {
            return NotTheirs($"That move is {string.Join(" or ", move.Roles)}'s.");
        }

        // A writer moves their own piece and nobody else's. An editor and a publisher act on the desk's work,
        // whoever wrote it — that is what the separation of the four roles is for.
        if (move.Roles.Contains(EditorialRoles.Writer, StringComparer.Ordinal)
            && !actor.Holds(EditorialRoles.Editor)
            && item.WriterAccountId != actor.AccountId)
        {
            return NotTheirs("That piece is somebody else's to send.");
        }

        // And the other way round: a move that needs another person is refused to the piece's own writer, whatever
        // roles they hold. "A writer cannot approve their own piece" is the separation the four roles exist for, and
        // it would mean nothing if one account holding Writer and Editor could pass its own work.
        return move.RequiresAnotherPerson && item.WriterAccountId == actor.AccountId
            ? NotTheirs("A piece is read by somebody other than the person who wrote it.")
            : null;
    }

    /// <summary>
    /// Whether this caller may change the piece's own fields, or the refusal. A writer's own piece, or any piece if
    /// they are an editor.
    /// </summary>
    private static OperationError? MayWrite(EditorialItem item, EditorialActor actor)
    {
        if (actor.Holds(EditorialRoles.Editor))
        {
            return null;
        }

        if (!actor.Holds(EditorialRoles.Writer))
        {
            return NotTheirs("Changing a piece is a writer's or an editor's.");
        }

        return item.WriterAccountId == actor.AccountId
            ? null
            : NotTheirs("That piece is somebody else's to change.");
    }

    private OperationError? ReadSchedule(DateTimeOffset? publishAt)
    {
        if (publishAt is not { } instant)
        {
            return OperationError.ForField(
                EditorialErrorCodes.TransitionInvalid,
                "Say when it should go live.",
                "publishAt",
                "A scheduled piece needs an instant for the Worker to publish it at.");
        }

        var now = clock.UtcNow;

        if (instant <= now)
        {
            // Not quietly published instead: "schedule for the past" is a mistake about a time zone far more often
            // than it is a request to go live now, and `publish` is the way to go live now.
            return OperationError.ForField(
                EditorialErrorCodes.TransitionInvalid,
                "That instant has passed.",
                "publishAt",
                $"Choose a time in the future, or ask for {EditorialTransitions.Publish} to go live now.");
        }

        if (instant - now > EditorialPolicy.MaxScheduleAhead)
        {
            return OperationError.ForField(
                EditorialErrorCodes.TransitionInvalid,
                "That is further ahead than the desk schedules.",
                "publishAt",
                $"Choose a time within {EditorialPolicy.MaxScheduleAhead.TotalDays:0} days.");
        }

        return null;
    }

    private static string? ReadTitle(string? title) =>
        Trimmed(title) is { } read && read.Length <= EditorialLengths.Title ? read : null;

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static EditorialItemDetailServiceModel Detail(EditorialItem item, EditorialActor actor) =>
        new(Describe(item, actor), item.ReviewNote);

    /// <summary>
    /// One piece as the desk reads it, with what this caller may do to it next. <b>The server works that out</b>,
    /// from the workflow table and the caller's own roles, so no page reasons about states
    /// (<c>.claude/rules/frontend.md</c>).
    /// </summary>
    private static EditorialItemServiceModel Describe(EditorialItem item, EditorialActor actor) => new(
        item.Id,
        item.Kind,
        item.State,
        item.Title,
        item.Slug,
        item.Summary,
        item.WriterAccountId,
        item.CreatedAt,
        item.UpdatedAt,
        item.ScheduledFor,
        item.PublishedAt,
        item.Version,
        [.. EditorialTransitions.From(item.State)
            .Where(move => MayTake(item, actor, move) is null)
            .Select(move => new EditorialMoveServiceModel(move.Verb, move.RequiresNote, move.RequiresInstant))],
        Editable: string.Equals(item.State, EditorialStates.Draft, StringComparison.Ordinal)
            && MayWrite(item, actor) is null);

    private static OperationError NotFound() => OperationError.Of(
        EditorialErrorCodes.ItemNotFound, "There is no such piece.");

    private static OperationError NotTheirs(string message) => OperationError.Of(
        EditorialErrorCodes.NotTheirs, message);

    private static OperationError BadTitle() => OperationError.ForField(
        EditorialErrorCodes.ItemInvalid,
        "A piece needs a title.",
        "title",
        $"Up to {EditorialLengths.Title} characters.");

    private static OperationError BadSummary() => OperationError.ForField(
        EditorialErrorCodes.ItemInvalid,
        "That standfirst is longer than the desk holds.",
        "summary",
        $"Keep it to {EditorialLengths.Summary} characters.");

    private static OperationError BadSlug() => OperationError.ForField(
        EditorialErrorCodes.ItemInvalid,
        "That is not a slug.",
        "slug",
        $"Lower-case letters, digits and single hyphens, up to {EditorialLengths.Slug} characters.");

    private static OperationError Refused(EditorialWriteOutcome outcome) => outcome switch
    {
        EditorialWriteOutcome.NotFound => NotFound(),

        EditorialWriteOutcome.Stale => OperationError.ForField(
            EditorialErrorCodes.Stale,
            "Somebody else changed this piece while you were reading it. Nothing was written.",
            "version",
            "Read it again and take the move from where it is now."),

        EditorialWriteOutcome.SlugTaken => OperationError.ForField(
            EditorialErrorCodes.SlugTaken,
            "Another piece of the same kind already has that slug.",
            "slug",
            "Choose another."),

        _ => OperationError.Of(
            EditorialErrorCodes.StateConflict,
            "This piece is no longer where that move starts from. Read it again."),
    };
}
