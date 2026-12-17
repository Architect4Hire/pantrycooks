using System.Globalization;

namespace PantryCooks.Community.Domain.Managers.Reports;

/// <summary>The lengths a report's columns are bounded by (CM-13, RP.3.10).</summary>
public static class ReportLengths
{
    /// <summary>A kind or a category: a value from a published closed list.</summary>
    public const int Code = 40;

    /// <summary>
    /// What the reporter adds in their own words.
    /// </summary>
    /// <remarks>
    /// The same bound as the moderator's reason (<c>ModerationLengths.Reason</c>), because the two sit side by side
    /// on the same screen and a report a moderator could not read in full would be a report nobody acted on.
    /// </remarks>
    public const int Note = 500;
}

/// <summary>
/// What a member says is wrong with the thing they reported (CM-13, RP.3.10): a closed list, so a report is a
/// comparable fact rather than an essay, and so the queue can be read at a glance.
/// </summary>
/// <remarks>
/// <para>
/// Deliberately short. Each is something a moderator can check against the thing itself, and
/// <see cref="Unsafe"/> is here because this is a cooking site: dangerous advice about preserving, curing or
/// temperatures is the one kind of content whose harm is not social. Nothing about it is decided by a model, and
/// nothing about it is a food-safety ruling by PantryCooks — it is a member asking a person to look.
/// </para>
/// <para>
/// A category is <b>not</b> a reason a page shows the author. The moderator writes that in their own words when they
/// decide, and the author reads it where they already read every other decision (PC-257, PC-305).
/// </para>
/// </remarks>
public static class ReportCategories
{
    /// <summary>Advertising, links, or words written to be posted rather than read.</summary>
    public const string Spam = "spam";

    /// <summary>Insults, harassment or hate aimed at a person.</summary>
    public const string Abuse = "abuse";

    /// <summary>Advice that would hurt somebody who followed it.</summary>
    public const string Unsafe = "unsafe";

    /// <summary>Somebody else's recipe, words or photograph, passed off as the author's.</summary>
    public const string Stolen = "stolen";

    /// <summary>Something else, which the note has to say.</summary>
    public const string Other = "other";

    public static IReadOnlyList<string> All { get; } = [Spam, Abuse, Unsafe, Stolen, Other];

    public static bool IsKnown(string? category) =>
        category is not null && All.Contains(category, StringComparer.Ordinal);

    /// <summary>Whether the reporter must say more: only <see cref="Other"/>, which says nothing on its own.</summary>
    public static bool NeedsNote(string category) => string.Equals(category, Other, StringComparison.Ordinal);
}

/// <summary>
/// What a member may report (CM-13, RP.3.10): the things Community both owns and can take down.
/// </summary>
/// <remarks>
/// <para>
/// A review, an "I made it" check-in, and a cook — which is their profile, named by the handle, because a handle is
/// the only public name a cook has (PC-348). Each has a queue item of its own, an author of its own and an apply
/// path of its own, which is what lets a refusal actually take the thing down.
/// </para>
/// <para>
/// <b>A recipe is not here.</b> Reporting one would mean Community queueing an item against Recipes at the version a
/// decision has to match, and that version is Recipes' own concurrency token, which it publishes nowhere
/// (<c>Recipes.RecipeVersionPublished.v1</c> carries a revision, not a version). The prompt that gives Recipes a
/// report route or that field widens this list (PC-356).
/// </para>
/// </remarks>
public static class ReportSubjectKinds
{
    /// <summary>A written review of a recipe; named by Community's id for it.</summary>
    public const string Review = "review";

    /// <summary>An "I made it" check-in, its note and its photographs; named by Community's id for it.</summary>
    public const string MadeIt = "made-it";

    /// <summary>A cook: their public profile, named by its handle.</summary>
    public const string Cook = "cook";

    public static IReadOnlyList<string> All { get; } = [Review, MadeIt, Cook];

    public static bool IsKnown(string? kind) => kind is not null && All.Contains(kind, StringComparer.Ordinal);

    /// <summary>Whether this kind is named by a handle rather than by an id.</summary>
    public static bool IsNamedByHandle(string kind) => string.Equals(kind, Cook, StringComparison.Ordinal);

    /// <summary>
    /// The moderation kind the thing's own queue item carries, which a report puts back in front of a moderator.
    /// </summary>
    /// <remarks>
    /// A report never introduces a kind of its own (PC-357): the review stays a <c>review</c>, the check-in a
    /// <c>made-it</c> and the cook a <c>profile</c>, so the decision means what it means everywhere else and the
    /// apply path that takes the thing down is the one already written for it.
    /// </remarks>
    public static string ItemKind(string kind) => kind switch
    {
        Review => Contracts.ModerationKinds.Review,
        MadeIt => Contracts.ModerationKinds.MadeIt,
        Cook => Contracts.ModerationKinds.Profile,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "That is not a thing that can be reported."),
    };
}

/// <summary>
/// One member's report of one thing (CM-13, RP.3.10): what they reported, what they say is wrong with it, and when.
/// </summary>
/// <remarks>
/// <para>
/// <b>One row per reporter per thing</b>, which the database enforces. Reporting something twice replaces what was
/// said about it rather than making a second row, so a member cannot flood the queue by pressing the button again,
/// and the figure a moderator reads is how many <em>people</em> objected.
/// </para>
/// <para>
/// <b>The report is not the queue item.</b> It is a row beside the item of the thing it is about, which the report
/// puts back in front of a moderator (PC-357). Ten reports of one review are one thing to judge with ten reasons on
/// it.
/// </para>
/// <para>
/// <b>Deleted with its reporter's account</b>, as every record of an account's having sent something is
/// (<c>ProfileEdits</c>, PC-308's rule): a report is an act of the member's, not content, and what outlives it is
/// what moderation decided — the item's decisions and the admin audit log. The item's own count is a figure about
/// the thing and stays, because nobody changed their mind about having objected.
/// </para>
/// </remarks>
internal sealed class ContentReport
{
    /// <summary>Community's own id. Version 7, so rows are made in time order.</summary>
    public Guid Id { get; set; }

    /// <summary>Who reported it. Never null: the row goes with the account.</summary>
    public Guid ReporterAccountId { get; set; }

    /// <summary>One of <see cref="ReportSubjectKinds"/>.</summary>
    public required string SubjectKind { get; set; }

    /// <summary>Community's id for the thing: the review, the check-in, or the profile.</summary>
    public Guid SubjectId { get; set; }

    /// <summary>One of <see cref="ReportCategories"/>.</summary>
    public required string Category { get; set; }

    /// <summary>What the reporter added, or null. Untrusted text, wherever it is read.</summary>
    public string? Note { get; set; }

    /// <summary>When it was first reported.</summary>
    public DateTimeOffset ReportedAt { get; set; }

    /// <summary>When what it says was last changed, which a second report of the same thing does.</summary>
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// That one account will not be shown another's content, and vice versa (CM-13, RP.3.10).
/// </summary>
/// <remarks>
/// <para>
/// <b>Directional in the row, mutual in effect.</b> The row says who blocked whom, which is the fact; every read
/// hides a cook's content from the other whichever way round it was written, because "a blocked account sees none of
/// the blocker's content" (<c>.claude/rules/community.md</c>) and nobody wants to go on reading the person they
/// blocked. Keeping it directional means unblocking is the blocker's alone.
/// </para>
/// <para>
/// <b>Named by a handle.</b> The block is written against an account id resolved from a published profile, never
/// from a request field (<c>.claude/rules/tenancy.md</c>, "Resolution"). A cook with no profile has no public name
/// and nothing of theirs carries a byline, so there is nobody to block and their content is reported instead.
/// </para>
/// <para>
/// <b>What a block never does.</b> It moves no figure — a recipe's average, its rating count and its made-it counts
/// are facts about the recipe, maintained by one arithmetic <c>UPDATE</c> (PC-323, PC-340), and a figure that
/// differed per reader would be a different number on every screen. It hides no recipe either: recipes are Recipes'
/// and search is Search's, and neither keeps a block, so an author cannot silence a critic by blocking them (PC-359).
/// </para>
/// </remarks>
internal sealed class AccountBlock
{
    /// <summary>The account that blocked. Its own setting, and the only one that may undo it.</summary>
    public Guid BlockerAccountId { get; set; }

    /// <summary>The account blocked.</summary>
    public Guid BlockedAccountId { get; set; }

    /// <summary>When it was blocked.</summary>
    public DateTimeOffset BlockedAt { get; set; }
}

/// <summary>How many rows one page of an account's own reports or blocks holds (CM-13, RP.3.10).</summary>
internal static class ReportPaging
{
    public const int DefaultPageSize = 25;

    public const int MaxPageSize = 100;
}

/// <summary>
/// Where a page of an account's own reports or blocks ended, opaque to the caller: the instant and the id it ended
/// on, in ticks, as every other cursor in this service is written (<c>ProfileCursor</c>).
/// </summary>
internal static class ReportCursor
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
