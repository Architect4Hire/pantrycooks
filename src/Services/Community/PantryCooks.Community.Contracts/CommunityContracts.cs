using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Community.Contracts;

/// <summary>The Community service's names, as the rest of the platform refers to it.</summary>
public static class CommunityService
{
    /// <summary>Its token audience, schema, topic prefix and Aspire resource prefix.</summary>
    public const string Name = "community";
}

/// <summary>
/// What kind of thing a moderation item is about (RP.3.2, AD-02). Published vocabulary rather than Community's
/// private codes: the owning service reads the kind off <see cref="ModerationDecidedV1"/> to know whether a decision
/// is one of its own to act on.
/// </summary>
/// <remarks>
/// One queue holds all six (<c>.claude/rules/community.md</c>, "Moderation"). <see cref="RecipeSubmission"/> is
/// Recipes', queued by event; <see cref="Review"/> (RP.3.7), <see cref="MadeIt"/> (RP.3.8) and
/// <see cref="Profile"/> (RP.3.9) are Community's own, queued in the transaction that writes the thing.
/// <see cref="Photo"/> and <see cref="Report"/> have no producer: a photograph is judged with the check-in it is on
/// rather than one item per picture (RP.3.8, PC-337), so <see cref="Photo"/> awaits a prompt that needs a decision
/// about one picture alone — a profile's picture is judged with the name and the bio beside it, for the same reason
/// — and a report puts the thing it is about <em>back in the queue</em> rather than becoming an item of its own
/// (CM-13, RP.3.10, PC-357), so ten reports of one review are one item with ten reasons.
/// </remarks>
public static class ModerationKinds
{
    /// <summary>A recipe an account submitted, which Recipes publishes or hides on the decision.</summary>
    public const string RecipeSubmission = "recipe-submission";

    /// <summary>A written review of a recipe (RP.3.7).</summary>
    public const string Review = "review";

    /// <summary>
    /// One cook's "I made it" check-in with what it shows (CM-04, RP.3.8): its note and its photographs, judged
    /// together in one decision, because that is what a moderator reads. The check-in itself is never judged — it
    /// counts the moment it is written, as a star does (PC-336).
    /// </summary>
    public const string MadeIt = "made-it";

    /// <summary>
    /// One cook's public profile (CM-08, RP.3.9): the display name, the bio and the picture, judged together in one
    /// decision, because that is what a stranger reads as one thing and because a name is as public as a sentence.
    /// Until a reading has been passed there is no public page, so this is the one kind of Community's own whose
    /// subject has nothing public at all while it waits.
    /// </summary>
    public const string Profile = "profile";

    /// <summary>A photograph judged on its own. No producer yet (RP.3.8, PC-337).</summary>
    public const string Photo = "photo";

    /// <summary>
    /// A report judged on its own. <b>No producer</b> (CM-13, RP.3.10, PC-357).
    /// </summary>
    /// <remarks>
    /// A member's report re-queues the thing it is about — the review, the check-in or the profile keeps its own
    /// kind, its own author and its own apply path, and the reports are rows beside it. An item of this kind would
    /// have to invert what <see cref="ModerationDecisions.Approved"/> means, because approving a report is refusing
    /// the content; and it would make ten reports of one review ten things to judge. Kept in the vocabulary because
    /// a consumer reads it off <see cref="ModerationDecidedV1"/> and must ignore a kind it does not handle.
    /// </remarks>
    public const string Report = "report";

    public static IReadOnlyList<string> All { get; } = [RecipeSubmission, Review, MadeIt, Profile, Photo, Report];
}

/// <summary>
/// What a moderator decided about one item (RP.3.2, AD-02). A person's decision, always: AI scoring orders and flags
/// the queue and never publishes or removes anything (<c>.claude/rules/community.md</c>, "Moderation").
/// </summary>
public static class ModerationDecisions
{
    /// <summary>It may be public. The owning service publishes it.</summary>
    public const string Approved = "approved";

    /// <summary>It may not. The owning service takes it down, or keeps it unpublished.</summary>
    public const string Rejected = "rejected";

    /// <summary>Back to its author to change, with the moderator's words. Nothing becomes public.</summary>
    public const string ChangesRequested = "changes-requested";

    public static IReadOnlyList<string> All { get; } = [Approved, Rejected, ChangesRequested];
}

/// <summary>
/// A moderator has decided about one queued item (RP.3.2, AD-02): the one message that moves user-generated content
/// into or out of the public. The service that owns the thing acts on it — <b>only</b> the owning service changes its
/// own item's visibility (<c>.claude/rules/community.md</c>, "Moderation") — and Community never writes another
/// service's data.
/// </summary>
/// <remarks>
/// <para>
/// <b>Neither the reason nor the author is here.</b> A consumer needs to know what was decided, not why and not by
/// whom it was written: the moderator's words are the item's, read from Community by the moderators and, when a
/// prompt builds that page, by the author; and the service that owns the thing already holds its author
/// (<c>.claude/rules/messaging.md</c>, "Envelope": ids and the facts consumers need). Carrying the words would put
/// the same sentence in two schemas, and carrying the account would send an id nothing reads.
/// </para>
/// <para>
/// Published to <c>community-events</c> through Community's outbox, in the transaction that writes the decision, so
/// the record and the message commit together. A consumer is idempotent: deciding the same item twice is refused by
/// Community, and a redelivery is recognised by the inbox.
/// </para>
/// </remarks>
/// <param name="ItemId">The queued item, which is Community's own id for it.</param>
/// <param name="Kind">One of <see cref="ModerationKinds"/>.</param>
/// <param name="SubjectService">The service that owns the thing judged, as that service names itself.</param>
/// <param name="SubjectId">That service's id for it.</param>
/// <param name="SubjectVersion">
/// The version of the thing the moderator read, so the owning service refuses a decision about something that has
/// changed since.
/// </param>
/// <param name="Decision">One of <see cref="ModerationDecisions"/>.</param>
/// <param name="DecidedAt">When the decision was recorded.</param>
[IntegrationEvent("Community.ModerationDecided", 1)]
public sealed record ModerationDecidedV1(
    Guid ItemId,
    string Kind,
    string SubjectService,
    Guid SubjectId,
    int SubjectVersion,
    string Decision,
    DateTimeOffset DecidedAt) : IIntegrationEvent;

/// <summary>
/// Community has erased everything it held about an account (<c>.claude/rules/tenancy.md</c>, "Ownership across
/// services"). One of the answers Identity waits for before an account's deletion is complete (PC-53).
/// </summary>
/// <remarks>
/// <para>
/// What Community holds about a person is who wrote the thing in the queue and who decided about it. Both are
/// cleared and both rows stay: a queue item is the record of a moderation decision, and an audit of what was decided
/// outlives the people in it (<c>AccountErasure.Anonymize</c>).
/// </para>
/// <para>
/// An account that never submitted anything still answers. Identity is owed a reply from every participating
/// service, and "nothing to erase" is a complete answer.
/// </para>
/// </remarks>
/// <param name="AccountId">The account that was erased.</param>
/// <param name="ErasedAt">When Community finished erasing it.</param>
[IntegrationEvent("Community.AccountDataErased", 1)]
public sealed record AccountDataErasedV1(string AccountId, DateTimeOffset ErasedAt)
    : IIntegrationEvent, IAccountMessage;
