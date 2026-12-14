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

    /// <summary>Moved by every write; a decision names the version it was read at.</summary>
    public int Version { get; set; }

    /// <summary>Every decision ever taken on this item, oldest first.</summary>
    public ICollection<ModerationDecisionRow> Decisions { get; } = [];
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
