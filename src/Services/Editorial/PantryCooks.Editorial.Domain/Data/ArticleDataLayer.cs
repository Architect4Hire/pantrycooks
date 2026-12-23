using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.Editorial.Domain.Managers.Articles;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Data;

/// <summary>An article and its body as a read answers them, or null where there is no such article.</summary>
internal sealed record ArticleRow(EditorialItem Item, IReadOnlyList<ArticleBlock> Blocks);

/// <summary>
/// The articles' complete persistence operations (ED-02, RP.4.4).
/// </summary>
/// <remarks>
/// <b>Saving an article is saving a piece, with its body in the same transaction.</b> The version's check, the
/// draft-only rule and the slug's uniqueness are the desk's own save's — this layer hands it the body to write
/// inside it, rather than repeating thirty lines of the same rules and giving the desk two answers to what a save
/// does.
/// </remarks>
internal interface IArticleDataLayer
{
    /// <summary>One article and its body, whatever state it is in.</summary>
    Task<ArticleRow?> ReadAsync(Guid itemId, CancellationToken cancellationToken);

    /// <summary>The article whose published page is read at that address, and its body, or null.</summary>
    Task<ArticleRow?> ReadPublishedAsync(string slug, CancellationToken cancellationToken);

    /// <summary>
    /// Saves an article's head and its whole body from the version the caller read, with its audit row, in one
    /// transaction. Writes nothing unless the answer is <see cref="EditorialWriteOutcome.Written"/>.
    /// </summary>
    Task<EditorialWrite> SaveAsync(
        Guid itemId,
        int version,
        string title,
        string? slug,
        string? summary,
        IReadOnlyList<ArticleBlock>? blocks,
        AdminAuditEntryDraft audit,
        CancellationToken cancellationToken);

    /// <summary>Every published article, newest change first, for the sitemap (NF-06).</summary>
    Task<IReadOnlyList<EditorialItem>> PublishedAsync(int take, CancellationToken cancellationToken);
}

internal sealed class ArticleDataLayer(
    IEditorialItemDataLayer items, IArticleRepository articles) : IArticleDataLayer
{
    public async Task<ArticleRow?> ReadAsync(Guid itemId, CancellationToken cancellationToken)
    {
        var item = await articles.ReadAsync(itemId, cancellationToken).ConfigureAwait(false);

        return item is null
            ? null
            : new ArticleRow(item, await articles.BlocksAsync(itemId, cancellationToken).ConfigureAwait(false));
    }

    public async Task<ArticleRow?> ReadPublishedAsync(string slug, CancellationToken cancellationToken)
    {
        var item = await articles.ReadPublishedAsync(slug, cancellationToken).ConfigureAwait(false);

        return item is null
            ? null
            : new ArticleRow(item, await articles.BlocksAsync(item.Id, cancellationToken).ConfigureAwait(false));
    }

    public Task<EditorialWrite> SaveAsync(
        Guid itemId,
        int version,
        string title,
        string? slug,
        string? summary,
        IReadOnlyList<ArticleBlock>? blocks,
        AdminAuditEntryDraft audit,
        CancellationToken cancellationToken) =>
        items.SaveAsync(
            itemId,
            version,
            title,
            slug,
            summary,

            // The byline is not an article page's to change: whose names go under a piece's title is every kind's,
            // and it is set on the desk's own drawer (ED-09, RP.4.3). Null leaves it exactly as it is.
            byline: null,
            audit,

            // An omitted body leaves the article's blocks alone, and an explicit empty list is what empties it: an
            // omission must not destroy what cannot be put back (PC-116's rule).
            writeBody: blocks is null
                ? null
                : (item, ct) => articles.ReplaceBlocksAsync(item.Id, Numbered(item.Id, blocks), ct),
            cancellationToken);

    public async Task<IReadOnlyList<EditorialItem>> PublishedAsync(int take, CancellationToken cancellationToken) =>
        await articles.PublishedAsync(take, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// The blocks as the table holds them: this article's, numbered from 0 in the order they were given, each with
    /// an id of its own. The order a reader reads is the position, never the order rows happen to come back in.
    /// </summary>
    private static IReadOnlyList<ArticleBlock> Numbered(Guid itemId, IReadOnlyList<ArticleBlock> blocks) =>
        [.. blocks.Select((block, position) => new ArticleBlock
        {
            Id = Guid.CreateVersion7(),
            ItemId = itemId,
            Kind = block.Kind,
            Position = position,
            Text = block.Text,
            Ordered = block.Ordered,
            RecipeId = block.RecipeId,
            AffiliateLinkId = block.AffiliateLinkId,
        })];
}
