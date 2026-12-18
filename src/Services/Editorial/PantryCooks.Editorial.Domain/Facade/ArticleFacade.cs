using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Editorial.Domain.Business;
using PantryCooks.Editorial.Domain.Managers.Articles;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Facade;

/// <summary>
/// The desk's articles (<c>/api/v1/admin/cms/articles</c>, ED-02, RP.4.4): an article's own head and the blocks it
/// is built from.
/// </summary>
/// <remarks>
/// Open to the four editorial roles; which of them may change a given article is the workflow's, because it depends
/// on the article — the state it is in and whose it is. Every move through the workflow is taken on the desk, where
/// every other piece's is, and so is the byline (ED-09, RP.4.3).
/// </remarks>
public interface IArticleDeskFacade
{
    /// <summary>One article and its body, whatever state it is in.</summary>
    Task<OperationResult<ArticleDeskServiceModel>> GetAsync(Guid itemId, CancellationToken cancellationToken);

    /// <summary>Saves an article's head and its whole body, from the version the caller read.</summary>
    Task<OperationResult<ArticleDeskServiceModel>> SaveAsync(
        Guid itemId, SaveArticleViewModel input, CancellationToken cancellationToken);
}

/// <summary>
/// An article's public page (<c>/api/v1/articles/{slug}</c>, ED-02, RP.4.4) and the sitemap's own read of every
/// published article (NF-06).
/// </summary>
/// <remarks>
/// The page answers only an article the desk has published, and the same 404 for everything else. A recipe block
/// carries the recipe's id alone: the card's title, rating and picture are Search's to answer when the page renders,
/// so nothing here can go stale (the prompt's restriction).
/// </remarks>
public interface IArticlePageFacade
{
    /// <summary>The article whose published page is read at that address.</summary>
    Task<OperationResult<ArticlePageServiceModel>> ReadAsync(string? slug, CancellationToken cancellationToken);

    /// <summary>Every published article, newest change first, for the sitemap.</summary>
    Task<ArticleSitemapServiceModel> SitemapAsync(CancellationToken cancellationToken);
}

internal sealed class ArticleDeskFacade(IArticleBusiness articles, ICurrentCaller caller) : IArticleDeskFacade
{
    public async Task<OperationResult<ArticleDeskServiceModel>> GetAsync(
        Guid itemId, CancellationToken cancellationToken) =>
        Actor() is { } actor
            ? await articles.GetAsync(actor, itemId, cancellationToken).ConfigureAwait(false)
            : NoSession();

    public async Task<OperationResult<ArticleDeskServiceModel>> SaveAsync(
        Guid itemId, SaveArticleViewModel input, CancellationToken cancellationToken) =>
        Actor() is { } actor
            ? await articles.SaveAsync(actor, itemId, input, cancellationToken).ConfigureAwait(false)
            : NoSession();

    private EditorialActor? Actor() =>
        caller.IsUser && Guid.TryParse(caller.AccountId, out var accountId)
            ? new EditorialActor(accountId, caller.PlatformRoles)
            : null;

    private static OperationError NoSession() => OperationError.Of(
        EditorialErrorCodes.NotTheirs, "The editorial desk is for the desk's own roles.");
}

internal sealed class ArticlePageFacade(IArticleBusiness articles) : IArticlePageFacade
{
    public Task<OperationResult<ArticlePageServiceModel>> ReadAsync(
        string? slug, CancellationToken cancellationToken) =>
        articles.PublicAsync(slug, cancellationToken);

    public Task<ArticleSitemapServiceModel> SitemapAsync(CancellationToken cancellationToken) =>
        articles.SitemapAsync(cancellationToken);
}
