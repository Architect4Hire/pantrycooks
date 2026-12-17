using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Editorial.Contracts;

/// <summary>The Editorial service's names, as the rest of the platform refers to it.</summary>
public static class EditorialService
{
    /// <summary>Its token audience, schema, topic prefix and Aspire resource prefix.</summary>
    public const string Name = "editorial";
}

/// <summary>
/// What kind of thing the editorial desk is working on (AD-01, RP.4.1). Published vocabulary, because the service
/// that owns each kind's public page reads it off Editorial's events once those exist.
/// </summary>
/// <remarks>
/// <para>
/// RP.4.1 owns the <em>workflow</em> and nothing else: one row carries what every kind has — a title, a slug, a
/// summary, its writer, its state and its schedule — and the body of each kind arrives with its own prompt.
/// <see cref="Article"/> is RP.4.4's, <see cref="Menu"/> RP.10.18's, <see cref="Hub"/> RP.10.19's and
/// <see cref="Newsletter"/> RP.10.20's. Until then a piece of any kind can be written, reviewed, scheduled and
/// published, and what it holds is its own head and no more.
/// </para>
/// <para>
/// A kind is set by the route that creates the piece and never changes: the body that will hang off it is the
/// kind's own, so a piece that changed kind would be a body belonging to nothing.
/// </para>
/// </remarks>
public static class EditorialKinds
{
    /// <summary>A guide, a roundup, a technique piece or an ingredient deep dive (ED-02, RP.4.4).</summary>
    public const string Article = "article";

    /// <summary>A curated menu (ED-04, RP.10.18).</summary>
    public const string Menu = "menu";

    /// <summary>A seasonal hub's landing copy (ED-05, RP.10.19).</summary>
    public const string Hub = "hub";

    /// <summary>One issue of the newsletter (ED-10, RP.10.20).</summary>
    public const string Newsletter = "newsletter";

    public static IReadOnlyList<string> All { get; } = [Article, Menu, Hub, Newsletter];

    public static bool IsKnown(string? kind) => kind is not null && All.Contains(kind, StringComparer.Ordinal);
}

/// <summary>
/// Where a piece is in the editorial workflow (AD-01, RP.4.1, <c>.claude/rules/community.md</c>, "Editorial"):
/// <c>Draft → InReview → Approved → Scheduled → Published → Archived</c>.
/// </summary>
/// <remarks>
/// <para>
/// Published vocabulary rather than Editorial's private codes, for the same reason <c>ModerationKinds</c> is: a
/// consumer of Editorial's publications reads a state off the wire, and the desk's own pages are drawn from the
/// server's word rather than from a mapping each page keeps.
/// </para>
/// <para>
/// <see cref="Archived"/> is where a piece stops. RP.4.1 ships no transition out of it: taking something back out of
/// the archive is a new piece's job, or a prompt's that needs it, and a state machine with a loop in it would be a
/// published URL that could quietly become a draft again.
/// </para>
/// </remarks>
public static class EditorialStates
{
    /// <summary>Being written. The only state in which a piece's own fields may be changed.</summary>
    public const string Draft = "draft";

    /// <summary>With an editor.</summary>
    public const string InReview = "in-review";

    /// <summary>An editor has passed it. It may be scheduled or published.</summary>
    public const string Approved = "approved";

    /// <summary>Approved, with an instant to go live at, which the Worker publishes it at.</summary>
    public const string Scheduled = "scheduled";

    /// <summary>Public.</summary>
    public const string Published = "published";

    /// <summary>Taken out of the public and kept. Terminal.</summary>
    public const string Archived = "archived";

    public static IReadOnlyList<string> All { get; } =
        [Draft, InReview, Approved, Scheduled, Published, Archived];

    public static bool IsKnown(string? state) => state is not null && All.Contains(state, StringComparer.Ordinal);
}

/// <summary>
/// Editorial has erased everything it held about an account (<c>.claude/rules/tenancy.md</c>, "Ownership across
/// services"). One of the answers Identity waits for before an account's deletion is complete (PC-53).
/// </summary>
/// <remarks>
/// <para>
/// What Editorial holds about a person is who wrote each piece and who took each recorded action on it. Both are
/// cleared and both rows stay (<c>AccountErasure.Anonymize</c>): a published article is content the site keeps and
/// it loses its byline, exactly as a recipe does when its author leaves (PC-137), and the audit of what the desk did
/// outlives the people in it.
/// </para>
/// <para>
/// An account that never wrote anything still answers. Identity is owed a reply from every participating service,
/// and "nothing to erase" is a complete answer.
/// </para>
/// </remarks>
/// <param name="AccountId">The account that was erased.</param>
/// <param name="ErasedAt">When Editorial finished erasing it.</param>
[IntegrationEvent("Editorial.AccountDataErased", 1)]
public sealed record AccountDataErasedV1(string AccountId, DateTimeOffset ErasedAt)
    : IIntegrationEvent, IAccountMessage;
