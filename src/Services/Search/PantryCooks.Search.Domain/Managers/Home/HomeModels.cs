using Microsoft.AspNetCore.Mvc;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Domain.Managers.Home;

/// <summary>
/// The public home feed (<c>GET /api/v1/search/home</c>, RP.1.17, BR-01): a few rows of published recipes, each with
/// the words to put above it and the search it stands for.
/// </summary>
/// <param name="ComputedAt">
/// When the server built this answer. The trending row's own order is from the Worker's last pass, which
/// <see cref="HomeFeedRowServiceModel.AsOf"/> says.
/// </param>
/// <param name="Rows">
/// The rows, in the order a page draws them. A row with no recipes in it is left out, not sent empty: a home page
/// draws the rows it is given, and whether a row has anything to show is the server's to decide.
/// </param>
public sealed record HomeFeedServiceModel(DateTimeOffset ComputedAt, IReadOnlyList<HomeFeedRowServiceModel> Rows);

/// <summary>One row of the home feed.</summary>
/// <param name="Key">Which row it is, one of <see cref="HomeFeedRows.All"/>.</param>
/// <param name="Heading">The words above it — "Popular this week".</param>
/// <param name="Lede">A sentence under the heading, or null where the heading says it all.</param>
/// <param name="MoreQuery">
/// The query string of the search this row stands for, without its leading <c>?</c> — <c>sort=newest</c> — or null
/// where there is no search that means the same thing. The page puts it after <c>/search</c>; the words of the link
/// are the page's.
/// </param>
/// <param name="FallbackOf">
/// The row this one is standing in for until Search has its own signal, or null when it is itself (PC-204). The
/// "for you" row carries <c>trending</c> while there is nothing personal Search may rank by, so the page can say
/// so rather than quietly show one row as another.
/// </param>
/// <param name="AsOf">
/// When the order of this row was last worked out, for a row whose order comes from a scheduled pass; null for a row
/// read fresh. The trending row's is its pass.
/// </param>
/// <param name="Recipes">The recipes, in the row's order, each as a search result's card.</param>
public sealed record HomeFeedRowServiceModel(
    string Key,
    string Heading,
    string? Lede,
    string? MoreQuery,
    string? FallbackOf,
    DateTimeOffset? AsOf,
    IReadOnlyList<RecipeSearchResultServiceModel> Recipes);

/// <summary>What a request asks the home feed for.</summary>
/// <remarks>
/// One parameter, and it changes only which words the first row carries. Without it the answer is identical for
/// every visitor, which is what lets a shared cache hold it (<c>.claude/rules/gateway.md</c>); the server-rendered
/// page never asks for it, because nothing personal belongs in the server's HTML
/// (<c>.claude/rules/seo-ssr.md</c>).
/// </remarks>
public sealed record HomeFeedViewModel
{
    /// <summary>
    /// Whether the first row should be the visitor's own (PC-204). Honoured only for a request carrying a user
    /// token: an anonymous request asking for it gets the trending row, unchanged, rather than a refusal.
    /// </summary>
    [FromQuery(Name = "forYou")]
    public bool? ForYou { get; init; }
}
