namespace PantryCooks.Community.Contracts;

/// <summary>
/// Where a check-in's content is (CM-04, RP.3.8). The check-in counts from the moment it is written; only what it
/// shows — its note and its photographs — waits for a person
/// (<c>.claude/rules/community.md</c>, "Moderation").
/// </summary>
/// <remarks>
/// <para>
/// Published vocabulary, for the same reason <see cref="ReviewBodyStates"/> is: the state is what an author's own
/// read answers, and what the panel draws its "With the moderators" from. A page reasons about no state the server
/// did not name.
/// </para>
/// <para>
/// A check-in with neither a note nor a photograph is <see cref="None"/> and is never queued: "I made this" is a
/// count, and there is nothing in a count for a moderator to judge (PC-336).
/// </para>
/// </remarks>
public static class MadeItContentStates
{
    /// <summary>A bare check-in: no note, no photograph. Nothing was submitted and nothing is waiting.</summary>
    public const string None = "none";

    /// <summary>Its note and its photographs are with the moderators.</summary>
    public const string Pending = "pending";

    /// <summary>A moderator passed them; they are what the gallery shows.</summary>
    public const string Published = "published";

    /// <summary>A moderator refused them, with a reason the author is shown. The check-in still counts.</summary>
    public const string Rejected = "rejected";

    /// <summary>A moderator asked for changes, with words about what to change.</summary>
    public const string ChangesRequested = "changes-requested";

    public static IReadOnlyList<string> All { get; } = [None, Pending, Published, Rejected, ChangesRequested];
}
