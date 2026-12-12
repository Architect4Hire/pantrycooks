namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// How many recipes one page of the sitemap holds: 50,000, the sitemap protocol's ceiling for one file
/// (sitemaps.org), unless a test asks for fewer.
/// </summary>
public sealed record RecipeSitemapPaging(int PageSize)
{
    /// <summary>The protocol's most URLs in one sitemap file.</summary>
    public const int ProtocolMaximum = 50_000;

    public static RecipeSitemapPaging Default { get; } = new(ProtocolMaximum);
}

/// <summary>
/// The recipes' sitemap as pages (RP.1.12, NF-06): how many recipes a page holds, and each page with the latest
/// change to any recipe on it, which a crawler reads to decide whether to fetch the page again.
/// </summary>
/// <param name="PageSize">The most recipes one page holds.</param>
/// <param name="Pages">Every page, first to last; none when no recipe is listed.</param>
public sealed record RecipeSitemapIndexServiceModel(int PageSize, IReadOnlyList<RecipeSitemapPageSummaryServiceModel> Pages);

/// <summary>One page of the recipes' sitemap, as the index names it.</summary>
/// <param name="Page">Its number, from 1.</param>
/// <param name="LastModified">The latest change to any recipe on it.</param>
public sealed record RecipeSitemapPageSummaryServiceModel(int Page, DateTimeOffset LastModified);

/// <summary>One page of the recipes' sitemap: the recipes on it, in publication order.</summary>
/// <param name="Page">Its number, from 1.</param>
/// <param name="Entries">Its recipes, never more than the index's <c>pageSize</c>.</param>
public sealed record RecipeSitemapPageServiceModel(int Page, IReadOnlyList<RecipeSitemapEntryServiceModel> Entries);

/// <summary>
/// One recipe in the sitemap: its current slug, which its page is at, and when it last changed. Nothing else — the
/// URL is the page host's to build on its canonical origin.
/// </summary>
public sealed record RecipeSitemapEntryServiceModel(string Slug, DateTimeOffset LastModified);

/// <summary>A recipe as the sitemap's query reads it: its current slug and its last change.</summary>
internal sealed record RecipeSitemapRow(string Slug, DateTimeOffset UpdatedAt);
