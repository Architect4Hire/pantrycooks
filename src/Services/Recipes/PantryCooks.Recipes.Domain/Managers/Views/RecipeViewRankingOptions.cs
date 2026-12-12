namespace PantryCooks.Recipes.Domain.Managers.Views;

/// <summary>
/// How Recipes' view-ranking pass behaves (RP.1.17, PC-202): the read model Search's trending row is ranked on.
/// Every value has a default a deployment never has to set.
/// </summary>
/// <remarks>
/// The defaults suit a running site, where a home page's first row goes stale in hours rather than minutes and a
/// snapshot costs a read of a week of funnel rows. A developer who wants to watch the loop close turns the two
/// delays down; the figures stay the server's either way.
/// </remarks>
public sealed class RecipeViewRankingOptions
{
    public const string SectionName = "Recipes:ViewRanking";

    /// <summary>
    /// Whether the pass runs at all. Off, nothing is published and Search's leaderboard stands where it is; the
    /// views are still recorded, so turning it back on counts the window as it then stands.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>How long after the service starts the first pass runs.</summary>
    public TimeSpan FirstDelay { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary>How long between passes.</summary>
    public TimeSpan Interval { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    /// How far back a pass counts. A week by default: long enough that a quiet Tuesday does not empty the home
    /// page's first row, short enough that "popular this week" means this week.
    /// </summary>
    public TimeSpan Window { get; set; } = TimeSpan.FromDays(7);

    /// <summary>
    /// How many recipes one snapshot names. A home row shows a handful; a few hundred gives Search room to drop the
    /// recipes its own copy does not hold and still fill the row, and keeps one message small.
    /// </summary>
    public int TopRecipes { get; set; } = 500;

    /// <summary>
    /// How many funnel rows one pass reads before it answers with the part of the window it has. The snapshot then
    /// says it is partial.
    /// </summary>
    public int MaxRowsRead { get; set; } = BuildingBlocks.Persistence.Analytics.AnalyticsFunnel.DefaultMaxRows;
}
