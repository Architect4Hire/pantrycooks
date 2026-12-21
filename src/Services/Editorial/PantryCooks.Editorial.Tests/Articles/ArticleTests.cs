using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Managers.Articles;
using PantryCooks.Editorial.Domain.Managers.Workflow;
using PantryCooks.Editorial.Tests.Support;

namespace PantryCooks.Editorial.Tests.Articles;

/// <summary>
/// What an article is built from (ED-02, RP.4.4): its blocks, what each may hold, and what a refused save leaves
/// behind.
/// </summary>
public sealed class ArticleTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static ArticleBlockViewModel Heading(string text) => new("heading", text, null, null, null);

    private static ArticleBlockViewModel Paragraph(string text) => new("paragraph", text, null, null, null);

    private static ArticleBlockViewModel Note(string text) => new("note", text, null, null, null);

    private static ArticleBlockViewModel List(bool ordered, params string[] items) =>
        new("list", null, items, ordered, null);

    private static ArticleBlockViewModel Recipe(Guid recipeId) => new("recipe", null, null, null, recipeId);

    [Fact]
    public async Task An_article_is_written_as_blocks_in_the_order_they_were_given()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync(slug: "braising-explained");
        var recipeId = Guid.CreateVersion7();

        var saved = await editorial.SavedArticleAsync(
            draft.Id,
            draft.Version,
            "Braising, explained",
            "braising-explained",
            "Low, slow and covered.",
            [
                Heading("Why it works"),
                Paragraph("Collagen melts at a temperature water never leaves."),
                List(ordered: false, "A heavy pot", "A tight lid"),
                Recipe(recipeId),
                Note("Salt it the night before."),
            ]);

        Assert.Equal(
            ["heading", "paragraph", "list", "recipe", "note"],
            saved.Blocks.Select(block => block.Kind));

        // Every field a kind does not use is null, so no page guesses from a blank.
        var list = saved.Blocks[2];
        Assert.Equal(["A heavy pot", "A tight lid"], list.Items);
        Assert.False(list.Ordered);
        Assert.Null(list.Text);

        // A recipe block holds the recipe and nothing else: there is no column the title, the rating or the picture
        // could be copied into, which is what makes "never a stale copy" structural.
        var recipe = saved.Blocks[3];
        Assert.Equal(recipeId, recipe.RecipeId);
        Assert.Null(recipe.Text);
        Assert.Null(recipe.Items);

        // And the rows are numbered from 0 in that order, whatever order they come back in.
        Assert.Equal([0, 1, 2, 3, 4], (await editorial.BlockRowsAsync(draft.Id)).Select(row => row.Position));
    }

    [Fact]
    public async Task A_product_holds_the_affiliate_links_id_and_nothing_else_on_the_desk_and_on_the_page()
    {
        // GR-09, RP.4.6: the product, the shop and the address are Commerce's, read when the page renders, so a link an
        // editor turns off leaves every article at once.
        await using var editorial = await EditorialHost.CreateAsync();
        var link = Guid.CreateVersion7();

        var published = await editorial.ArticlePublishedAsync(blocks:
        [
            Paragraph("The pot matters most."),
            new("product", "ignored", ["ignored"], true, Guid.CreateVersion7(), link),
        ]);
        var page = (await editorial.PublicArticleAsync("braising-explained")).Value!;

        var expected = new ArticleBlockServiceModel("product", null, null, null, null, link);
        Assert.Equal(expected, published.Blocks[1]);
        Assert.Equal(expected, page.Blocks[1]);
        Assert.Null(page.Blocks[0].AffiliateLinkId);
    }

    [Fact]
    public async Task A_product_with_no_link_and_more_products_than_one_read_answers_for_are_refused()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync(slug: "braising-explained");

        Task<BuildingBlocks.Results.OperationResult<ArticleDeskServiceModel>> Save(int products, Guid? link) =>
            editorial.Articles(desk => desk.SaveAsync(
                draft.Id,
                new SaveArticleViewModel(draft.Version, "Braising, explained", null, null,
                    [.. Enumerable.Range(0, products).Select(_ => new ArticleBlockViewModel("product", null, null, null, null, link))]),
                Cancel));

        foreach (var nothing in new Guid?[] { null, Guid.Empty })
        {
            var unchosen = await Save(1, nothing);
            Assert.Equal(ArticleErrorCodes.Invalid, unchosen.Error?.Code);
            Assert.Contains("blocks[0].affiliateLinkId", unchosen.Error!.FieldErrors.Keys);
        }

        var tooMany = await Save(ArticlePolicy.MaxProducts + 1, Guid.CreateVersion7());
        Assert.Equal(ArticleErrorCodes.Invalid, tooMany.Error?.Code);
        Assert.Contains("blocks", tooMany.Error!.FieldErrors.Keys);

        Assert.True((await Save(ArticlePolicy.MaxProducts, Guid.CreateVersion7())).Succeeded);
    }

    [Fact]
    public async Task A_save_replaces_the_whole_body_and_an_omitted_body_leaves_it_alone()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync(slug: "braising-explained");

        var first = await editorial.SavedArticleAsync(
            draft.Id, draft.Version, "Braising", blocks: [Heading("One"), Paragraph("Two")]);

        // A save about the title must not destroy a body that cannot be put back (PC-116's rule).
        var again = await editorial.SavedArticleAsync(draft.Id, first.Item.Version, "Braising, explained");

        Assert.Equal(2, again.Blocks.Count);
        Assert.Equal("Braising, explained", again.Item.Title);

        var replaced = await editorial.SavedArticleAsync(
            draft.Id, again.Item.Version, "Braising, explained", blocks: [Paragraph("Only this.")]);

        Assert.Equal(["paragraph"], replaced.Blocks.Select(block => block.Kind));
        Assert.Single(await editorial.BlockRowsAsync(draft.Id));
    }

    [Fact]
    public async Task An_explicit_empty_body_empties_the_article()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync(slug: "braising-explained");
        var written = await editorial.SavedArticleAsync(
            draft.Id, draft.Version, "Braising", blocks: [Paragraph("Something.")]);

        var emptied = await editorial.SavedArticleAsync(
            draft.Id, written.Item.Version, "Braising", blocks: []);

        Assert.Empty(emptied.Blocks);
        Assert.Empty(await editorial.BlockRowsAsync(draft.Id));
    }

    [Theory]
    [InlineData("quote", null, "blocks[0].kind")]
    [InlineData("heading", "", "blocks[0].text")]
    [InlineData("paragraph", "   ", "blocks[0].text")]
    [InlineData("note", "", "blocks[0].text")]
    public async Task A_block_the_desk_cannot_hold_is_refused_on_its_own_field(
        string kind, string? text, string field)
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync(slug: "braising-explained");

        var refused = await editorial.Articles(desk => desk.SaveAsync(
            draft.Id,
            new SaveArticleViewModel(
                draft.Version, "Braising", null, null, [new ArticleBlockViewModel(kind, text, null, null, null)]),
            Cancel));

        // The field says which block and which part of it, so the editor's own form can show it beside what was
        // typed.
        Assert.Equal(ArticleErrorCodes.Invalid, refused.Error?.Code);
        Assert.Contains(field, refused.Error!.FieldErrors.Keys);
    }

    [Fact]
    public async Task A_recipe_block_with_no_recipe_and_a_list_with_no_items_are_both_refused()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync(slug: "braising-explained");

        var noRecipe = await editorial.Articles(desk => desk.SaveAsync(
            draft.Id,
            new SaveArticleViewModel(draft.Version, "Braising", null, null, [Recipe(Guid.Empty)]),
            Cancel));

        var noItems = await editorial.Articles(desk => desk.SaveAsync(
            draft.Id,
            new SaveArticleViewModel(draft.Version, "Braising", null, null, [List(ordered: true)]),
            Cancel));

        Assert.Contains("blocks[0].recipeId", noRecipe.Error!.FieldErrors.Keys);
        Assert.Contains("blocks[0].items", noItems.Error!.FieldErrors.Keys);
    }

    [Fact]
    public async Task A_refused_save_writes_neither_the_body_nor_the_title_that_travelled_with_it()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync(slug: "braising-explained");
        await editorial.SavedArticleAsync(draft.Id, draft.Version, "Braising", blocks: [Paragraph("Kept.")]);

        var standing = await editorial.ReadArticleAsync(draft.Id);

        var refused = await editorial.Articles(desk => desk.SaveAsync(
            draft.Id,
            new SaveArticleViewModel(
                standing.Item.Version, "A new title", null, null, [Paragraph("Fine."), Heading("")]),
            Cancel));

        Assert.Equal(ArticleErrorCodes.Invalid, refused.Error?.Code);

        var after = await editorial.ReadArticleAsync(draft.Id);
        Assert.Equal("Braising", after.Item.Title);
        Assert.Equal(["Kept."], after.Blocks.Select(block => block.Text));
    }

    [Fact]
    public async Task More_blocks_and_more_recipes_than_an_article_holds_are_refused()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync(slug: "braising-explained");

        var tooMany = await editorial.Articles(desk => desk.SaveAsync(
            draft.Id,
            new SaveArticleViewModel(
                draft.Version,
                "Braising",
                null,
                null,
                [.. Enumerable.Range(0, ArticlePolicy.MaxBlocks + 1).Select(at => Paragraph($"Block {at}."))]),
            Cancel));

        // The cards are read in one request of Search, so an article past its ceiling would draw some of its cards
        // and not others.
        var tooManyRecipes = await editorial.Articles(desk => desk.SaveAsync(
            draft.Id,
            new SaveArticleViewModel(
                draft.Version,
                "Braising",
                null,
                null,
                [.. Enumerable.Range(0, ArticlePolicy.MaxRecipes + 1).Select(_ => Recipe(Guid.CreateVersion7()))]),
            Cancel));

        Assert.Contains("blocks", tooMany.Error!.FieldErrors.Keys);
        Assert.Contains("blocks", tooManyRecipes.Error!.FieldErrors.Keys);
    }

    [Fact]
    public async Task An_article_that_is_no_longer_a_draft_cannot_be_changed_and_a_stale_save_writes_nothing()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync(slug: "braising-explained");
        var written = await editorial.SavedArticleAsync(
            draft.Id, draft.Version, "Braising", blocks: [Paragraph("Kept.")]);

        var stale = await editorial.Articles(desk => desk.SaveAsync(
            draft.Id,
            new SaveArticleViewModel(written.Item.Version + 1, "Braising", null, null, []),
            Cancel));

        Assert.Equal(EditorialErrorCodes.Stale, stale.Error?.Code);
        Assert.Single((await editorial.ReadArticleAsync(draft.Id)).Blocks);

        var submitted = await editorial.MovedAsync(draft.Id, written.Item.Version, EditorialTransitions.Submit);

        var sent = await editorial.AsEditor().Articles(desk => desk.SaveAsync(
            draft.Id,
            new SaveArticleViewModel(submitted.Version, "Braising", null, null, []),
            Cancel));

        Assert.Equal(EditorialErrorCodes.StateConflict, sent.Error?.Code);
        Assert.Single((await editorial.AsEditor().ReadArticleAsync(draft.Id)).Blocks);
    }

    [Fact]
    public async Task One_writer_does_not_change_anothers_article_and_the_whole_desk_reads_it()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync(slug: "braising-explained");
        await editorial.SavedArticleAsync(draft.Id, draft.Version, "Braising", blocks: [Paragraph("Theirs.")]);

        foreach (var role in EditorialRoles.All)
        {
            var read = await editorial
                .As(Guid.CreateVersion7(), role)
                .Articles(desk => desk.GetAsync(draft.Id, Cancel));

            Assert.True(read.Succeeded, $"{role}: {read.Error?.Code}");
            Assert.Equal(["Theirs."], read.Value!.Blocks.Select(block => block.Text));
        }

        var refused = await editorial
            .AsWriter(editorial.OtherWriterAccountId)
            .Articles(desk => desk.SaveAsync(
                draft.Id,
                new SaveArticleViewModel(2, "Not mine to write", null, null, []),
                Cancel));

        Assert.Equal(EditorialErrorCodes.NotTheirs, refused.Error?.Code);
    }

    [Fact]
    public async Task A_piece_that_is_not_an_article_is_not_found_on_the_articles_route()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var menu = await editorial.AsWriter().DraftedAsync(kind: EditorialKinds.Menu, slug: "weeknight-week");

        var read = await editorial.Articles(desk => desk.GetAsync(menu.Id, Cancel));
        var missing = await editorial.Articles(desk => desk.GetAsync(Guid.CreateVersion7(), Cancel));

        // A menu read as an article would be drawn as one.
        Assert.Equal(ArticleErrorCodes.NotFound, read.Error?.Code);
        Assert.Equal(ArticleErrorCodes.NotFound, missing.Error?.Code);
    }
}
