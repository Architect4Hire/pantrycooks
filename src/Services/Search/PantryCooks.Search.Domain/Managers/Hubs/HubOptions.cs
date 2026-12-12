namespace PantryCooks.Search.Domain.Managers.Hubs;

/// <summary>What the category hubs read from configuration (RP.1.18, PC-212).</summary>
/// <remarks>
/// Every value has a default a deployment never has to set. The one thing worth tuning is how long a hub's figures
/// are held: counting the recipes behind every term is one grouped read over the whole library, and a crawler
/// working through 61 hubs would otherwise ask for it 61 times.
/// </remarks>
public sealed class HubOptions
{
    public const string SectionName = "Search:Hubs";

    /// <summary>
    /// How long one reading of every hub's figures is used before it is taken again. The staleness it buys is a
    /// newly published recipe not counted in a hub's "142 recipes" for this long; the recipe itself is in the grid
    /// as soon as the copy holds it, because the grid is read on every request.
    /// </summary>
    public TimeSpan CountsLife { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// What a hub calls quick, in minutes: the shortest of RP.1.16's time bands, so "under 30 min" on a hub and in
    /// the filters panel mean the same thing.
    /// </summary>
    public int QuickMinutes { get; set; } = 30;
}
