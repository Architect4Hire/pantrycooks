using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Data;
using PantryCooks.Editorial.Domain.Managers.Contributors;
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

        // One query for the whole page's names, never one per piece (PC-348's rule).
        var bylines = await BylinesOfAsync([.. page.Select(item => item.Id)], cancellationToken)
            .ConfigureAwait(false);

        return new EditorialDeskServiceModel(
            [.. page.Select(item => EditorialAvailability.Describe(item, actor, EditorialAvailability.Named(bylines, item.Id)))],
            more ? EditorialCursor.Write(page[^1].UpdatedAt, page[^1].Id) : null);
    }

    public async Task<OperationResult<EditorialItemDetailServiceModel>> GetAsync(
        EditorialActor actor, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);

        return await items.ReadAsync(id, cancellationToken).ConfigureAwait(false) is { } item
            ? await DetailAsync(item, actor, cancellationToken).ConfigureAwait(false)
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

        // A kind whose body is written at a route of its own is not made here (ED-09, RP.4.3): a contributor created
        // through the generic route would be a page with nobody's name attached to it and no origin — a body
        // belonging to nothing, which is the defect an unchangeable kind exists to prevent.
        if (EditorialKinds.HasItsOwnRoute(input.Kind))
        {
            return OperationError.ForField(
                EditorialErrorCodes.ItemInvalid,
                "That kind of page is made at its own route.",
                "kind",
                $"A {input.Kind} is created at /api/v1/admin/cms/{input.Kind}s, which takes what only a {input.Kind} has.");
        }

        if (ReadTitle(input.Title) is not { } title)
        {
            return BadTitle();
        }

        var summary = Trimmed(input.Summary);

        if (EditorialFields.TooLong(summary))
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

        // A new draft carries nobody's name yet: a byline is set by a save, where its ids can be checked against the
        // contributors the desk holds.
        return written.Outcome is EditorialWriteOutcome.Written
            ? Detail(written.Item!, actor, [])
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

        if (EditorialAvailability.MayWrite(item, actor) is { } refusal)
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

        if (EditorialFields.TooLong(summary))
        {
            return BadSummary();
        }

        if (input.Slug is not null && !EditorialSlugs.IsWellFormed(input.Slug))
        {
            return BadSlug();
        }

        if (ReadByline(item, input.Byline) is { } badByline)
        {
            return badByline;
        }

        var written = await items.SaveAsync(
            id,
            input.Version,
            title,
            input.Slug,
            summary,
            input.Byline,
            new AdminAuditEntryDraft(
                AdminAuditActions.EditorialSaved,
                AdminAuditSubject.Of(item.Id, input.Slug ?? item.Slug),
                From: item.State,
                To: item.State),

            // The desk's own save is of a piece's head: each kind's body is written on the page that has it (an
            // article's blocks, ED-02, RP.4.4).
            writeBody: null,
            cancellationToken).ConfigureAwait(false);

        return written.Outcome is EditorialWriteOutcome.Written
            ? await DetailAsync(written.Item!, actor, cancellationToken).ConfigureAwait(false)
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

        if (EditorialAvailability.MayTake(item, actor, move) is { } refusal)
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
            ? await DetailAsync(written.Item!, actor, cancellationToken).ConfigureAwait(false)
            : Refused(written.Outcome);
    }

    public async Task<ScheduledPublishPass> PublishDueAsync(int batch, CancellationToken cancellationToken) =>
        new(await items.PublishDueAsync(batch, cancellationToken).ConfigureAwait(false));

    public Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        items.EraseAccountAsync(accountId, cancellationToken);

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

    /// <summary>
    /// The shape rules a piece's head is held to, which a contributor's own route asks as well (ED-09, RP.4.3): one
    /// answer to "what may a title be", not one per route.
    /// </summary>
    private static string? ReadTitle(string? title) => EditorialFields.ReadTitle(title);

    private static string? Trimmed(string? value) => EditorialFields.Trimmed(value);

    /// <summary>
    /// One piece and the names under its title, read back after a write so an answer says what the desk now holds
    /// rather than what the request asked for.
    /// </summary>
    private async Task<EditorialItemDetailServiceModel> DetailAsync(
        EditorialItem item, EditorialActor actor, CancellationToken cancellationToken)
    {
        var bylines = await BylinesOfAsync([item.Id], cancellationToken).ConfigureAwait(false);
        return Detail(item, actor, EditorialAvailability.Named(bylines, item.Id));
    }

    private static EditorialItemDetailServiceModel Detail(
        EditorialItem item, EditorialActor actor, IReadOnlyList<ContributorBylineServiceModel> byline) =>
        new(EditorialAvailability.Describe(item, actor, byline), item.ReviewNote);

    /// <summary>
    /// The byline rows of these pieces, in reading order, grouped by the piece they are on.
    /// </summary>
    private async Task<ILookup<Guid, BylineRow>> BylinesOfAsync(
        IReadOnlyList<Guid> itemIds, CancellationToken cancellationToken)
    {
        var rows = await items.BylinesAsync(itemIds, cancellationToken).ConfigureAwait(false);
        return rows.ToLookup(row => row.ItemId);
    }

    /// <summary>
    /// Whether the byline a save asks for is one the desk can print, or the refusal. How many and whether any name
    /// is repeated are answered here; whether each id <em>is</em> a contributor's page is the database's, inside the
    /// write's own transaction, as a taken slug is.
    /// </summary>
    private static OperationError? ReadByline(EditorialItem item, IReadOnlyList<Guid>? byline)
    {
        if (byline is null || byline.Count == 0)
        {
            // A contributor's page may be sent an empty byline: that is what clearing one looks like, and clearing
            // nothing changes nothing.
            return null;
        }

        if (string.Equals(item.Kind, EditorialKinds.Contributor, StringComparison.Ordinal))
        {
            return OperationError.ForField(
                EditorialErrorCodes.ItemInvalid,
                "A contributor's page carries no byline of its own.",
                "byline",
                "It is the name a byline points at.");
        }

        if (byline.Count > BylinePolicy.MaxContributors)
        {
            return OperationError.ForField(
                EditorialErrorCodes.ItemInvalid,
                "That is more names than a byline holds.",
                "byline",
                $"Up to {BylinePolicy.MaxContributors}. A longer list of credits belongs in the piece itself.");
        }

        return byline.Distinct().Count() != byline.Count
            ? OperationError.ForField(
                EditorialErrorCodes.ItemInvalid,
                "That byline names somebody twice.",
                "byline",
                "Each contributor appears once, in the order a reader reads them.")
            : null;
    }

    private static OperationError NotFound() => OperationError.Of(
        EditorialErrorCodes.ItemNotFound, "There is no such piece.");

    private static OperationError NotTheirs(string message) => EditorialAvailability.NotTheirs(message);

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

        EditorialWriteOutcome.BylineUnknown => OperationError.ForField(
            EditorialErrorCodes.ItemInvalid,
            "That byline names somebody the desk does not hold a page for.",
            "byline",
            "Every name in a byline is a contributor's own page, which the desk makes first."),

        _ => OperationError.Of(
            EditorialErrorCodes.StateConflict,
            "This piece is no longer where that move starts from. Read it again."),
    };
}
