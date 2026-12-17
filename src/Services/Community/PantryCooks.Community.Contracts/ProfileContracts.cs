namespace PantryCooks.Community.Contracts;

/// <summary>
/// Where a profile's own card is (CM-08, RP.3.9): the display name, the bio and the picture, which are judged
/// together as one reading.
/// </summary>
/// <remarks>
/// <para>
/// Published vocabulary, for the same reason <see cref="ReviewBodyStates"/> and <see cref="MadeItContentStates"/>
/// are: the state is what the account's own read answers and what the editor draws its "With the moderators" from. A
/// page reasons about no state the server did not name.
/// </para>
/// <para>
/// <b>Until a reading has been passed there is no public page at all.</b> A profile is the one thing on PantryCooks
/// whose every part is user-written — the name a stranger reads, the sentence under it and the face beside it — so
/// there is nothing in it that may be shown while a person has not read it
/// (<c>.claude/rules/community.md</c>, "Moderation", the owner's decision for RP.3.9). That is unlike a rating, whose
/// stars count at once (PC-322), and unlike a check-in, which counts at once (PC-336): in both, the part that waits
/// sits beside a part that is a fact about a recipe. A profile has no such part.
/// </para>
/// </remarks>
public static class ProfileContentStates
{
    /// <summary>Written and waiting for a moderator. Nothing of it is public.</summary>
    public const string Pending = "pending";

    /// <summary>A moderator passed it; it is what the public page shows.</summary>
    public const string Published = "published";

    /// <summary>A moderator refused it, with a reason its owner is shown. There is no public page.</summary>
    public const string Rejected = "rejected";

    /// <summary>A moderator asked for changes, with words about what to change.</summary>
    public const string ChangesRequested = "changes-requested";

    public static IReadOnlyList<string> All { get; } = [Pending, Published, Rejected, ChangesRequested];
}

/// <summary>
/// Whether a cook's profile has a public page (CM-13, RP.3.10).
/// </summary>
/// <remarks>
/// <para>
/// Published vocabulary, as <see cref="ProfileContentStates"/> is, because it is what the account's own read answers
/// and what its editor draws a switch from. A page reasons about no state the server did not name.
/// </para>
/// <para>
/// <b>Visibility is not moderation.</b> A card is judged once, by a person, whatever its owner later does with this:
/// turning a profile private hides a page a moderator passed, and turning it public again shows that same passed
/// reading. So a change here writes no queue item and costs nothing against the daily allowance — there is nothing
/// new for anybody to read.
/// </para>
/// <para>
/// <b>Private means there is no page</b> (<c>.claude/rules/tenancy.md</c>, "Resolution", and
/// <c>.claude/rules/auth.md</c>: a private profile returns 404 to anyone who may not see it). What a private cook
/// still shows is their display name, on the reviews and check-ins they have made public — without a link, because
/// there is nothing to visit (PC-355).
/// </para>
/// </remarks>
public static class ProfileVisibilities
{
    /// <summary>Anyone may read the page. The default, and what every profile was before RP.3.10.</summary>
    public const string Public = "public";

    /// <summary>There is no page. Only the display name is shown, beside content its owner made public.</summary>
    public const string Private = "private";

    public static IReadOnlyList<string> All { get; } = [Public, Private];

    /// <summary>Whether <paramref name="visibility"/> is one of the two.</summary>
    public static bool IsKnown(string? visibility) =>
        visibility is not null && All.Contains(visibility, StringComparer.Ordinal);
}
