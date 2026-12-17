namespace PantryCooks.Community.Domain.Managers.Moderation;

/// <summary>
/// Where a queued item is (RP.3.2, AD-02). An item arrives <see cref="Pending"/> and leaves by a person's decision;
/// nothing here moves on its own, and nothing user-generated is public until it has passed through
/// (<c>.claude/rules/community.md</c>, "Moderation").
/// </summary>
/// <remarks>
/// The three decided states are the three decisions a moderator may take, which is deliberate: the queue's state and
/// what was decided are one fact, read in one column, so a row can never say it was approved and also be waiting.
/// </remarks>
public static class ModerationStates
{
    /// <summary>Waiting for a moderator. The only state the queue's default view shows.</summary>
    public const string Pending = "pending";

    /// <summary>A moderator passed it; the owning service has been told to publish it.</summary>
    public const string Approved = "approved";

    /// <summary>A moderator refused it; the owning service has been told to keep it out of the public.</summary>
    public const string Rejected = "rejected";

    /// <summary>A moderator sent it back to its author with words about what to change.</summary>
    public const string ChangesRequested = "changes-requested";

    public static IReadOnlyList<string> All { get; } = [Pending, Approved, Rejected, ChangesRequested];

    /// <summary>The state an item is in once <paramref name="decision"/> has been taken.</summary>
    public static string For(string decision) => decision;
}

/// <summary>The lengths the queue's columns are bounded by.</summary>
public static class ModerationLengths
{
    /// <summary>A kind, a state, a decision, a service's name: a value from a published list.</summary>
    public const int Code = 40;

    /// <summary>
    /// The title as the author wrote it, bounded by Recipes' own (<c>RecipeLengths.Title</c>), so nothing a producer
    /// sends is cut.
    /// </summary>
    public const int Title = 200;

    /// <summary>
    /// The moderator's words. The same bound as the admin audit log's reason, because every decision is written to
    /// both and a reason the log would refuse must not be accepted here (RP.3.1).
    /// </summary>
    public const int Reason = 500;

    /// <summary>A model's name or a prompt template's id, as the AI service reports them.</summary>
    public const int ModelName = 120;

    /// <summary>
    /// The sentence a model writes for the moderator, bounded by the AI service's own ceiling
    /// (<c>ModerationScoreFlags.MaxNoteLength</c>) so nothing it accepts is cut here.
    /// </summary>
    public const int ScoreNote = 200;

    /// <summary>
    /// The title reduced to what a duplicate is matched on. The same bound as the title, because the reduction only
    /// ever shortens it.
    /// </summary>
    public const int NormalizedTitle = Title;
}

/// <summary>
/// One thing waiting to be judged, or judged (RP.3.2, AD-02): a recipe an account submitted, and — as their prompts
/// arrive — a review, a photograph or a report. One queue for all four
/// (<c>.claude/rules/community.md</c>, "Moderation").
/// </summary>
/// <remarks>
/// <para>
/// The item carries what the queue shows and nothing else of the thing itself: Community holds no other service's
/// content and makes no call to read it. The page links to the subject, whose own service answers for it.
/// </para>
/// <para>
/// <see cref="AuthorAccountId"/> and <see cref="DecidedByAccountId"/> are the only account data in the
/// <c>community</c> schema. Both are cleared and both rows stay when an account is deleted: a decision is the
/// record of what moderation did, and it outlives the people in it (<c>AccountErasure.Anonymize</c>).
/// </para>
/// <para>
/// It is <b>not</b> <c>IAccountOwned</c>. A moderator reads every account's items, which a query filter on the
/// caller's own account would hide (the same reason published content is not, PC-88); the route's
/// <c>Moderator</c> policy is what decides who may read the queue.
/// </para>
/// </remarks>
internal sealed class ModerationItem
{
    /// <summary>Community's own id for the item. Version 7, so the queue's rows are made in time order.</summary>
    public Guid Id { get; set; }

    /// <summary>One of <c>ModerationKinds</c>.</summary>
    public required string Kind { get; set; }

    /// <summary>The service that owns the thing judged, as that service names itself (<c>recipes</c>).</summary>
    public required string SubjectService { get; set; }

    /// <summary>That service's id for it.</summary>
    public Guid SubjectId { get; set; }

    /// <summary>The version of it that was submitted, which the decision is about and nothing else.</summary>
    public int SubjectVersion { get; set; }

    /// <summary>Who wrote it, or null once that account has been deleted.</summary>
    public Guid? AuthorAccountId { get; set; }

    /// <summary>Its title as the author wrote it, so the queue says what the row is about.</summary>
    public required string Title { get; set; }

    /// <summary>
    /// The title reduced to what a duplicate is matched on: case folded, punctuation dropped, spaces collapsed
    /// (<see cref="ModerationTitles.Normalize"/>).
    /// </summary>
    /// <remarks>
    /// Stored rather than computed in the query, because a match has to be an index seek: a comparison the database
    /// works out per row would read the whole queue for every submission.
    /// </remarks>
    public required string NormalizedTitle { get; set; }

    /// <summary>
    /// An earlier item with the same reduced title from a different author, or null.
    /// </summary>
    /// <remarks>
    /// <b>Community's own arithmetic, never a model's.</b> A title match is a comparison of two strings, which is
    /// deterministic domain code and stays that way (<c>.claude/rules/ai.md</c>, "Deterministic work stays
    /// deterministic"); a model asked to guess at duplicates with no library in front of it would be guessing. It is
    /// kept apart from <c>ModerationScores</c> for the same reason: a moderator should be able to tell what the
    /// platform matched from what a model thought.
    /// </remarks>
    public Guid? DuplicateOfItemId { get; set; }

    /// <summary>When the producing service said it was submitted.</summary>
    public DateTimeOffset SubmittedAt { get; set; }

    /// <summary>When the item last entered the queue: its arrival, or a resubmission after changes were asked for.</summary>
    public DateTimeOffset QueuedAt { get; set; }

    /// <summary>One of <see cref="ModerationStates"/>.</summary>
    public required string State { get; set; }

    /// <summary>The decision in force, or null while it is waiting.</summary>
    public string? Decision { get; set; }

    /// <summary>The moderator's words for that decision, or null.</summary>
    public string? Reason { get; set; }

    /// <summary>The moderator, or null before a decision and once their account has been deleted.</summary>
    public Guid? DecidedByAccountId { get; set; }

    /// <summary>When it was decided, or null while it is waiting.</summary>
    public DateTimeOffset? DecidedAt { get; set; }

    /// <summary>
    /// How many <b>people</b> have reported this reading of the thing (CM-13, RP.3.10).
    /// </summary>
    /// <remarks>
    /// <para>
    /// One per reporter, which the reports' own unique index enforces: pressing the button again replaces what was
    /// said rather than raising this. A report is not an item of its own (PC-357) — ten reports of one review are
    /// this figure and ten rows beside it, and the thing stays one thing to judge.
    /// </para>
    /// <para>
    /// It does not fall when a reporter's account is deleted. The reports themselves go with the account, as every
    /// record of having sent something does, and the figure is a fact about the thing: nobody changed their mind
    /// about having objected.
    /// </para>
    /// </remarks>
    public int ReportCount { get; set; }

    /// <summary>Moved by every write; a decision names the version it was read at.</summary>
    public int Version { get; set; }

    /// <summary>Every decision ever taken on this item, oldest first.</summary>
    public ICollection<ModerationDecisionRow> Decisions { get; } = [];

    /// <summary>
    /// What a model found in it, or null in a deployment that has never written one (AI-07, RP.3.4). A reading of
    /// the item; it changes nothing about the item's state.
    /// </summary>
    public ModerationScore? Score { get; set; }
}

/// <summary>
/// One decision a moderator took on one item (RP.3.2): what, why, who and when. Added and never changed — the
/// append-only record a moderator and, when a prompt builds that page, the author read.
/// </summary>
/// <remarks>
/// A separate row rather than the item's own columns because an item can be judged more than once: changes asked
/// for, the author's fix, and a second look. The item carries the decision in force; these carry the history, which
/// a resubmission must not overwrite.
/// </remarks>
internal sealed class ModerationDecisionRow
{
    public Guid Id { get; set; }

    public Guid ItemId { get; set; }

    /// <summary>One of <c>ModerationDecisions</c>.</summary>
    public required string Decision { get; set; }

    /// <summary>The moderator's words, required of a refusal and of a request for changes.</summary>
    public string? Reason { get; set; }

    /// <summary>The moderator, or null once their account has been deleted.</summary>
    public Guid? DecidedByAccountId { get; set; }

    public DateTimeOffset DecidedAt { get; set; }
}
