using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Domain.Managers.Hubs;

/// <summary>
/// Every category hub there is (<c>GET /api/v1/search/hubs</c>, RP.1.18, BR-02): what the browse page lists and what
/// the SSR host writes its sitemap from.
/// </summary>
/// <param name="ComputedAt">When the server built this answer.</param>
/// <param name="Groups">The three kinds, in the order the browse page shows them.</param>
public sealed record HubDirectoryServiceModel(DateTimeOffset ComputedAt, IReadOnlyList<HubGroupServiceModel> Groups);

/// <summary>One kind of hub and every hub of that kind.</summary>
/// <param name="Kind">One of <see cref="HubKinds.All"/>, which is also its URL segment.</param>
/// <param name="Heading">The words above the group — "By cuisine".</param>
/// <param name="Lede">What the group is, in one sentence.</param>
/// <param name="Hubs">
/// Its hubs, by their words. Every active term is here, a hub with no recipes included, so the page can say a
/// category is waiting for its first recipe rather than hiding it.
/// </param>
public sealed record HubGroupServiceModel(
    string Kind, string Heading, string Lede, IReadOnlyList<HubSummaryServiceModel> Hubs);

/// <summary>One hub as a link to it: enough for the browse page, a sibling list and a sitemap entry.</summary>
/// <param name="Kind">Its kind, and its first URL segment.</param>
/// <param name="Key">Catalog's term key, and its second URL segment.</param>
/// <param name="Name">The term's own words — "Italian".</param>
/// <param name="Heading">The hub's title — "Italian recipes".</param>
/// <param name="RecipeCount">How many published recipes carry the term.</param>
/// <param name="LastModified">
/// When a recipe in it last changed, or null for a hub with none: what a sitemap entry's <c>lastmod</c> is, so a
/// crawler reads a hub again when its recipes have moved on and not otherwise.
/// </param>
public sealed record HubSummaryServiceModel(
    string Kind, string Key, string Name, string Heading, int RecipeCount, DateTimeOffset? LastModified);

/// <summary>
/// One category hub (<c>GET /api/v1/search/hubs/{kind}/{key}</c>, RP.1.18, BR-02): its landing copy, its own figures,
/// the first page of its recipes, and where to go next.
/// </summary>
/// <param name="Kind">Its kind, and its first URL segment.</param>
/// <param name="Key">Catalog's term key, and its second URL segment.</param>
/// <param name="Name">The term's own words.</param>
/// <param name="Heading">The page's title — "Italian recipes".</param>
/// <param name="Lede">The sentence under the title, and the page's description.</param>
/// <param name="Paragraphs">
/// The hub's landing copy, in prose: written for the term where someone has written it, and composed from the hub's
/// own figures where nobody has (PC-213, PC-214). Never a list of the recipes — the grid is that.
/// </param>
/// <param name="Facts">The hub's figures, as the page shows them.</param>
/// <param name="SearchQuery">
/// The query string of the search that means the same thing, without its leading <c>?</c> — <c>cuisine=italian</c>.
/// The page puts it after <c>/search</c>, which is where paging, sorting and the other filters live (PC-211).
/// </param>
/// <param name="Indexable">
/// Whether a crawler should keep this page: false for a hub with no recipes yet, which is a page with nothing on it
/// but its copy (PC-215). The page marks itself <c>noindex</c> when it is false, and the sitemap leaves it out.
/// </param>
/// <param name="Recipes">
/// Its first <see cref="HubKinds.PageSize"/> recipes, most-read then most recently published, each as a search
/// result's card. The rest are behind <paramref name="SearchQuery"/>.
/// </param>
/// <param name="MoreInSearch">
/// How many of the hub's recipes are <b>not</b> on this page, and so are only in the search it stands for: 0 when
/// the page shows every one of them. The server works it out rather than leaving the page to compare two of its
/// figures, which is what decides whether the link below the grid offers more recipes or only a way to narrow them.
/// </param>
/// <param name="Siblings">
/// The other hubs of the same kind, the biggest first: how a cook — and a crawler — gets from one hub to the next.
/// </param>
/// <param name="RedirectedFromKey">
/// The key that was asked for, when it was a term an editor has merged into this one and this hub is the survivor's
/// (AD-04, RP.4.5); null for a hub read by its own key. The page turns it into a 301 to
/// <paramref name="Key"/>, exactly as a recipe's retired slug is turned into one (PC-99), so a link to the old
/// category never breaks and there is still one address per hub.
/// </param>
public sealed record RecipeHubServiceModel(
    string Kind,
    string Key,
    string Name,
    string Heading,
    string Lede,
    IReadOnlyList<string> Paragraphs,
    HubFactsServiceModel Facts,
    string SearchQuery,
    bool Indexable,
    IReadOnlyList<RecipeSearchResultServiceModel> Recipes,
    int MoreInSearch,
    IReadOnlyList<HubSummaryServiceModel> Siblings,
    string? RedirectedFromKey = null);

/// <summary>
/// One hub's figures, worked out by the server from Search's own copy (RP.1.18). The page draws them and computes
/// nothing (<c>.claude/rules/frontend.md</c>).
/// </summary>
/// <param name="Recipes">How many published recipes carry the term.</param>
/// <param name="Tested">How many of them the test kitchen has tested.</param>
/// <param name="Quick">How many have a total time of <paramref name="QuickMinutes"/> minutes or less.</param>
/// <param name="QuickMinutes">
/// What "quick" means here, in minutes, so the page's words carry the server's threshold rather than one of their
/// own. A recipe whose author entered no times is in neither figure: unknown is not quick (PC-122).
/// </param>
public sealed record HubFactsServiceModel(int Recipes, int Tested, int Quick, int QuickMinutes);
