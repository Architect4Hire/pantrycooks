using PantryCooks.Recipes.Domain.Data;

namespace PantryCooks.Recipes.Domain.Business;

/// <summary>
/// Publishes how often each of the most-viewed published recipes was looked at over the last week (RP.1.17, PC-202):
/// the read model Search's trending row is ranked on.
/// </summary>
/// <remarks>
/// Each service holds its own funnel rows and no query crosses a schema (RP.0.11, PC-73, PC-81), so a question that
/// spans services is answered by a read model one service feeds. Recipes counts its own rows — it is the service
/// that serves a recipe page — and publishes the leaderboard; Search keeps a copy and ranks from it.
/// </remarks>
internal interface IRecipeViewRankingBusiness
{
    /// <summary>One pass: count the window and publish the snapshot. How many recipes it named, or 0 for none.</summary>
    Task<int> PublishAsync(CancellationToken cancellationToken);
}

internal sealed class RecipeViewRankingBusiness(IRecipeDataLayer recipes) : IRecipeViewRankingBusiness
{
    public Task<int> PublishAsync(CancellationToken cancellationToken) => recipes.PublishViewRankingAsync(cancellationToken);
}
