using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Recipes.Contracts;

/// <summary>
/// How often each of the most-viewed published recipes was looked at over a window, as Recipes' own funnel counted it
/// (RP.1.17, PC-202). Written to Recipes' outbox on a schedule by the pass that reads that funnel, and the one signal
/// Search's trending row is ranked on.
/// </summary>
/// <remarks>
/// <para>
/// A read model, not a query: each service holds its own funnel rows and no query crosses a schema (RP.0.11, PC-73,
/// PC-81). Recipes counts its own <c>recipe_viewed</c> rows and publishes the leaderboard; Search keeps a copy and
/// ranks from it. Nothing about any person travels — a count of actions, and the ids of the recipes they were about.
/// </para>
/// <para>
/// A complete snapshot of the top of the window, so a consumer replaces what it holds rather than adding to it, and
/// a message delivered twice leaves the same copy. <paramref name="ComputedAt"/> orders two snapshots; an older one
/// than the copy holds is ignored.
/// </para>
/// <para>
/// The counts are what the funnel holds, and the funnel is approximate by design: a full buffer drops rows
/// (RP.0.11). They are a popularity signal, never a figure shown to anyone as a view count.
/// </para>
/// </remarks>
/// <param name="WindowStart">The start of the window counted, included.</param>
/// <param name="WindowEnd">The end of the window counted, excluded.</param>
/// <param name="ComputedAt">When the pass counted it; higher is newer.</param>
/// <param name="Partial">
/// Whether the count stopped at its row ceiling before the whole window was read, so it is of part of the window
/// only. A consumer may still rank on it — it is the same kind of signal — but it is said rather than hidden.
/// </param>
/// <param name="Recipes">The most-viewed recipes, most first, at most a few hundred.</param>
[IntegrationEvent("Recipes.RecipeViewsRanked", 1)]
public sealed record RecipeViewsRankedV1(
    DateTimeOffset WindowStart,
    DateTimeOffset WindowEnd,
    DateTimeOffset ComputedAt,
    bool Partial,
    IReadOnlyList<RecipeViewCountV1> Recipes) : IIntegrationEvent;

/// <summary>One recipe's share of a window's views.</summary>
/// <param name="RecipeId">The recipe. Published when it was counted; a consumer still checks it holds it.</param>
/// <param name="Views">How many times its page was served in the window, as the funnel counted it.</param>
public sealed record RecipeViewCountV1(Guid RecipeId, int Views);
