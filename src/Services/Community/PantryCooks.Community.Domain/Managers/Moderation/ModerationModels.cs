using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.Community.Domain.Managers.Moderation;

/// <summary>What a moderator sends to decide one item (<c>POST .../items/{id}/decisions</c>).</summary>
/// <param name="Version">The item's version as the moderator read it. A decision from an older one is refused.</param>
/// <param name="Decision">One of <c>ModerationDecisions</c>.</param>
/// <param name="Reason">
/// Why, in the moderator's own words. Required of a refusal and of a request for changes — the author is shown it,
/// and a refusal with no words is one nobody can answer. Optional of an approval (PC-258).
/// </param>
public sealed record DecideModerationItemViewModel(int? Version, string? Decision, string? Reason);

/// <summary>One decision in an item's history, oldest first.</summary>
/// <param name="Decision">One of <c>ModerationDecisions</c>.</param>
/// <param name="Reason">The moderator's words, or null.</param>
/// <param name="DecidedByAccountId">The moderator, or null once their account has been deleted.</param>
/// <param name="DecidedAt">When it was taken.</param>
public sealed record ModerationDecisionServiceModel(
    string Decision, string? Reason, Guid? DecidedByAccountId, DateTimeOffset DecidedAt);

/// <summary>
/// One row of the queue. What the moderator needs to recognise the item and nothing of the thing itself: the subject
/// is read from the service that owns it (PC-259).
/// </summary>
/// <param name="Id">Community's id for the item.</param>
/// <param name="Kind">One of <c>ModerationKinds</c>.</param>
/// <param name="SubjectService">The service that owns the thing judged.</param>
/// <param name="SubjectId">That service's id for it.</param>
/// <param name="SubjectVersion">The version submitted.</param>
/// <param name="Title">Its title as the author wrote it.</param>
/// <param name="AuthorAccountId">Who wrote it, or null once that account has been deleted.</param>
/// <param name="SubmittedAt">When its own service said it was submitted.</param>
/// <param name="QueuedAt">When it last entered the queue.</param>
/// <param name="State">One of <see cref="ModerationStates"/>.</param>
/// <param name="Decision">The decision in force, or null while it waits.</param>
/// <param name="Reason">The moderator's words for that decision, or null.</param>
/// <param name="DecidedByAccountId">The moderator, or null.</param>
/// <param name="DecidedAt">When it was decided, or null.</param>
/// <param name="Version">What the next decision names.</param>
/// <param name="DuplicateOfItemId">
/// An earlier item with the same reduced title from another author, or null. Community's own comparison, never a
/// model's.
/// </param>
/// <param name="Score">What a model found in it, or null where none was ever asked for.</param>
public sealed record ModerationItemServiceModel(
    Guid Id,
    string Kind,
    string SubjectService,
    Guid SubjectId,
    int SubjectVersion,
    string Title,
    Guid? AuthorAccountId,
    DateTimeOffset SubmittedAt,
    DateTimeOffset QueuedAt,
    string State,
    string? Decision,
    string? Reason,
    Guid? DecidedByAccountId,
    DateTimeOffset? DecidedAt,
    int Version,
    Guid? DuplicateOfItemId,
    ModerationScoreServiceModel? Score);

/// <summary>
/// What a model found in one item (AI-07, RP.3.4), as a moderator reads it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Advice, and the page says so.</b> <see cref="GeneratedKind"/> and <see cref="Provenance"/> are the words the
/// label and its line are drawn from, decided here rather than by the page, so no surface invents how plainly a
/// moderator is told a model was involved (<c>.claude/rules/ai.md</c>, "Output lifecycle and labeling").
/// </para>
/// <para>
/// A score never moves an item. The only thing that does is <c>POST .../decisions</c>, which reads none of this.
/// </para>
/// </remarks>
/// <param name="State">One of <see cref="ModerationScoreStates"/>.</param>
/// <param name="Spam">0 to 100, or null until it is scored.</param>
/// <param name="Toxicity">0 to 100, or null until it is scored.</param>
/// <param name="Risk">The greater of the two, worked out by the server, or null.</param>
/// <param name="Flags">The reasons the model named, in the published list's own order.</param>
/// <param name="Note">One sentence for the moderator, or null.</param>
/// <param name="FailureReason">A stable <c>ai.*</c> code when the state is <c>unavailable</c>.</param>
/// <param name="GeneratedKind">
/// Which words <c>pc-generated-label</c> uses: <c>read</c>, because a model read the item and reported on it.
/// </param>
/// <param name="Provenance">The line under the label — the model and the prompt version — or null.</param>
/// <param name="ScoredAt">When the answer was accepted, or null.</param>
public sealed record ModerationScoreServiceModel(
    string State,
    int? Spam,
    int? Toxicity,
    int? Risk,
    IReadOnlyList<string> Flags,
    string? Note,
    string? FailureReason,
    string? GeneratedKind,
    string? Provenance,
    DateTimeOffset? ScoredAt);

/// <summary>One item with every decision ever taken on it.</summary>
public sealed record ModerationItemDetailServiceModel(
    ModerationItemServiceModel Item, IReadOnlyList<ModerationDecisionServiceModel> Decisions);

/// <summary>
/// A page of the queue, oldest first, with how many are waiting altogether — the figure the page's heading reads, and
/// never one the browser works out from the rows it happens to hold.
/// </summary>
/// <param name="Items">The rows on this page.</param>
/// <param name="NextCursor">What to ask for the next page, or null on the last.</param>
/// <param name="WaitingCount">How many items are waiting for a moderator, whatever this page shows.</param>
public sealed record ModerationQueueServiceModel(
    IReadOnlyList<ModerationItemServiceModel> Items, string? NextCursor, int WaitingCount);

/// <summary>
/// The services the queue holds things from, as each names itself. One today: Recipes, whose submitted recipes are
/// the only kind with a producer (RP.3.2's intake). A service named here when its own prompt gives the queue a
/// producer for it; an author's read is held to this list so a client's typo is said rather than answered with an
/// empty page.
/// </summary>
public static class ModerationSubjectServices
{
    public const string Recipes = "recipes";

    public static IReadOnlyList<string> All { get; } = [Recipes];
}

/// <summary>
/// One decision an author reads about their own submission (CM-01, RP.3.5): what was decided, why, and when.
/// </summary>
/// <remarks>
/// <b>Not the moderators' model.</b> There is no moderator on it: an author is shown the decision and its reason,
/// never who took it, because the platform decided and a person should not be answerable to the author of what they
/// refused. There is no model's score on it either — what a model read in an item is advice to a moderator, not a
/// report to the author (PC-305).
/// </remarks>
/// <param name="Decision">One of <c>ModerationDecisions</c>.</param>
/// <param name="Reason">
/// The moderator's own words. Always present for a refusal and for a request for changes, which are refused without
/// one (PC-258); null for an approval, which needs none.
/// </param>
/// <param name="DecidedAt">When it was taken.</param>
public sealed record AuthorModerationDecisionServiceModel(string Decision, string? Reason, DateTimeOffset DecidedAt);

/// <summary>
/// What moderation has decided about one thing this account submitted (CM-01, RP.3.5): the state it is in, the
/// decision in force, and every decision ever taken on it, oldest first.
/// </summary>
/// <remarks>
/// Community answers the words; the thing itself is its own service's — a recipe's state, its content and whether
/// its author may still change it come from Recipes (<c>/api/v1/me/submissions</c>), and Community makes no call to
/// read them (PC-259). The author's page reads both and shows one thing.
/// </remarks>
/// <param name="Kind">One of <c>ModerationKinds</c>: what sort of thing was judged.</param>
/// <param name="SubjectService">The service that owns it, as that service names itself (<c>recipes</c>).</param>
/// <param name="SubjectId">That service's id for it, which is what the author's page matches on.</param>
/// <param name="SubjectVersion">The version that was judged.</param>
/// <param name="State">One of <see cref="ModerationStates"/>.</param>
/// <param name="Decision">The decision in force, or null while it is still waiting.</param>
/// <param name="Reason">The words for that decision, or null.</param>
/// <param name="QueuedAt">When it last entered the queue.</param>
/// <param name="DecidedAt">When it was decided, or null while it waits.</param>
/// <param name="Decisions">Every decision ever taken on it, oldest first; empty while it waits.</param>
public sealed record AuthorModerationItemServiceModel(
    string Kind,
    string SubjectService,
    Guid SubjectId,
    int SubjectVersion,
    string State,
    string? Decision,
    string? Reason,
    DateTimeOffset QueuedAt,
    DateTimeOffset? DecidedAt,
    IReadOnlyList<AuthorModerationDecisionServiceModel> Decisions);

/// <summary>A page of what moderation has decided about this account's own submissions, newest first.</summary>
/// <param name="Items">The rows on this page.</param>
/// <param name="NextCursor">What to ask for the next page, or null on the last.</param>
public sealed record AuthorModerationPageServiceModel(
    IReadOnlyList<AuthorModerationItemServiceModel> Items, string? NextCursor);

/// <summary>
/// How a page of the queue is ordered (AI-07, RP.3.4).
/// </summary>
/// <remarks>
/// <c>queued</c> stays the default. AI scoring orders the queue <em>when a moderator asks it to</em>: silently
/// reordering a shipped list would bury the oldest submissions behind whatever a model happened to find alarming,
/// and the queue's promise is that nothing waits for ever.
/// </remarks>
public static class ModerationQueueSorts
{
    /// <summary>Oldest first, by when it last entered the queue. The default.</summary>
    public const string Queued = "queued";

    /// <summary>Riskiest first, by the server's one figure; an unscored item comes after every scored one.</summary>
    public const string Risk = "risk";

    public static IReadOnlyList<string> All { get; } = [Queued, Risk];
}

/// <summary>Community's stable error codes (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public static class CommunityErrorCodes
{
    /// <summary>The queue was asked for in a way it cannot answer: an unknown state, kind or limit.</summary>
    public const string QueueInvalid = "community.moderation.invalid";

    /// <summary>The cursor is not one this route wrote.</summary>
    public const string CursorInvalid = "community.moderation.cursor.invalid";

    /// <summary>No item has that id.</summary>
    public const string ItemNotFound = "community.moderation-item.not_found";

    /// <summary>The decision itself is not one that can be taken: an unknown verb, or a reason that is missing.</summary>
    public const string DecisionInvalid = "community.moderation-item.decision.invalid";

    /// <summary>
    /// The decision was made from a version that is no longer the item's: another moderator decided first, or the
    /// author resubmitted. Nothing was written; read the item again.
    /// </summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string Stale = "community.moderation-item.stale.conflict";

    /// <summary>
    /// The item has already been decided. A state conflict: an item is judged once per time it is queued, and the
    /// decision in force is answered by reading it.
    /// </summary>
    public const string AlreadyDecided = "community.moderation-item.decided.conflict";
}
