namespace PantryCooks.Community.Domain.Managers.MadeIts;

/// <summary>The lengths a check-in's columns are bounded by (CM-04, RP.3.8).</summary>
public static class MadeItLengths
{
    /// <summary>
    /// The note a cook writes about how it went. Shorter than a review's words on purpose: a check-in is "I made
    /// this, and here is what happened", and a cook with more to say writes a review.
    /// </summary>
    public const int Note = 1000;

    /// <summary>The fewest characters that are a note at all, once the spaces are trimmed.</summary>
    public const int MinimumNote = 2;
}

/// <summary>What a check-in may carry (CM-04, RP.3.8).</summary>
public static class MadeItBounds
{
    /// <summary>
    /// How many photographs one check-in shows. Enough for the dish and a step or two of it; a moderator reads a
    /// check-in rather than scrolls one, and the gallery shows every cook rather than one cook's album.
    /// </summary>
    public const int MaxPhotos = 4;
}

/// <summary>
/// One cook's "I made it" check-in (CM-04, RP.3.8): that they made the recipe, on a day, with the note and the
/// photographs they chose to show.
/// </summary>
/// <remarks>
/// <para>
/// <b>One per account per recipe per day, enforced by the database</b> — a unique index on
/// (<see cref="RecipeId"/>, <see cref="AuthorAccountId"/>, <see cref="MadeOn"/>). The restriction is therefore a
/// property of the store and not only of the code above it, exactly as "one rating per account per recipe" is
/// (RP.3.7). A cook who makes the recipe again in March gets a second row, so the count is "made it twice" and not
/// "made it once, twice".
/// </para>
/// <para>
/// <b>Published content, not account-owned.</b> The gallery shows every account's check-ins, which a query filter on
/// the caller's own account would hide — the same reason a published recipe and a review are not <c>IAccountOwned</c>
/// (PC-88). The author key is here for the erasure to find the row by.
/// </para>
/// <para>
/// <b>The count and the content are decided separately</b> (PC-336). The check-in counts towards
/// <c>RecipeRatingSummary.MadeItCount</c> from the moment it is written: there is no claim, no link and no abuse in
/// "I made this", so an item queued for it would be a row a moderator could only rubber-stamp, and a cook sees their
/// check-in land. <see cref="Note"/> and the photographs are user-generated content and reach the gallery only when a
/// person has passed them, which is what <see cref="PublishedAt"/> holds.
/// </para>
/// <para>
/// <b>An edit does not unpublish.</b> What a moderator passed stays in the gallery while an edit waits, as a
/// published recipe's page stays stable while a new version is reviewed (RC-11) and a review's words do (PC-325).
/// </para>
/// </remarks>
internal sealed class RecipeMadeIt
{
    /// <summary>Community's own id for the check-in. Version 7, so rows are made in time order.</summary>
    public Guid Id { get; set; }

    /// <summary>The recipe made, as Recipes names it.</summary>
    public Guid RecipeId { get; set; }

    /// <summary>Who made it, or null once that account has been deleted.</summary>
    public Guid? AuthorAccountId { get; set; }

    /// <summary>
    /// The day it was made, in UTC, which is the day part of the uniqueness.
    /// </summary>
    /// <remarks>
    /// A date rather than an instant, because "one a day" is a question about a day and a column the database can be
    /// unique over. UTC rather than the household's zone: a check-in is an account's and Community holds no
    /// household, and a cook who checks in twice either side of their own midnight has made it twice by any clock.
    /// </remarks>
    public DateOnly MadeOn { get; set; }

    /// <summary>The author's latest note, or null for a check-in with none. What the author sees and edits.</summary>
    public string? Note { get; set; }

    /// <summary>
    /// Which reading of the content this is: 0 while there has never been any, and raised only when the note or the
    /// photographs change. It is the version a queue item is about, so a decision names the content it was made about
    /// and a check-in that has moved on since is left alone (PC-263's rule).
    /// </summary>
    public int ContentVersion { get; set; }

    /// <summary>One of <c>MadeItContentStates</c>: where the note and the photographs are.</summary>
    public required string ContentState { get; set; }

    /// <summary>The moderator's words for the state in force, or null.</summary>
    public string? ContentReason { get; set; }

    /// <summary>
    /// The note the gallery shows, or null until one has been passed — which may be an earlier reading of
    /// <see cref="Note"/>.
    /// </summary>
    /// <remarks>
    /// Stored rather than derived, for the reason a review's <c>PublishedBody</c> is (RP.3.7): the author's latest
    /// words are what they see and edit, and the gallery has to keep showing the words a moderator passed while an
    /// edit waits. Without this column a rewrite would empty the card the moment the author started typing.
    /// </remarks>
    public string? PublishedNote { get; set; }

    /// <summary>
    /// Which reading of the content the gallery shows, or null until one has been passed. A row whose
    /// <see cref="ContentVersion"/> is higher has an edit waiting; the gallery still draws this one.
    /// </summary>
    public int? PublishedContentVersion { get; set; }

    /// <summary>When the content first reached the gallery, or null. What the gallery orders by.</summary>
    public DateTimeOffset? PublishedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the check-in or its content last changed.</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Moved by every write; the concurrency token.</summary>
    public int Version { get; set; }

    /// <summary>
    /// The photographs the author has named, in their own order. Every one is a Media asset Community's projection
    /// holds as ready and as this account's (PC-310's rule, applied here).
    /// </summary>
    public ICollection<RecipeMadeItPhoto> Photos { get; } = [];
}

/// <summary>
/// One photograph on a check-in (CM-04, RP.3.8): a Media asset id and the place it holds, never a URL and never a
/// byte (<c>.claude/rules/media.md</c>).
/// </summary>
/// <remarks>
/// <para>
/// Which reading of the content it belongs to is the check-in's, not the photograph's: a photograph added or removed
/// raises the check-in's <see cref="RecipeMadeIt.ContentVersion"/>, and the gallery draws the photographs of the
/// published reading. <see cref="PublishedContentVersion"/> is that reading, copied here when a moderator passes it,
/// so an edit that adds a picture does not put the new picture in the gallery while it waits.
/// </para>
/// <para>
/// The bytes are Media's and the renditions come from Community's own projection of <c>Media.MediaReady</c>: nothing
/// here is drawn from an asset Media has not published as ready.
/// </para>
/// </remarks>
internal sealed class RecipeMadeItPhoto
{
    public Guid Id { get; set; }

    public Guid MadeItId { get; set; }

    /// <summary>Media's asset id.</summary>
    public Guid AssetId { get; set; }

    /// <summary>Where it sits among the check-in's photographs, from 0.</summary>
    public int Position { get; set; }

    /// <summary>
    /// The reading of the content this photograph was passed in, or null while it has never been passed. The gallery
    /// draws only a photograph whose reading is the check-in's published one.
    /// </summary>
    public int? PublishedContentVersion { get; set; }

    public RecipeMadeIt? MadeIt { get; set; }
}

/// <summary>
/// Media's published facts about one ready picture, kept in the <c>community</c> schema as a projection of
/// <c>Media.MediaReady.v1</c> (CM-04, RP.3.8, <c>.claude/rules/services.md</c>, "Communication").
/// </summary>
/// <remarks>
/// <para>
/// Recipes keeps one of these for a recipe's own photographs (RP.1.2); this is Community's, for the photographs on a
/// check-in. It exists for the same two reasons: the gallery's markup — the intrinsic size, the sources and the words
/// beside each picture — has to be in Community's own answer rather than behind a second service's call on the render
/// path (<c>.claude/rules/seo-ssr.md</c>), and naming a picture is checked against it, so the photo pipeline is the
/// only way a picture reaches a check-in.
/// </para>
/// <para>
/// Every field is what Media serves anonymously once an asset is ready. It is published content, but it is still an
/// account's own words about an account's own photograph, so the row carries <see cref="OwnerAccountId"/> and the
/// account's deletion takes it (PC-101's rule). Deliberately <b>not</b> <c>IAccountOwned</c>, for the reason Media's
/// own assets are not (PC-88): a global query filter on the caller's account would hide every photograph from every
/// anonymous recipe page.
/// </para>
/// <para>
/// A projection applies an event only when it is newer than what it holds
/// (<c>.claude/rules/messaging.md</c>, "Consuming"), which <see cref="ObservedAt"/> is for.
/// </para>
/// </remarks>
internal sealed class CommunityPicture
{
    /// <summary>Media's asset id, which is the key: a check-in names this.</summary>
    public Guid AssetId { get; set; }

    /// <summary>Media's version of the asset that was rendered.</summary>
    public Guid AssetVersionId { get; set; }

    /// <summary>
    /// The account that uploaded it, as Media's event names it. Here so the account's deletion can find these rows
    /// and the check-ins that showed them, and so a member shows their own photographs and nobody else's (PC-310's
    /// rule); never read to decide who may <em>see</em> a picture, because a ready picture is public.
    /// </summary>
    public Guid OwnerAccountId { get; set; }

    /// <summary>
    /// What it was uploaded for, as Media recorded it. Community projects the two purposes it draws — a check-in's
    /// <c>review-photo</c> and a profile's <c>profile-photo</c> (RP.3.9) — and each feature reads this to decide
    /// which it may name: a check-in shows a photograph of a dish, and a profile a face.
    /// </summary>
    public string Purpose { get; set; } = string.Empty;

    /// <summary>The oriented original's width: the intrinsic size a page lays out against.</summary>
    public int Width { get; set; }

    public int Height { get; set; }

    /// <summary>What is visible in it, in the uploader's own words, or null when they said nothing.</summary>
    public string? AltText { get; set; }

    public string? RightsHolder { get; set; }

    public string? Attribution { get; set; }

    /// <summary>When Media wrote its renditions.</summary>
    public DateTimeOffset ReadyAt { get; set; }

    /// <summary>The <c>OccurredAt</c> of the event this row was last written from: an older one is ignored.</summary>
    public DateTimeOffset ObservedAt { get; set; }

    public ICollection<CommunityPictureRendition> Renditions { get; } = [];
}

/// <summary>
/// One responsive rendition of a <see cref="CommunityPicture"/>, as Media published it. Community stores no bytes and
/// serves none: the URL is built from Media's own route (<c>MediaRoutes.RenditionUrl</c>).
/// </summary>
internal sealed class CommunityPictureRendition
{
    /// <summary>Media's rendition id, which its URL is built from.</summary>
    public Guid Id { get; set; }

    public Guid AssetId { get; set; }

    /// <summary><c>avif</c>, <c>webp</c> or <c>jpeg</c>, as Media named it.</summary>
    public string Format { get; set; } = string.Empty;

    public string MediaType { get; set; } = string.Empty;

    /// <summary>The <c>srcset</c> width descriptor.</summary>
    public int Width { get; set; }

    /// <summary>Written out so a page can reserve the space before the bytes arrive (NF-06).</summary>
    public int Height { get; set; }

    public long ByteSize { get; set; }

    public CommunityPicture? Picture { get; set; }
}

/// <summary>
/// That an account's pictures have been erased from Community's projection (CM-04, RP.3.8, PC-101's rule). Written
/// when Identity's <c>AccountDeletionRequested</c> arrives, kept afterwards, and read before anything of that account
/// is projected again.
/// </summary>
/// <remarks>
/// <para>
/// Without it the erasure races the messages already in flight. Media publishes <c>MediaReady</c> from its worker,
/// and Identity's deletion reaches Community and Media independently, so a picture of the deleted account can be
/// delivered to Community after Community has swept — and would be projected back, credit line and all, after
/// Identity had been told Community was finished.
/// </para>
/// <para>
/// It is never removed. An account id is never reused, so a tombstone cannot wrongly refuse a later account. It holds
/// the opaque id and an instant: nothing about the person, and nothing about the pictures.
/// </para>
/// </remarks>
internal sealed class CommunityAccountErasure
{
    public Guid AccountId { get; set; }

    public DateTimeOffset ErasedAt { get; set; }
}
