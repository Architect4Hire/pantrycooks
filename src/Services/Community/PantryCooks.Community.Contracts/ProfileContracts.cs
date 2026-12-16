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
