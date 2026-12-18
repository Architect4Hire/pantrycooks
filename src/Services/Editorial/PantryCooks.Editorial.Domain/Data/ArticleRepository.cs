using Microsoft.EntityFrameworkCore;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Managers.Articles;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Data;

/// <summary>
/// The articles' EF Core queries and writes, and nothing else (ED-02, RP.4.4, <c>.claude/rules/backend.md</c>).
/// </summary>
/// <remarks>
/// An article is an editorial item of kind <c>article</c> with its blocks hanging off it, so every read here says
/// <c>Kind == article</c>: a menu or a hub's copy read as an article would be drawn as one.
/// </remarks>
internal interface IArticleRepository
{
    /// <summary>One article's piece, untracked, whatever state it is in, or null when that id is not an article.</summary>
    Task<EditorialItem?> ReadAsync(Guid itemId, CancellationToken cancellationToken);

    /// <summary>
    /// The article whose published page is read at that address, or null. The <b>one</b> read the public route
    /// makes for the piece itself.
    /// </summary>
    Task<EditorialItem?> ReadPublishedAsync(string slug, CancellationToken cancellationToken);

    /// <summary>One article's blocks, untracked, in reading order.</summary>
    Task<List<ArticleBlock>> BlocksAsync(Guid itemId, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces an article's whole body, in the caller's transaction: every block it holds goes and the given ones
    /// are written in the order they were given.
    /// </summary>
    /// <remarks>
    /// Replaced wholesale rather than reconciled, as a byline is (PC-377): the order is part of the body, so a save
    /// that kept one block and moved another would renumber them anyway. Each row has its own id, so the rewrite
    /// never fights a composite key.
    /// </remarks>
    Task ReplaceBlocksAsync(
        Guid itemId, IReadOnlyList<ArticleBlock> blocks, CancellationToken cancellationToken);

    /// <summary>
    /// Every published article, newest change first, for the sitemap (NF-06). At most <paramref name="take"/> of
    /// them.
    /// </summary>
    Task<List<EditorialItem>> PublishedAsync(int take, CancellationToken cancellationToken);
}

internal sealed class ArticleRepository(EditorialDbContext context) : IArticleRepository
{
    public Task<EditorialItem?> ReadAsync(Guid itemId, CancellationToken cancellationToken) =>
        Articles().SingleOrDefaultAsync(item => item.Id == itemId, cancellationToken);

    public Task<EditorialItem?> ReadPublishedAsync(string slug, CancellationToken cancellationToken) =>
        Articles().SingleOrDefaultAsync(
            item => item.Slug == slug && item.State == EditorialStates.Published, cancellationToken);

    public Task<List<ArticleBlock>> BlocksAsync(Guid itemId, CancellationToken cancellationToken) =>
        context.ArticleBlocks
            .AsNoTracking()
            .Where(block => block.ItemId == itemId)
            .OrderBy(block => block.Position)
            .ToListAsync(cancellationToken);

    public async Task ReplaceBlocksAsync(
        Guid itemId, IReadOnlyList<ArticleBlock> blocks, CancellationToken cancellationToken)
    {
        var held = await context.ArticleBlocks
            .Where(block => block.ItemId == itemId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        context.ArticleBlocks.RemoveRange(held);
        context.ArticleBlocks.AddRange(blocks);
    }

    public Task<List<EditorialItem>> PublishedAsync(int take, CancellationToken cancellationToken) =>
        Articles()
            .Where(item => item.State == EditorialStates.Published)
            .OrderByDescending(item => item.UpdatedAt)
            .ThenBy(item => item.Id)
            .Take(take)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Every article, untracked. Every read goes through this, so none of them can forget that only an item of kind
    /// <c>article</c> is one.
    /// </summary>
    private IQueryable<EditorialItem> Articles() =>
        context.EditorialItems.AsNoTracking().Where(item => item.Kind == EditorialKinds.Article);
}
