namespace PantryCooks.Search.Domain.Managers.Home;

/// <summary>What the home feed reads from configuration (RP.1.17).</summary>
public sealed class HomeFeedOptions
{
    public const string SectionName = "Search:Home";

    /// <summary>
    /// Whether the seasonal row reads the southern hemisphere's seasons (RP.1.17, PC-206). One home page cannot be
    /// both, and reading it from a visitor would make the page vary by visitor, which the edge could not cache.
    /// </summary>
    public bool SouthernHemisphere { get; set; }
}

/// <summary>
/// How Search's trending pass behaves (RP.1.17, PC-203): the Worker's weighing of the view leaderboard into the
/// order the home page's first row is drawn in. Every value has a default a deployment never has to set.
/// </summary>
/// <remarks>
/// The defaults suit a running site: the leaderboard changes when Recipes publishes a snapshot, and a pass between
/// two of them re-weighs the same counts as the recipes in them age. A developer who wants to watch the loop close
/// turns the two delays down, as they would Recipes' own pass.
/// </remarks>
public sealed class TrendingOptions
{
    public const string SectionName = "Search:Trending";

    /// <summary>
    /// Whether the pass runs at all. Off, the row the last pass wrote stands where it is; the leaderboard is still
    /// kept up to date, so turning it back on ranks what has arrived meanwhile.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>How long after the Worker starts the first pass runs.</summary>
    public TimeSpan FirstDelay { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>How long between passes.</summary>
    public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// How deep the row is worked out. Far more than a page shows, so the row survives recipes dropping out of
    /// Search's copy between passes, and small enough that one pass is one short transaction.
    /// </summary>
    public int Depth { get; set; } = 200;
}
