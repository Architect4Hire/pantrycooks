using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Managers.Contributors;

/// <summary>
/// What a contributor's page is created as (ED-09, RP.4.3). HTTP input; its kind is the route's and never a field,
/// as every piece's is.
/// </summary>
/// <param name="Name">The name a reader sees, which is the piece's title.</param>
/// <param name="Slug">The address a byline links to. The desk chooses it; a taken one is refused.</param>
/// <param name="Bio">The sentence or two under the name, or null.</param>
/// <param name="Origin">One of <c>ContributorOrigins</c>.</param>
/// <param name="ExternalUrl">Their own site, or null.</param>
/// <param name="Mine">
/// Whether this is the caller's own byline. True links the profile to <b>the session's account</b> and nothing else:
/// an account id is never read from a request (<c>.claude/rules/tenancy.md</c>), so the desk cannot point a profile
/// at somebody else's account.
/// </param>
public sealed record CreateContributorViewModel(
    string? Name, string? Slug, string? Bio, string? Origin, string? ExternalUrl, bool? Mine);

/// <summary>
/// What a contributor's page is saved as: a replace, from the version the caller read it at (ED-09, RP.4.3).
/// </summary>
/// <param name="Version">The <c>version</c> the caller last read.</param>
/// <param name="Name">The name a reader sees.</param>
/// <param name="Slug">The address, or null to keep the current one — an omission must not destroy a URL (PC-116).</param>
/// <param name="Bio">The sentence under the name, or null to clear it.</param>
/// <param name="Origin">One of <c>ContributorOrigins</c>.</param>
/// <param name="ExternalUrl">Their own site, or null to clear it.</param>
/// <param name="Mine">
/// True claims the profile for the session's account, false lets it go, and null leaves whatever it holds alone —
/// which is what a save that is only about the words sends.
/// </param>
public sealed record SaveContributorViewModel(
    int Version, string? Name, string? Slug, string? Bio, string? Origin, string? ExternalUrl, bool? Mine);

/// <summary>
/// One contributor as the desk reads them (ED-09, RP.4.3): the piece their page is, and what only a contributor has.
/// </summary>
/// <remarks>
/// The piece carries the name as its <c>title</c>, the address as its <c>slug</c>, the bio as its <c>summary</c> and
/// — because a contributor's page is a piece of editorial content like any other — the state it is in, what this
/// caller may do to it next and whether they may change it, all worked out by the server (PC-363).
/// </remarks>
/// <param name="Item">The piece the profile is.</param>
/// <param name="Origin">One of <c>ContributorOrigins</c>.</param>
/// <param name="ExternalUrl">Their own site, or null.</param>
/// <param name="Mine">Whether this profile is the caller's own byline.</param>
/// <param name="Claimed">
/// Whether any account holds it at all, which is how the desk tells "nobody's, like every PantryPress creator's"
/// from "somebody else's". Never whose: a profile names one account and shows it to no one.
/// </param>
public sealed record ContributorServiceModel(
    EditorialItemServiceModel Item, string Origin, string? ExternalUrl, bool Mine, bool Claimed);

/// <summary>One page of the desk's contributors, newest change first.</summary>
/// <param name="Contributors">The page.</param>
/// <param name="NextCursor">Where to read on, or null at the end.</param>
public sealed record ContributorDeskServiceModel(
    IReadOnlyList<ContributorServiceModel> Contributors, string? NextCursor);

/// <summary>
/// A contributor's public page (ED-09, RP.4.3), which exists only while the desk has published it.
/// </summary>
/// <remarks>
/// <para>
/// Everything here is what a reader is told and nothing else: no account, no state, no version, and no word about
/// whether a profile that is not published exists at all — a draft, a piece in review, an approved one and an
/// archived one all answer the same 404, as a draft recipe and a private profile do
/// (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </para>
/// <para>
/// <b>No list of their work.</b> A contributor's published pieces have no public page of their own until an
/// article's arrives (ED-02, RP.4.4), and a list of titles nobody can open is worse than an area that says what is
/// coming — RP.3.9's answer for collections and badges.
/// </para>
/// </remarks>
/// <param name="Slug">The address this page is read at.</param>
/// <param name="Name">The name a reader sees. Untrusted text, as everything the desk types is.</param>
/// <param name="Bio">The sentence or two under it, or null.</param>
/// <param name="Origin">One of <c>ContributorOrigins</c>: what a reader is told under the name.</param>
/// <param name="ExternalUrl">Their own site, or null.</param>
/// <param name="PublishedAt">When the page first went live.</param>
public sealed record ContributorPageServiceModel(
    string Slug,
    string Name,
    string? Bio,
    string Origin,
    string? ExternalUrl,
    DateTimeOffset? PublishedAt);

/// <summary>
/// One name under a piece's title (ED-09, RP.4.3): who a reader is told wrote it, and whether that name is a link.
/// </summary>
/// <remarks>
/// <para>
/// <b>A byline links to a profile only when it is public</b> — the prompt's own restriction, and the rule
/// <c>.claude/rules/community.md</c> states for the editorial desk. <see cref="Linked"/> is false for every
/// contributor whose page the desk has not published: a draft profile, one in review, one approved and waiting for a
/// publisher, and one archived. The name still shows, because the desk put it there; there is simply nothing to
/// visit. The server says so, rather than a page working it out from a state (<c>.claude/rules/frontend.md</c>) —
/// which is exactly how a cook's byline carries <c>linked</c> for a private profile (PC-355).
/// </para>
/// <para>
/// <b>And no picture</b>, for PC-348's reason: <c>pc-avatar</c> draws initials, and a list of pieces does not carry
/// a projection's renditions once per name for a 36-pixel circle.
/// </para>
/// </remarks>
/// <param name="Id">The contributor's own page, as the desk names it. The desk's byline picker reads it.</param>
/// <param name="Slug">The address their page is read at, whether or not it is public.</param>
/// <param name="Name">The name as the desk wrote it.</param>
/// <param name="Linked">Whether that name is a link: true only where the desk has published the profile.</param>
public sealed record ContributorBylineServiceModel(Guid Id, string Slug, string Name, bool Linked);

/// <summary>How a contributor's routes refuse (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public static class ContributorErrorCodes
{
    /// <summary>
    /// There is no contributor there. On the desk: no piece of that id, or one that is not a contributor's page. On
    /// the public route: that too, and every profile the desk has not published — one answer, so the address cannot
    /// be used to find out that somebody's profile is waiting or was turned down.
    /// </summary>
    public const string NotFound = "editorial.contributor.not_found";

    /// <summary>
    /// The profile itself cannot be written: a name, an address, a bio, an origin or a site the desk cannot hold.
    /// </summary>
    public const string Invalid = "editorial.contributor.invalid";
}

/// <summary>
/// One row of a piece's byline as the database answers it (ED-09, RP.4.3): the contributor's page, where in the
/// byline they come, and what the desk last wrote on that page.
/// </summary>
/// <remarks>
/// A domain model rather than a ServiceModel: it carries the contributor item's <see cref="State"/>, which decides
/// whether the name is a link and which no caller is ever shown. The Business turns it into the byline a reader
/// gets.
/// </remarks>
/// <param name="ItemId">The piece the name is on.</param>
/// <param name="ContributorItemId">The contributor's page.</param>
/// <param name="Position">Where in the byline they come, from 0.</param>
/// <param name="Slug">The address the page is read at.</param>
/// <param name="Name">The name the desk wrote on it.</param>
/// <param name="State">One of <c>EditorialStates</c>: where that page is in the workflow.</param>
internal sealed record BylineRow(
    Guid ItemId, Guid ContributorItemId, int Position, string Slug, string Name, string State);

/// <summary>One contributor as the database answers them: the piece their page is, and the body hanging off it.</summary>
internal sealed record ContributorRow(EditorialItem Item, EditorialContributor Body);
