using PantryCooks.Editorial.Domain.Managers.Articles;
using PantryCooks.Editorial.Domain.Managers.Contributors;
using PantryCooks.Editorial.Domain.Managers.Workflow;
using PantryCooks.Editorial.Tests.Support;

namespace PantryCooks.Editorial.Tests.Articles;

/// <summary>
/// An article's public page (ED-02, RP.4.4) and the sitemap's read of every published one (NF-06): what a visitor is
/// and is not told.
/// </summary>
public sealed class ArticlePageTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static ArticleBlockViewModel Paragraph(string text) => new("paragraph", text, null, null, null);

    private static ArticleBlockViewModel Recipe(Guid recipeId) => new("recipe", null, null, null, recipeId);

    [Fact]
    public async Task A_published_article_answers_its_words_and_its_blocks_in_order()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();

        await editorial.ArticlePublishedAsync(blocks:
        [
            Paragraph("Collagen melts at a temperature water never leaves."),
            Recipe(recipeId),
            new ArticleBlockViewModel("list", null, ["A heavy pot", "A tight lid"], true, null),
        ]);

        var page = await editorial.PublicArticleAsync("braising-explained");

        Assert.True(page.Succeeded, page.Error?.Code);
        Assert.Equal("Braising, explained", page.Value!.Title);
        Assert.Equal("Low, slow and covered.", page.Value.Summary);
        Assert.NotNull(page.Value.PublishedAt);
        Assert.Equal(["paragraph", "recipe", "list"], page.Value.Blocks.Select(block => block.Kind));

        // The recipe's id and nothing else: the title, the rating and the picture a reader sees are Search's to
        // answer when the page renders (the prompt's restriction).
        var recipe = page.Value.Blocks[1];
        Assert.Equal(recipeId, recipe.RecipeId);
        Assert.Null(recipe.Text);

        // A list's items are answered as items, so no page splits anything.
        Assert.Equal(["A heavy pot", "A tight lid"], page.Value.Blocks[2].Items);
        Assert.True(page.Value.Blocks[2].Ordered);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(EditorialTransitions.Submit)]
    [InlineData(EditorialTransitions.Approve)]
    public async Task An_article_the_desk_has_not_published_is_the_same_404_as_an_address_nobody_has_taken(
        string? upTo)
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync(slug: "braising-explained");
        var written = await editorial.SavedArticleAsync(
            draft.Id, draft.Version, "Braising, explained", blocks: [Paragraph("Not yours to read yet.")]);
        var version = written.Item.Version;

        if (upTo is not null)
        {
            var submitted = await editorial.MovedAsync(draft.Id, version, EditorialTransitions.Submit);

            if (upTo == EditorialTransitions.Approve)
            {
                await editorial.AsEditor().MovedAsync(submitted.Id, submitted.Version, EditorialTransitions.Approve);
            }
        }

        var waiting = await editorial.PublicArticleAsync("braising-explained");
        var nobody = await editorial.PublicArticleAsync("nothing-here-at-all");

        // One answer for all of them, so the address cannot be used to learn what the desk is working on.
        Assert.Equal(ArticleErrorCodes.NotFound, waiting.Error?.Code);
        Assert.Equal(ArticleErrorCodes.NotFound, nobody.Error?.Code);
    }

    [Fact]
    public async Task An_archived_article_leaves_the_public_and_leaves_the_sitemap()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var article = await editorial.ArticlePublishedAsync(blocks: [Paragraph("Read while it lasts.")]);

        Assert.Equal(
            ["braising-explained"],
            (await editorial.ArticleSitemapAsync()).Entries.Select(entry => entry.Slug));

        await editorial.AsPublisher().MovedAsync(
            article.Item.Id, article.Item.Version, EditorialTransitions.Archive);

        Assert.Equal(
            ArticleErrorCodes.NotFound,
            (await editorial.PublicArticleAsync("braising-explained")).Error?.Code);

        // A sitemap lists published, visible content only (`.claude/rules/seo-ssr.md`).
        Assert.Empty((await editorial.ArticleSitemapAsync()).Entries);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Braising Explained")]
    [InlineData("../admin/cms")]
    public async Task An_address_that_is_not_an_address_is_the_same_404(string? slug)
    {
        await using var editorial = await EditorialHost.CreateAsync();
        await editorial.ArticlePublishedAsync();

        Assert.Equal(ArticleErrorCodes.NotFound, (await editorial.PublicArticleAsync(slug)).Error?.Code);
    }

    [Fact]
    public async Task A_contributor_page_at_the_same_address_is_not_an_article()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        await editorial.ContributorPublishedAsync("Ana Reyes", "ana-reyes");

        // Every read of an article says Kind == article, so a contributor's published page is not drawn as one even
        // where the two share an address (a slug is unique per kind, PC-366).
        Assert.Equal(ArticleErrorCodes.NotFound, (await editorial.PublicArticleAsync("ana-reyes")).Error?.Code);
        Assert.Empty((await editorial.ArticleSitemapAsync()).Entries);
    }

    [Fact]
    public async Task The_page_carries_the_names_under_the_title_and_links_only_the_published_ones()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var published = await editorial.ContributorPublishedAsync("Ana Reyes", "ana-reyes");
        var waiting = await editorial.AsWriter().ContributorDraftedAsync("Sam Okafor", "sam-okafor");

        var draft = await editorial.AsWriter().DraftedAsync(slug: "braising-explained");
        await editorial.SavedArticleAsync(
            draft.Id, draft.Version, "Braising, explained", blocks: [Paragraph("Words.")]);

        var standing = await editorial.ReadArticleAsync(draft.Id);
        var byline = await editorial.Desk(desk => desk.SaveAsync(
            draft.Id,
            new SaveEditorialItemViewModel(
                standing.Item.Version, "Braising, explained", null, null,
                [published.Item.Id, waiting.Item.Id]),
            Cancel));

        Assert.True(byline.Succeeded, byline.Error?.Code);

        var submitted = await editorial.MovedAsync(
            draft.Id, byline.Value!.Item.Version, EditorialTransitions.Submit);
        var approved = await editorial.AsEditor().MovedAsync(
            submitted.Id, submitted.Version, EditorialTransitions.Approve);
        await editorial.AsPublisher().MovedAsync(approved.Id, approved.Version, EditorialTransitions.Publish);

        var page = await editorial.PublicArticleAsync("braising-explained");

        // A byline links to a profile only when it is public (ED-09, RP.4.3), and the server says which.
        Assert.True(page.Succeeded, page.Error?.Code);
        Assert.Equal(["Ana Reyes", "Sam Okafor"], page.Value!.Byline.Select(name => name.Name));
        Assert.Equal([true, false], page.Value.Byline.Select(name => name.Linked));
    }

    [Fact]
    public async Task An_article_the_byline_of_which_nobody_set_carries_no_names()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        await editorial.ArticlePublishedAsync(blocks: [Paragraph("Nobody's name on it.")]);

        var page = await editorial.PublicArticleAsync("braising-explained");

        Assert.True(page.Succeeded, page.Error?.Code);
        Assert.Empty(page.Value!.Byline);
    }

    [Fact]
    public async Task The_sitemap_answers_every_published_article_newest_change_first()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        await editorial.ArticlePublishedAsync("braising-explained", "Braising, explained");
        await editorial.ArticlePublishedAsync("stock-from-scratch", "Stock from scratch");

        var sitemap = await editorial.ArticleSitemapAsync();

        Assert.Equal(["stock-from-scratch", "braising-explained"], sitemap.Entries.Select(entry => entry.Slug));
        Assert.All(sitemap.Entries, entry => Assert.NotEqual(default, entry.LastModified));
    }

    [Fact]
    public void A_bylines_shape_on_an_article_is_the_one_a_contributor_answers_with()
    {
        // One byline model for every piece (ED-09, RP.4.3): a second shape on an article's page would be a second
        // answer to "is this name a link".
        Assert.Equal(
            typeof(IReadOnlyList<ContributorBylineServiceModel>),
            typeof(ArticlePageServiceModel).GetProperty(nameof(ArticlePageServiceModel.Byline))!.PropertyType);
    }
}
