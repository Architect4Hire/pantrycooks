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

    /// <summary>
    /// A contributor's own page (ED-09, RP.4.3): the name a reader sees, the sentence under it, and the address a
    /// byline links to.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It is a kind on this one workflow rather than a record of its own, which is the opposite of the choice RP.4.2
    /// made for a verdict (PC-368) and for the opposite reason: a verdict is a fact about somebody else's page,
    /// while a contributor profile <em>is</em> a page the desk publishes at a URL. So "is this name public?" is the
    /// workflow's own <c>published</c>, and a writer drafts, an editor passes and a publisher publishes a profile as
    /// they do everything else — which is also what stops anybody publishing their own bio, because
    /// <c>approve</c> is refused to a piece's own writer.
    /// </para>
    /// <para>
    /// The row carries the name as its <c>Title</c>, the address as its <c>Slug</c> and the sentence under it as its
    /// <c>Summary</c>: a profile's title really is the person's name. What only a contributor has — the account it
    /// belongs to, where they come from, and their own site — is the body hanging off it, as each kind's body does.
    /// </para>
    /// </remarks>
    public const string Contributor = "contributor";

    public static IReadOnlyList<string> All { get; } = [Article, Menu, Hub, Newsletter, Contributor];

    public static bool IsKnown(string? kind) => kind is not null && All.Contains(kind, StringComparer.Ordinal);

    /// <summary>
    /// The kinds whose body is written at a route of their own, so the desk's generic create does not make one
    /// (ED-09, RP.4.3).
    /// </summary>
    /// <remarks>
    /// A contributor created through <c>POST /api/v1/admin/cms/items</c> would be a profile with no origin and
    /// nobody's name attached to it — a body belonging to nothing, which is the defect a kind that never changes
    /// exists to prevent. The generic route refuses it and names the route that makes one, rather than making a half
    /// a profile. Each later kind with a body of its own joins this list in the change that gives it one.
    /// </remarks>
    public static IReadOnlyList<string> WithTheirOwnRoute { get; } = [Contributor];

    /// <summary>Whether this kind is written at a route of its own rather than the desk's generic create.</summary>
    public static bool HasItsOwnRoute(string? kind) =>
        kind is not null && WithTheirOwnRoute.Contains(kind, StringComparer.Ordinal);
}

/// <summary>
/// What an article is built from (ED-02, RP.4.4): the kinds of block a writer puts one together out of.
/// </summary>
/// <remarks>
/// <para>
/// Published vocabulary, as <see cref="EditorialKinds"/> and <see cref="EditorialStates"/> are: the public read
/// answers a block's kind in these words and the page draws each from the server's word rather than working it out.
/// </para>
/// <para>
/// <b><see cref="Recipe"/> holds a recipe's id and nothing else</b> — not its title, not its rating, not its
/// picture. The card a reader sees is read when the page renders, so there is no column in the <c>editorial</c>
/// schema a stale copy could live in, which is what makes the prompt's restriction structural rather than a rule to
/// remember.
/// </para>
/// <para>
/// A pull quote, a video (ED-03, RP.10.17) and a comparison table are each one more value here and one more branch
/// in one template, not a second body.
/// </para>
/// </remarks>
public static class ArticleBlockKinds
{
    /// <summary>A section heading inside the article: the page draws it as an <c>h2</c>.</summary>
    public const string Heading = "heading";

    /// <summary>One paragraph of prose. The backbone of a guide or a technique piece.</summary>
    public const string Paragraph = "paragraph";

    /// <summary>A list, ordered or not: "what you need", "ten weeknight dinners".</summary>
    public const string List = "list";

    /// <summary>One recipe, drawn as a live card from its id alone.</summary>
    public const string Recipe = "recipe";

    /// <summary>A short aside beside the prose — "Tip: salt it the night before".</summary>
    public const string Note = "note";

    /// <summary>
    /// One product to buy, drawn as an affiliate link with its disclosure, from the link's id alone (GR-09, RP.4.6).
    /// </summary>
    public const string Product = "product";

    public static IReadOnlyList<string> All { get; } = [Heading, Paragraph, List, Recipe, Note, Product];

    public static bool IsKnown(string? kind) => kind is not null && All.Contains(kind, StringComparer.Ordinal);
}

/// <summary>
/// Where a contributor comes from (ED-09, RP.4.3), which is what a reader is told under their name.
/// </summary>
/// <remarks>
/// <para>
/// Published vocabulary, as <see cref="EditorialKinds"/> and <see cref="EditorialStates"/> are: the contributor's
/// public page answers it in this word and the page draws the sentence, so the server says which it is rather than a
/// page working it out from a flag.
/// </para>
/// <para>
/// <see cref="PantryPress"/> is the requirement's own case (ED-09): a creator who publishes on PantryPress can be
/// bylined here, and has no PantryCooks account at all — which is why a contributor is Editorial's own row rather
/// than a cook's profile (CM-08, RP.3.9), and why the account a profile belongs to is optional.
/// </para>
/// </remarks>
public static class ContributorOrigins
{
    /// <summary>PantryCooks' own: a member of the desk, the test kitchen or the staff.</summary>
    public const string Staff = "staff";

    /// <summary>A creator who publishes on PantryPress, credited here with a link to their own site (PF-04).</summary>
    public const string PantryPress = "pantrypress";

    /// <summary>Somebody writing for us who is neither: a guest cook, a freelance writer, a photographer.</summary>
    public const string Guest = "guest";

    public static IReadOnlyList<string> All { get; } = [Staff, PantryPress, Guest];

    public static bool IsKnown(string? origin) => origin is not null && All.Contains(origin, StringComparer.Ordinal);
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
