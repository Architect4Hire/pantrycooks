using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Managers.Articles;

/// <summary>
/// One block of an article as a request sends it (ED-02, RP.4.4). HTTP input; its position is where it comes in the
/// list, so a request never numbers anything.
/// </summary>
/// <param name="Kind">One of <c>ArticleBlockKinds</c>.</param>
/// <param name="Text">The heading, the paragraph or the aside. Ignored on a recipe block.</param>
/// <param name="Items">A list's items. Ignored on every other kind.</param>
/// <param name="Ordered">Whether a list is numbered. Ignored on every other kind.</param>
/// <param name="RecipeId">The recipe a card is drawn for. Ignored on every other kind.</param>
/// <param name="AffiliateLinkId">The affiliate link a product is drawn from (RP.4.6). Ignored on every other kind.</param>
public sealed record ArticleBlockViewModel(
    string? Kind,
    string? Text,
    IReadOnlyList<string>? Items,
    bool? Ordered,
    Guid? RecipeId,
    Guid? AffiliateLinkId = null);

/// <summary>
/// What an article is saved as (ED-02, RP.4.4): its own head and its whole body, from the version the caller read.
/// </summary>
/// <remarks>
/// The <b>byline is not here</b>. Whose names go under a piece's title is every kind's (ED-09, RP.4.3) and is
/// changed on the desk's own drawer, which draws it for every piece and says which names link: two places to set one
/// byline would be two answers to one question. This page says where it is set.
/// </remarks>
/// <param name="Version">The <c>version</c> the caller last read.</param>
/// <param name="Title">The title a reader sees.</param>
/// <param name="Slug">The address its page is read at, or null to keep the current one (PC-116's rule).</param>
/// <param name="Summary">The standfirst, or null to clear it.</param>
/// <param name="Blocks">
/// The whole body, in reading order, or <b>null to leave it exactly as it is</b> — an omission must not destroy what
/// cannot be put back. An explicit empty list is what empties an article.
/// </param>
public sealed record SaveArticleViewModel(
    int Version,
    string? Title,
    string? Slug,
    string? Summary,
    IReadOnlyList<ArticleBlockViewModel>? Blocks);

/// <summary>
/// One block of an article as a read answers it (ED-02, RP.4.4). Every field a kind does not use is null, so a page
/// draws from the kind and never guesses.
/// </summary>
/// <param name="Kind">One of <c>ArticleBlockKinds</c>.</param>
/// <param name="Text">The heading, the paragraph or the aside; null on a list, a recipe and a product.</param>
/// <param name="Items">A list's items, in order; null on every other kind.</param>
/// <param name="Ordered">Whether a list is numbered; null on every other kind.</param>
/// <param name="RecipeId">
/// The recipe a card is drawn for; null on every other kind. <b>The id and nothing else</b>: the title, the rating
/// and the picture are Search's to answer when the page renders (the prompt's restriction).
/// </param>
/// <param name="AffiliateLinkId">
/// The affiliate link a product is drawn from (GR-09, RP.4.6); null on every other kind. The id and nothing else: the
/// product, the shop and the address are Commerce's to answer when the page renders.
/// </param>
public sealed record ArticleBlockServiceModel(
    string Kind,
    string? Text,
    IReadOnlyList<string>? Items,
    bool? Ordered,
    Guid? RecipeId,
    Guid? AffiliateLinkId = null);

/// <summary>One article as the desk reads it: the piece, the editor's last words, and the body.</summary>
/// <param name="Item">The piece — its title, its address, its standfirst, its state, its byline and its moves.</param>
/// <param name="ReviewNote">What an editor last asked for, or null. The desk reads it and nobody else does.</param>
/// <param name="Blocks">The body, in reading order; empty while nothing has been written.</param>
public sealed record ArticleDeskServiceModel(
    EditorialItemServiceModel Item,
    string? ReviewNote,
    IReadOnlyList<ArticleBlockServiceModel> Blocks);

/// <summary>
/// An article's public page (ED-02, RP.4.4), which exists only while the desk has published it.
/// </summary>
/// <remarks>
/// Everything here is what a reader is told: no state, no version, no writer, and no word about whether an article
/// that is not published exists at all — a draft, one in review, one approved and one archived all answer the same
/// 404 as an address nobody has taken (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </remarks>
/// <param name="Slug">The address this page is read at.</param>
/// <param name="Title">The title. Untrusted text, as everything the desk types is.</param>
/// <param name="Summary">The standfirst, or null.</param>
/// <param name="Byline">
/// Whose names go under the title, in order, each a link only where the desk has published that contributor's page
/// (ED-09, RP.4.3).
/// </param>
/// <param name="Blocks">The body, in reading order.</param>
/// <param name="PublishedAt">When it first went live, which the `Article` data carries as its `datePublished`.</param>
/// <param name="UpdatedAt">When it last changed, which the data carries as its `dateModified`.</param>
public sealed record ArticlePageServiceModel(
    string Slug,
    string Title,
    string? Summary,
    IReadOnlyList<Contributors.ContributorBylineServiceModel> Byline,
    IReadOnlyList<ArticleBlockServiceModel> Blocks,
    DateTimeOffset? PublishedAt,
    DateTimeOffset UpdatedAt);

/// <summary>
/// One published article in the sitemap (ED-02, RP.4.4, NF-06): its address and when it last changed.
/// </summary>
/// <param name="Slug">Its address, which the SSR host writes a canonical URL from.</param>
/// <param name="LastModified">When it last changed.</param>
public sealed record ArticleSitemapEntryServiceModel(string Slug, DateTimeOffset LastModified);

/// <summary>
/// Every published article, for the sitemap (ED-02, RP.4.4, NF-06). One file: the desk publishes articles, not a
/// million of them, and a desk that ever needs paging gets it in the prompt that notices.
/// </summary>
/// <param name="Entries">The articles, newest change first.</param>
public sealed record ArticleSitemapServiceModel(IReadOnlyList<ArticleSitemapEntryServiceModel> Entries);

/// <summary>How an article's routes refuse (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public static class ArticleErrorCodes
{
    /// <summary>
    /// There is no article there. On the desk: no piece of that id, or one that is not an article. On the public
    /// route: that too, and every article the desk has not published — one answer, so the address cannot be used to
    /// find out what the desk is working on.
    /// </summary>
    public const string NotFound = "editorial.article.not_found";

    /// <summary>
    /// The body itself cannot be written: a kind the desk does not know, a block that says nothing, text longer than
    /// the column, too many blocks, or more recipes than one read of their cards answers for.
    /// </summary>
    public const string Invalid = "editorial.article.invalid";
}
