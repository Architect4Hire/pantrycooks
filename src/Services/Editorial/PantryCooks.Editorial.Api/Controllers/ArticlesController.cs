using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Editorial.Domain.Facade;
using PantryCooks.Editorial.Domain.Managers.Articles;

namespace PantryCooks.Editorial.Api.Controllers;

/// <summary>
/// An article's public page (<c>/api/v1/articles/{slug}</c>, ED-02, RP.4.4): its title, its standfirst, the names
/// under it, and the blocks it is built from.
/// </summary>
/// <remarks>
/// <para>
/// It answers only an article the desk has published: a draft, one in review, one approved, one archived and an
/// address nobody has taken all answer the same 404 (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </para>
/// <para>
/// A recipe block carries the recipe's **id** alone. The page reads every one of its cards from Search in one
/// request when it renders, so the title, the rating and the picture a reader sees are what they are at that moment
/// — and a recipe that has since left the public is not in Search's answer, so no card is drawn for it.
/// </para>
/// </remarks>
[ApiController]
[AllowAnonymous]
[Route("api/v1/articles")]
public sealed class ArticlesController(IArticlePageFacade articles) : ControllerBase
{
    /// <summary>The article whose published page is read at that address.</summary>
    [HttpGet("{slug}")]
    [ProducesResponseType<ArticlePageServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(string slug, CancellationToken cancellationToken)
    {
        var result = await articles.ReadAsync(slug, cancellationToken);

        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }
}

/// <summary>
/// Editorial's part of the sitemap (<c>/api/v1/sitemaps/articles</c>, NF-06, RP.1.12): every published article, so
/// the SSR host can write <c>/sitemaps/articles.xml</c>.
/// </summary>
/// <remarks>
/// Anonymous, as Recipes' own sitemap read is: it lists nothing a visitor cannot already read, and each owning
/// service answers its own part of the sitemap rather than one service knowing about everything
/// (<c>.claude/rules/seo-ssr.md</c>).
/// </remarks>
[ApiController]
[AllowAnonymous]
[Route("api/v1/sitemaps/articles")]
public sealed class ArticleSitemapsController(IArticlePageFacade articles) : ControllerBase
{
    /// <summary>Every published article's address and when it last changed, newest change first.</summary>
    [HttpGet]
    [ProducesResponseType<ArticleSitemapServiceModel>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        Ok(await articles.SitemapAsync(cancellationToken));
}
