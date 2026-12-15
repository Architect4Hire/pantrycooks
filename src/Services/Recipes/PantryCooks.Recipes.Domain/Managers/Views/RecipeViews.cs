using PantryCooks.BuildingBlocks.Analytics;

namespace PantryCooks.Recipes.Domain.Managers.Views;

/// <summary>
/// What Recipes records in the funnel (RP.0.11, NF-11), and the one read it makes of its own rows (RP.1.17, PC-202):
/// a published recipe's page being served. What that read counts, and how often, is
/// <see cref="RecipeViewRankingOptions"/>.
/// </summary>
/// <remarks>
/// <para>
/// A view is recorded once per answered public read of a recipe — the SSR host's read of
/// <c>GET /api/v1/recipes/{slug}</c>, which is one page served. A refused read records nothing, and nothing in the
/// request says where the visitor came from, so <c>arrivedFrom</c> is left unset rather than guessed at: the
/// referrer is a string no field may hold (RP.0.11).
/// </para>
/// <para>
/// Recipes has not declared <c>ErasesAnalyticsAccounts()</c>, so every row is an anonymous count whatever the
/// caller consented to (PC-82). Trending needs no person, only how often a page was served.
/// </para>
/// </remarks>
internal static class RecipeViews
{
    /// <summary>Where a recipe read is recorded as happening.</summary>
    public const string Surface = AnalyticsSurfaces.RecipePage;

    /// <summary>The field the recipe's id is recorded in, and the field the ranking counts by.</summary>
    public const string RecipeIdField = "recipeId";
}

/// <summary>
/// What Recipes records in the funnel about a member sending a recipe for moderation (RP.3.5, CM-01): that one was
/// sent, which recipe it was, and from where. Nothing of what it says.
/// </summary>
/// <remarks>
/// Recorded from the facade and only when the send succeeded, as every funnel row is
/// (<c>.claude/rules/analytics.md</c>). A draft saved is not recorded: a flow saves as the cook types, and counting
/// keystrokes is noise.
/// </remarks>
internal static class RecipeSubmissionAnalytics
{
    /// <summary>Where a submission is recorded as happening: the guided form.</summary>
    public const string Surface = AnalyticsSurfaces.Submission;

    public const string SurfaceField = "surface";

    public const string RecipeIdField = "recipeId";
}
