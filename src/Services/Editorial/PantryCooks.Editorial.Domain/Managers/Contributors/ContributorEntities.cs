using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Managers.Contributors;

/// <summary>What a contributor's own columns are bounded by (ED-09, RP.4.3).</summary>
public static class ContributorLengths
{
    /// <summary>
    /// The contributor's own site, where they have one. Long enough for a real address and short enough that
    /// nothing is hiding in it.
    /// </summary>
    public const int ExternalUrl = 300;
}

/// <summary>What the byline's own rules are bounded by, where the number is the platform's (ED-09, RP.4.3).</summary>
public static class BylinePolicy
{
    /// <summary>
    /// How many contributors one piece may be bylined to. "Words by A, photographs by B, recipe by C" is a real
    /// byline; a list of twelve is a credits roll, which a piece's body can hold once it has one.
    /// </summary>
    public const int MaxContributors = 6;
}

/// <summary>
/// What only a contributor has (ED-09, RP.4.3), hanging off the editorial item that carries their name, their
/// address and the sentence under it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Keyed by the item</b>, so "one profile per contributor page" is the database's rule: the page and the body are
/// one thing, created and read together, and a profile that lost its item would be a bio belonging to nothing.
/// </para>
/// <para>
/// <b>The account is optional, and it is the only account this row knows.</b> A PantryPress creator has no
/// PantryCooks account at all (ED-09), and a staff writer's profile names theirs only because they said it was
/// theirs — the session's account, never a request field (<c>.claude/rules/tenancy.md</c>, "Resolution"). It is not
/// what makes the profile public and it is shown to nobody: it is there so the desk can offer a writer their own
/// byline, and so an account's deletion can find the page.
/// </para>
/// <para>
/// <b>The deletion clears the account and keeps the page</b> (<c>AccountErasure.Anonymize</c>, PC-137's rule), which
/// is the opposite of what a cook's profile does (PC-350). A cook's profile is the person's own page about
/// themselves; this is the desk's published page about a contributor, which the desk answers for — and a byline on a
/// published article is part of the content. The cost is stated in the account-data list: a departed writer's name
/// and bio stay on their masthead page until the desk archives it.
/// </para>
/// </remarks>
internal sealed class EditorialContributor
{
    /// <summary>The editorial item that is this contributor's page. The key.</summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// The PantryCooks account whose contributor this is, or null — a PantryPress creator, a guest, or a profile
    /// whose account has been deleted.
    /// </summary>
    public Guid? AccountId { get; set; }

    /// <summary>One of <c>ContributorOrigins</c>: what a reader is told under their name.</summary>
    public required string Origin { get; set; }

    /// <summary>
    /// Their own site, or null. How a PantryPress creator is credited (PF-04); an absolute <c>http</c> or
    /// <c>https</c> address and nothing else, checked before it is stored.
    /// </summary>
    public string? ExternalUrl { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the body last changed. The item's own version is what a save is taken from.</summary>
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// That a piece carries a contributor's name (ED-09, RP.4.3): one row per contributor on one piece, in the order a
/// reader reads them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Not the same thing as the piece's writer.</b> <c>EditorialItem.WriterAccountId</c> is who worked on it at the
/// desk, which is what the workflow's "a writer moves their own piece" is about; a byline is whose name goes on the
/// published page. A staff editor writing up a PantryPress creator's piece is both at once and neither is the other.
/// </para>
/// <para>
/// <b>The contributor is an editorial item too</b>, of kind <c>contributor</c> — so this table points at the one
/// table twice, and the foreign key on the contributor's side refuses a deletion rather than cascading: a profile
/// taken out from under a published byline would leave a name on a page with nothing behind it. Nothing deletes an
/// editorial item anyway; a page the desk is finished with is archived.
/// </para>
/// </remarks>
internal sealed class EditorialByline
{
    /// <summary>The piece the name is on.</summary>
    public Guid ItemId { get; set; }

    /// <summary>The contributor's page, which is an editorial item of kind <c>contributor</c>.</summary>
    public Guid ContributorItemId { get; set; }

    /// <summary>Where in the byline they come, from 0. Not unique in the database: a save replaces every row.</summary>
    public int Position { get; set; }
}

/// <summary>
/// What a contributor's own site may be (ED-09, RP.4.3): an absolute <c>http</c> or <c>https</c> address, and
/// nothing a reader's browser would do something else with.
/// </summary>
/// <remarks>
/// Checked rather than trusted, because the desk types it and a published page links to it: a <c>javascript:</c> or
/// <c>data:</c> address in a link on a public page is a script on that page. The page itself links it with
/// <c>rel="nofollow noopener"</c> — this is the half that belongs to the server.
/// </remarks>
internal static class ContributorUrls
{
    /// <summary>
    /// <paramref name="url"/> as the column holds it, or null when it is not an address of a kind the desk links.
    /// </summary>
    public static string? Read(string? url)
    {
        var trimmed = EditorialFields.Trimmed(url);

        if (trimmed is null || trimmed.Length > ContributorLengths.ExternalUrl)
        {
            return null;
        }

        return Uri.TryCreate(trimmed, UriKind.Absolute, out var parsed)
            && (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps)
            && !string.IsNullOrEmpty(parsed.Host)
            ? trimmed
            : null;
    }

    /// <summary>Whether the caller said anything at all about a site.</summary>
    public static bool WasGiven(string? url) => EditorialFields.Trimmed(url) is not null;
}
