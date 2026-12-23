using PantryCooks.Editorial.Contracts;

namespace PantryCooks.Editorial.Domain.Managers.Articles;

/// <summary>What an article's own columns are bounded by (ED-02, RP.4.4).</summary>
public static class ArticleLengths
{
    /// <summary>A section heading: one line, not a paragraph.</summary>
    public const int Heading = 200;

    /// <summary>One paragraph of prose. Long enough for a real one and short enough that a page is blocks.</summary>
    public const int Paragraph = 4000;

    /// <summary>A short aside beside the prose.</summary>
    public const int Note = 500;

    /// <summary>One item of a list.</summary>
    public const int ListItem = 300;

    /// <summary>
    /// What the column holds for a list: its items, one per line. The ceiling is the items' own, with room for the
    /// newlines between them.
    /// </summary>
    public const int List = (ListItem + 1) * ArticlePolicy.MaxListItems;
}

/// <summary>What an article's own rules are bounded by, where the number is the platform's (ED-02, RP.4.4).</summary>
public static class ArticlePolicy
{
    /// <summary>
    /// How many blocks one article holds. A long guide is tens of blocks, not hundreds; past this it is a series,
    /// and a page that read a thousand blocks would be a page nobody finishes.
    /// </summary>
    public const int MaxBlocks = 200;

    /// <summary>How many items one list holds.</summary>
    public const int MaxListItems = 50;

    /// <summary>
    /// How many recipes one article embeds. The cards are read in one request of Search
    /// (<c>SearchLimits.MaxCards</c>), so this is held under that: an article whose cards could not be read in one
    /// go would draw some of them and not others.
    /// </summary>
    public const int MaxRecipes = 40;

    /// <summary>
    /// How many products one article names (GR-09, RP.4.6). The links are read in one request of Commerce
    /// (<c>AffiliateLimits.MaxIds</c>), so this is that number — and an article with more is a shop.
    /// </summary>
    public const int MaxProducts = 20;

    /// <summary>
    /// How many published articles the sitemap answers (NF-06). One file, because the desk publishes articles and
    /// not a million of them; a desk that ever reaches this gets paging in the prompt that notices, as Recipes' own
    /// sitemap has (RP.1.12).
    /// </summary>
    public const int MaxSitemapEntries = 5000;
}

/// <summary>
/// One block of an article (ED-02, RP.4.4): what it is, where it comes, and what it holds.
/// </summary>
/// <remarks>
/// <para>
/// <b>One row per block</b>, with its own id, so a save replaces the whole body without a composite key fighting the
/// order it is being rewritten in. The order a reader reads is <see cref="Position"/>, renumbered from 0 on every
/// save.
/// </para>
/// <para>
/// <b>A recipe block holds <see cref="RecipeId"/> and nothing else.</b> The title, the rating and the picture a
/// reader sees are read from Search when the page renders — there is deliberately no column here they could be
/// copied into, which is the prompt's restriction made structural. A recipe that has since left the public is simply
/// not in Search's answer, so the page draws no card for it.
/// </para>
/// <para>
/// <b>A product block holds <see cref="AffiliateLinkId"/> and nothing else</b>, for the same reason (RP.4.6): the
/// product, the shop and the address are read from Commerce when the page renders, so a link an editor turns off
/// leaves every article at once and there is no column here an old address could live on in.
/// </para>
/// <para>
/// <b>A list's items are its text, one per line</b>, and the read answers them as an array so no page splits
/// anything. One table for every kind, because a block is a block: a second table per kind would be five tables for
/// one body.
/// </para>
/// </remarks>
internal sealed class ArticleBlock
{
    /// <summary>Editorial's own id. Version 7, so rows are made in time order.</summary>
    public Guid Id { get; set; }

    /// <summary>The article this is part of.</summary>
    public Guid ItemId { get; set; }

    /// <summary>One of <see cref="ArticleBlockKinds"/>. A block's kind is the writer's, set on every save.</summary>
    public required string Kind { get; set; }

    /// <summary>Where it comes, from 0, renumbered on every save.</summary>
    public int Position { get; set; }

    /// <summary>
    /// What it says: the heading, the paragraph, the aside, or a list's items one per line. Null on a recipe and a
    /// product block, which say nothing of their own. Untrusted text wherever it is shown.
    /// </summary>
    public string? Text { get; set; }

    /// <summary>Whether a list is numbered. Null on every other kind.</summary>
    public bool? Ordered { get; set; }

    /// <summary>The recipe a card is drawn for. Null on every other kind.</summary>
    public Guid? RecipeId { get; set; }

    /// <summary>Commerce's affiliate link a product is drawn from (GR-09, RP.4.6). Null on every other kind.</summary>
    public Guid? AffiliateLinkId { get; set; }
}

/// <summary>
/// A list's items as the column holds them and as a read answers them (ED-02, RP.4.4): one per line.
/// </summary>
internal static class ArticleLists
{
    /// <summary>The items of a list block's text, blank lines dropped.</summary>
    public static IReadOnlyList<string> Items(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? []
            : [.. text.Split('\n').Select(line => line.Trim('\r', ' ', '\t')).Where(line => line.Length > 0)];

    /// <summary>Those items as the column holds them, or null when a list says nothing at all.</summary>
    public static string? Text(IReadOnlyList<string> items) =>
        items.Count == 0 ? null : string.Join('\n', items);
}
