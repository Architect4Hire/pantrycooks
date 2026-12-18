using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Editorial.Domain.Managers.Contributors;

namespace PantryCooks.Editorial.Domain.Managers.Workflow;

/// <summary>What a piece is created as (AD-01, RP.4.1). HTTP input; the writer is the session's, not a field.</summary>
/// <param name="Kind">One of <c>EditorialKinds</c>. Set once and never changed.</param>
/// <param name="Title">The title a reader sees.</param>
/// <param name="Slug">The slug its page is read at. An editor chooses it; a taken one is refused.</param>
/// <param name="Summary">One paragraph under the title, or null.</param>
public sealed record CreateEditorialItemViewModel(string? Kind, string? Title, string? Slug, string? Summary);

/// <summary>
/// What a draft is saved as. A replace, and the version the caller read it at, so two people writing at once cannot
/// both win.
/// </summary>
/// <param name="Version">The <c>version</c> the caller last read.</param>
/// <param name="Title">The title a reader sees.</param>
/// <param name="Slug">
/// The slug its page is read at, or null to keep the current one — an omission must not destroy a URL
/// (<c>.claude/rules/recipes.md</c>, the rule RP.1.4 set for the editors' <c>PUT</c>).
/// </param>
/// <param name="Summary">One paragraph under the title, or null to clear it.</param>
/// <param name="Byline">
/// Whose names go under the title, in the order a reader reads them, as contributors' own ids (ED-09, RP.4.3):
/// <b>null leaves the byline exactly as it is</b> and an explicit empty list clears it, which is the rule every
/// replace on this desk follows (PC-116). A name is a contributor's page, which may be a draft — the desk writes a
/// byline before the profile behind it is published, and the byline simply does not link until it is.
/// </param>
public sealed record SaveEditorialItemViewModel(
    int Version, string? Title, string? Slug, string? Summary, IReadOnlyList<Guid>? Byline = null);

/// <summary>
/// One move through the workflow, asked for by name (AD-01, RP.4.1).
/// </summary>
/// <param name="Version">The <c>version</c> the caller read the piece at.</param>
/// <param name="Verb">One of <c>EditorialTransitions.Verbs</c>.</param>
/// <param name="Note">
/// The actor's own words, where the move is refused without them — an editor's reasons for sending a piece back,
/// which its writer reads.
/// </param>
/// <param name="PublishAt">
/// When a scheduled piece should go live, for <c>schedule</c> and for nothing else. UTC, in the future, and within
/// <c>EditorialPolicy.MaxScheduleAhead</c>.
/// </param>
public sealed record TakeEditorialTransitionViewModel(
    int Version, string? Verb, string? Note, DateTimeOffset? PublishAt);

/// <summary>
/// One move this caller may take on a piece, and what taking it needs (AD-01, RP.4.1).
/// </summary>
/// <remarks>
/// The requirements travel <b>beside the verb</b> rather than being known to the page: whether a move needs words and
/// whether it needs a time to go live at are the workflow table's, and a page that knew them would be a second copy
/// of the workflow — the copy a writer would be judged by (PC-363).
/// </remarks>
/// <param name="Verb">One of <c>EditorialTransitions.Verbs</c>.</param>
/// <param name="NeedsNote">Whether the move is refused without the actor's own words.</param>
/// <param name="NeedsInstant">Whether it is refused without a time to go live at.</param>
public sealed record EditorialMoveServiceModel(string Verb, bool NeedsNote, bool NeedsInstant);

/// <summary>One piece as the desk's list shows it.</summary>
/// <param name="Id">Editorial's own id.</param>
/// <param name="Kind">One of <c>EditorialKinds</c>.</param>
/// <param name="State">One of <c>EditorialStates</c>.</param>
/// <param name="Title">The title as its writer typed it. Untrusted text.</param>
/// <param name="Slug">The slug its page is read at.</param>
/// <param name="Summary">One paragraph under the title, or null.</param>
/// <param name="WriterAccountId">
/// Who worked on it at the desk, or null once that account is gone. <b>Not the byline</b>: this is whose piece it is
/// in the workflow, and <paramref name="Byline"/> is whose name a reader sees (ED-09, RP.4.3).
/// </param>
/// <param name="Byline">
/// The names under the title, in order, and whether each is a link — which it is only where the desk has published
/// that contributor's page (the prompt's restriction). Empty where the desk has named nobody.
/// </param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="UpdatedAt">When it last changed.</param>
/// <param name="ScheduledFor">When it goes live, while it is scheduled.</param>
/// <param name="PublishedAt">When it first went public, or null.</param>
/// <param name="Version">What a save or a transition must be taken from.</param>
/// <param name="Available">
/// What this caller may do to it next, and what each of those moves needs: worked out by the server from the workflow
/// table, the caller's own roles and whose piece it is, so no page reasons about states.
/// </param>
/// <param name="Editable">Whether this caller may change its fields.</param>
public sealed record EditorialItemServiceModel(
    Guid Id,
    string Kind,
    string State,
    string Title,
    string Slug,
    string? Summary,
    Guid? WriterAccountId,
    IReadOnlyList<ContributorBylineServiceModel> Byline,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ScheduledFor,
    DateTimeOffset? PublishedAt,
    int Version,
    IReadOnlyList<EditorialMoveServiceModel> Available,
    bool Editable);

/// <summary>One piece, and the editor's words from the last time it was sent back.</summary>
/// <param name="Item">The piece.</param>
/// <param name="ReviewNote">
/// What an editor last asked for, or null. Untrusted text, shown to the desk and to nobody else.
/// </param>
public sealed record EditorialItemDetailServiceModel(EditorialItemServiceModel Item, string? ReviewNote);

/// <summary>One page of the desk, newest first.</summary>
/// <param name="Items">The page.</param>
/// <param name="NextCursor">Where to read on, or null at the end.</param>
public sealed record EditorialDeskServiceModel(
    IReadOnlyList<EditorialItemServiceModel> Items, string? NextCursor);

/// <summary>What one pass of the scheduled-publishing sweep did (RP.4.1).</summary>
/// <param name="Published">How many pieces went live.</param>
public sealed record ScheduledPublishPass(int Published);

/// <summary>How the desk refuses (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public static class EditorialErrorCodes
{
    /// <summary>The desk was asked for in a way it cannot answer: an unknown state, kind or limit.</summary>
    public const string DeskInvalid = "editorial.desk.invalid";

    /// <summary>The cursor is not one this route wrote.</summary>
    public const string CursorInvalid = "editorial.desk.cursor.invalid";

    /// <summary>No piece has that id.</summary>
    public const string ItemNotFound = "editorial.item.not_found";

    /// <summary>The piece itself is not one that can be written: a title, a slug or a summary the desk cannot hold.</summary>
    public const string ItemInvalid = "editorial.item.invalid";

    /// <summary>Another piece of the same kind already has that slug. An editor chooses another.</summary>
    public const string SlugTaken = "editorial.item.slug.conflict";

    /// <summary>
    /// The piece changed while the caller was reading it: somebody saved it, or moved it on. Nothing was written;
    /// read it again.
    /// </summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string Stale = "editorial.item.stale.conflict";

    /// <summary>
    /// The move itself is not one the desk makes: an unknown verb, a missing note, or a schedule with no instant or
    /// an instant the desk will not take.
    /// </summary>
    public const string TransitionInvalid = "editorial.item.transition.invalid";

    /// <summary>
    /// The piece is not in a state that move starts from — it has been approved, published or archived already. A
    /// state conflict: read it again to see where it is.
    /// </summary>
    public const string StateConflict = "editorial.item.state.conflict";

    /// <summary>
    /// The caller does not hold the role that move belongs to, or is a writer acting on somebody else's piece. A
    /// 403: the desk is open to them, this move is not.
    /// </summary>
    public const string NotTheirs = "editorial.item.forbidden";
}
