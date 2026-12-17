using System.Globalization;
using System.Text.RegularExpressions;

namespace PantryCooks.Editorial.Domain.Managers.Workflow;

/// <summary>The lengths the desk's columns are bounded by (AD-01, RP.4.1).</summary>
public static class EditorialLengths
{
    /// <summary>A kind or a state: a value from a published closed list.</summary>
    public const int Code = 40;

    /// <summary>The title a reader sees.</summary>
    public const int Title = 200;

    /// <summary>The slug its page is read at.</summary>
    public const int Slug = 120;

    /// <summary>The standfirst: one paragraph under the title, on the card and in the page's description.</summary>
    public const int Summary = 400;

    /// <summary>An editor's words when they send a piece back, which its writer reads.</summary>
    public const int Note = 500;
}

/// <summary>What the desk's own rules are bounded by, where a number is the platform's rather than a deployment's.</summary>
public static class EditorialPolicy
{
    /// <summary>How far ahead a piece may be scheduled. Beyond it, a schedule is a mistake rather than a plan.</summary>
    public static readonly TimeSpan MaxScheduleAhead = TimeSpan.FromDays(365);
}

/// <summary>
/// What a slug may be on the editorial desk (NF-06). Lower-case ASCII letters, digits and single hyphens, beginning
/// and ending with neither.
/// </summary>
/// <remarks>
/// <para>
/// The same grammar Recipes writes a recipe's slug in, checked here rather than shared, because only
/// <c>*.Contracts</c> crosses a service boundary and a slug's shape is not a contract between services
/// (<c>.claude/rules/services.md</c>, "Boundaries"). Only the check is here: there is no "from the title" on this
/// desk, because an editor chooses the URL. A URL is part of the content, so a machine is not the one to decide it,
/// and a taken slug is refused with an error an editor can act on rather than quietly given a number (the rule
/// RP.1.2 set for the editors' route, <c>.claude/rules/recipes.md</c>).
/// </para>
/// </remarks>
public static partial class EditorialSlugs
{
    /// <summary>Whether <paramref name="slug"/> is a slug as PantryCooks writes them.</summary>
    public static bool IsWellFormed(string? slug) =>
        !string.IsNullOrEmpty(slug) && slug.Length <= EditorialLengths.Slug && SlugShape().IsMatch(slug);

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex SlugShape();
}

/// <summary>
/// One piece of editorial content in the workflow (AD-01, RP.4.1): what every kind has, and the state it is in.
/// </summary>
/// <remarks>
/// <para>
/// <b>One row, one workflow.</b> An article, a curated menu, a hub's landing copy and a newsletter issue are all
/// written, reviewed, scheduled and published the same way, so there is one state machine and one audit vocabulary
/// for the desk rather than one per kind. Each kind's body hangs off this row when its own prompt arrives (RP.4.4,
/// RP.10.18, RP.10.19, RP.10.20); nothing here knows what a body is.
/// </para>
/// <para>
/// <b>The writer is the session's account, never a request field</b> (<c>.claude/rules/tenancy.md</c>,
/// "Resolution"), and the kind is set by the route that creates the piece and never changes. The erasure clears the
/// writer and keeps the row: a published article is content the site keeps and it loses its byline, as a recipe does
/// (PC-137).
/// </para>
/// <para>
/// <b>Published content is not <c>IAccountOwned</c></b> (PC-88): a query filter on the caller's own account would
/// hide every other writer's piece from the editor who has to review it. Who may do what is the route's roles and
/// the Business's rules.
/// </para>
/// </remarks>
internal sealed class EditorialItem
{
    /// <summary>Editorial's own id. Version 7, so rows are made in time order.</summary>
    public Guid Id { get; set; }

    /// <summary>One of <c>EditorialKinds</c>. Set at creation and never changed.</summary>
    public required string Kind { get; set; }

    /// <summary>One of <c>EditorialStates</c>.</summary>
    public required string State { get; set; }

    /// <summary>The title a reader sees, as its writer typed it.</summary>
    public required string Title { get; set; }

    /// <summary>The slug its page is read at. Unique per kind, and fixed once the piece has been published.</summary>
    public required string Slug { get; set; }

    /// <summary>One paragraph under the title, or null.</summary>
    public string? Summary { get; set; }

    /// <summary>
    /// Who wrote it, or null once that account has been deleted — which is what leaves a piece with no byline.
    /// </summary>
    public Guid? WriterAccountId { get; set; }

    /// <summary>When it was created.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When it last changed, by a save or a transition.</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// The instant a scheduled piece goes live at, or null in every other state. Cleared when it is published or
    /// unscheduled, so a stale instant can never make the Worker publish something twice.
    /// </summary>
    public DateTimeOffset? ScheduledFor { get; set; }

    /// <summary>When it first became public, or null while it never has. Never cleared by archiving.</summary>
    public DateTimeOffset? PublishedAt { get; set; }

    /// <summary>
    /// An editor's words from the last time it was sent back, or null. Its writer reads them; nobody else does.
    /// Untrusted text wherever it is shown.
    /// </summary>
    public string? ReviewNote { get; set; }

    /// <summary>
    /// What the caller must have read to change it. Every save and every transition raises it, so two editors
    /// deciding at once cannot both win (<c>.claude/rules/api-contract.md</c>, "Shapes").
    /// </summary>
    public int Version { get; set; }
}

/// <summary>How many rows one page of the desk holds.</summary>
internal static class EditorialPaging
{
    public const int DefaultPageSize = 25;

    public const int MaxPageSize = 100;
}

/// <summary>
/// Where a page of the desk ended, opaque to the caller: the instant and the id it ended on, in ticks, as every
/// other cursor on the platform is written.
/// </summary>
internal static class EditorialCursor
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
