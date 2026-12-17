using System.Globalization;

namespace PantryCooks.Community.Domain.Managers.Profiles;

/// <summary>The lengths a profile's columns are bounded by (CM-08, RP.3.9).</summary>
public static class ProfileLengths
{
    /// <summary>
    /// The handle a profile's address is read by. Long enough for a name and a word, short enough to read aloud and
    /// to fit in a URL a cook types.
    /// </summary>
    public const int Handle = 30;

    /// <summary>The fewest characters a handle may be: shorter than this is not a name, it is an initial.</summary>
    public const int MinimumHandle = 3;

    /// <summary>
    /// The name a stranger reads. Identity's own is 100 (<c>AccountPolicy.DisplayNameMaxLength</c>); a public name
    /// is shorter on purpose, because it sits in a byline beside a review and under a card.
    /// </summary>
    public const int DisplayName = 50;

    /// <summary>The fewest characters a display name may be, once the spaces are trimmed.</summary>
    public const int MinimumDisplayName = 2;

    /// <summary>
    /// The sentence or two under the name. One paragraph: it is the page head's lede, which is a sentence or two by
    /// the design system's own definition, and a cook with a life story to tell writes it in a recipe's notes.
    /// </summary>
    public const int Bio = 280;
}

/// <summary>
/// One cook's public profile (CM-08, RP.3.9): the name they chose to be known by, the sentence under it, the picture
/// beside it, and the handle its page is read by.
/// </summary>
/// <remarks>
/// <para>
/// <b>One row per account, which the database enforces</b> — a unique index on <see cref="AccountId"/>. A person has
/// one public face here, as they have one rating per recipe (RP.3.7).
/// </para>
/// <para>
/// <b>The name is Community's, not Identity's.</b> Identity's <c>DisplayName</c> is what the app greets the account
/// by and has never been public anywhere (PC-181); this is what the account chose to show strangers, which is the
/// whole of what "only what the account chose to make public is shown" means for a name. Community therefore needs
/// no projection of Identity's accounts and no event of Identity's, and an account with no row here has no public
/// face at all.
/// </para>
/// <para>
/// <b>Published content, not account-owned.</b> A public page shows it to everyone, which a query filter on the
/// caller's own account would hide — the same reason a published recipe, a review and a check-in are not
/// <c>IAccountOwned</c> (PC-88). The account key is the identity of the row rather than a filter, and the account's
/// deletion <b>deletes</b> it: a profile is the person, and a profile whose person is gone is a page nobody can
/// correct, answer for or take down (unlike a review, which is content the recipe keeps, PC-334).
/// </para>
/// <para>
/// <b>Nothing of it is public until a moderator has passed a reading</b> (the owner's decision for RP.3.9). What is
/// published is held in the <c>Published*</c> columns beside the author's latest, exactly as a review's
/// <c>PublishedBody</c> and a check-in's <c>PublishedNote</c> are, so an edit never empties a passed page while the
/// new reading waits (RC-11's rule, PC-325, PC-341).
/// </para>
/// </remarks>
internal sealed class CommunityProfile
{
    /// <summary>Community's own id for the profile. Version 7, so rows are made in time order.</summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Whose it is. Never null: a profile with no account is a page nobody owns, so the account's deletion deletes
    /// the row rather than clearing this.
    /// </summary>
    public Guid AccountId { get; set; }

    /// <summary>
    /// The handle its public address is read by, lower case (<see cref="ProfileHandles"/>).
    /// </summary>
    /// <remarks>
    /// Chosen when the profile is first written and fixed afterwards (the owner's decision for RP.3.9): it is the
    /// address strangers link to, so there is no retired handle to redirect from and no link to a cook that breaks.
    /// Stored lower case, so uniqueness holds under any collation rather than only a case-insensitive one.
    /// </remarks>
    public required string Handle { get; set; }

    /// <summary>The name as its owner last wrote it. What they see and edit.</summary>
    public required string DisplayName { get; set; }

    /// <summary>The sentence under it as its owner last wrote it, or null.</summary>
    public string? Bio { get; set; }

    /// <summary>
    /// The Media asset id of the picture its owner last chose, or null. Never a URL and never a byte
    /// (<c>.claude/rules/media.md</c>): a picture is named here only when Community's own projection holds it as
    /// ready, as this account's own, and as a <c>profile-photo</c> (PC-310's rule).
    /// </summary>
    public Guid? PictureAssetId { get; set; }

    /// <summary>
    /// Which reading of the card this is: 1 for the first, raised only when the name, the bio or the picture change.
    /// It is the version a queue item is about, so a decision names the reading it was made about and a profile that
    /// has moved on since is left alone (PC-263's rule).
    /// </summary>
    public int ContentVersion { get; set; }

    /// <summary>One of <c>ProfileContentStates</c>: where the card is.</summary>
    public required string ContentState { get; set; }

    /// <summary>
    /// One of <c>ProfileVisibilities</c>: whether there is a public page at all (CM-13, RP.3.10).
    /// </summary>
    /// <remarks>
    /// <b>Beside the card rather than part of it.</b> It is not in <see cref="ContentVersion"/>, so turning a
    /// profile private and public again writes no queue item and spends nothing: a moderator judged the name, the
    /// sentence and the face, and none of them changed. Private means there is no page — the handle answers 404 —
    /// and what a private cook still shows is their display name beside the content they made public
    /// (<c>.claude/rules/community.md</c>, PC-355).
    /// </remarks>
    public required string Visibility { get; set; }

    /// <summary>The moderator's words for the state in force, or null.</summary>
    public string? ContentReason { get; set; }

    /// <summary>The name the public reads, or null until a reading has been passed.</summary>
    public string? PublishedDisplayName { get; set; }

    /// <summary>The bio the public reads, or null.</summary>
    public string? PublishedBio { get; set; }

    /// <summary>The picture the public sees, or null.</summary>
    public Guid? PublishedPictureAssetId { get; set; }

    /// <summary>Which reading the public page shows, or null until one has been passed.</summary>
    public int? PublishedContentVersion { get; set; }

    /// <summary>When the profile first became public, or null. What "sharing here since" reads from.</summary>
    public DateTimeOffset? PublishedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the profile last changed.</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Moved by every write; the concurrency token.</summary>
    public int Version { get; set; }
}

/// <summary>
/// That an account sent a reading of its profile to be judged (CM-08, RP.3.9): one append-only row per send, which
/// is what the daily allowance is counted from.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a row rather than the queue's own.</b> A profile is one subject, and a new reading withdraws the one
/// waiting (PC-335's rule), so the queue holds at most one row for it however many times its owner rewrote the name
/// today — and an allowance counted from the queue would never bite. This is <c>recipes.RecipeSubmissions</c>'s
/// reasoning exactly (PC-307): a recipe returned and sent again reaches the queue twice and is one row in
/// <c>Recipes</c>, so what has been <em>sent</em> is counted where sending is recorded.
/// </para>
/// <para>
/// It holds the account, the profile and the instant: nothing of the card itself, which the queue and the profile
/// hold between them. The account's deletion takes these rows with the profile.
/// </para>
/// </remarks>
internal sealed class ProfileEdit
{
    /// <summary>Version 7, so rows are made in time order.</summary>
    public Guid Id { get; set; }

    public Guid ProfileId { get; set; }

    /// <summary>Whose send it was. Never null: the row goes with the account.</summary>
    public Guid AccountId { get; set; }

    /// <summary>When the reading was sent.</summary>
    public DateTimeOffset SentAt { get; set; }
}

/// <summary>
/// What a handle may be (CM-08, RP.3.9): the characters a public address is made of, and the words no account may
/// take.
/// </summary>
/// <remarks>
/// Lower-case letters, digits and single hyphens, as a recipe's slug is (<c>RecipeSlugs</c>), because it is the same
/// kind of thing: a word in a URL that a person reads out and types. A handle is never derived from an email address
/// or from Identity's display name — the account types the one it wants shown.
/// </remarks>
internal static class ProfileHandles
{
    /// <summary>
    /// Paths under <c>/profiles/</c> and words a stranger would read as the platform's own rather than a person's.
    /// Refused so no profile can impersonate PantryCooks or take an address a later route needs.
    /// </summary>
    private static readonly HashSet<string> Reserved = new(StringComparer.Ordinal)
    {
        "me", "admin", "administrator", "moderator", "moderators", "editor", "editors", "staff", "support",
        "pantrycooks", "pantry-cooks", "pantrypress", "creatorpantry", "test-kitchen", "testkitchen", "official",
        "new", "edit", "settings", "search", "about", "help", "api", "app", "www", "null", "undefined",
    };

    /// <summary>
    /// <paramref name="handle"/> folded to what the column holds — trimmed and lower cased — or null when it is not
    /// a handle at all.
    /// </summary>
    /// <remarks>
    /// A handle typed with capitals is <b>folded</b>, not refused: <c>Sam-Cooks</c> and <c>sam-cooks</c> are one
    /// address, and a cook who typed their own name with a capital has not made a mistake. What is refused is a
    /// character a handle is not made of, because that would change the address rather than its case.
    /// </remarks>
    public static string? Read(string? handle)
    {
        var folded = handle?.Trim().ToLowerInvariant();

        return folded is not null && IsWellFormed(folded) ? folded : null;
    }

    /// <summary>Whether a folded handle is made of the characters a handle is made of.</summary>
    public static bool IsWellFormed(string handle)
    {
        if (handle is null
            || handle.Length < ProfileLengths.MinimumHandle
            || handle.Length > ProfileLengths.Handle
            || handle[0] == '-'
            || handle[^1] == '-')
        {
            return false;
        }

        for (var at = 0; at < handle.Length; at++)
        {
            var character = handle[at];
            var allowed = (character >= 'a' && character <= 'z')
                || (character >= '0' && character <= '9')
                || character == '-';

            if (!allowed || (character == '-' && at > 0 && handle[at - 1] == '-'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether this is a word no account may take.</summary>
    public static bool IsReserved(string handle) => Reserved.Contains(handle);
}

/// <summary>How many rows one page of a profile's own sections holds (CM-08, RP.3.9).</summary>
internal static class ProfilePaging
{
    /// <summary>The recipes and the gallery: a card each, so a grid of them fills its rows.</summary>
    public const int DefaultPageSize = 12;

    /// <summary>The reviews: longer rows, read down rather than across.</summary>
    public const int DefaultReviewPageSize = 10;

    public const int MaxPageSize = 48;
}

/// <summary>
/// Where a page of one of a profile's sections ended, opaque to the caller: the instant and the id it ended on, in
/// ticks, as the gallery's own cursor is written (<c>MadeItCursor</c>).
/// </summary>
internal static class ProfileCursor
{
    public static string Write(DateTimeOffset at, Guid id) =>
        string.Create(CultureInfo.InvariantCulture, $"{at.UtcTicks}.{id:N}");

    public static (DateTimeOffset At, Guid Id)? Read(string cursor)
    {
        var parts = cursor.Split('.');

        return parts.Length == 2
            && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            && ticks >= DateTimeOffset.MinValue.UtcTicks && ticks <= DateTimeOffset.MaxValue.UtcTicks
            && Guid.TryParseExact(parts[1], "N", out var id)
            ? (new DateTimeOffset(ticks, TimeSpan.Zero), id)
            : null;
    }
}
