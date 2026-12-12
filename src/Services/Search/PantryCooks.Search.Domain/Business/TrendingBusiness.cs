using Microsoft.Extensions.Options;
using PantryCooks.Search.Domain.Data;
using PantryCooks.Search.Domain.Managers.Home;

namespace PantryCooks.Search.Domain.Business;

/// <summary>
/// Works out the trending row (RP.1.17, PC-203): the week's most-viewed published recipes, weighted so a recipe
/// published days ago can stand beside one that has had the whole week to be read.
/// </summary>
/// <remarks>
/// <para>
/// Run by Search's Worker on a schedule, which is where the prompt puts it: ranking is a pass over the leaderboard,
/// not work a visitor's request should do. A request reads the row the pass wrote and nothing else.
/// </para>
/// <para>
/// The signal is Recipes' own funnel, published as <c>RecipeViewsRanked</c> and kept as Search's copy of the
/// leaderboard (PC-202). Until the first snapshot arrives the row is empty, and a home page simply leaves it out.
/// </para>
/// </remarks>
internal interface ITrendingBusiness
{
    /// <summary>One pass. How many recipes the row now holds.</summary>
    Task<int> RankAsync(CancellationToken cancellationToken);
}

internal sealed class TrendingBusiness(ISearchDataLayer search, IOptions<TrendingOptions> options) : ITrendingBusiness
{
    public Task<int> RankAsync(CancellationToken cancellationToken) =>
        search.RankTrendingAsync(options.Value.Depth, cancellationToken);
}
