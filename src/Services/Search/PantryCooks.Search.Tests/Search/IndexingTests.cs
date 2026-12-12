using PantryCooks.Catalog.Contracts;
using PantryCooks.Media.Contracts;
using PantryCooks.Search.Tests.Support;
using static PantryCooks.Search.Tests.Support.TestMessages;

namespace PantryCooks.Search.Tests.Search;

/// <summary>The Worker's half (RP.1.13, PC-177): the document a recipe becomes, and the index rebuilt from Search's copy.</summary>
public class IndexingTests
{
    [Fact]
    public async Task A_recipe_becomes_the_document_its_card_and_its_matching_need()
    {
        await using var search = await SearchHost.CreateAsync();
        var italian = Term(TaxonomyFacets.Cuisine, "italian", "Italian");
        var dinner = Term(TaxonomyFacets.Course, "dinner", "Dinner");
        await search.DeliverAsync(italian);
        await search.DeliverAsync(dinner);

        var onion = Guid.CreateVersion7();
        var picture = Picture();
        var recipe = Recipe(
            "Onion Tart",
            lines: ["2 onions", "1 more onion", "a pinch of salt"],
            ingredientIds: [onion, onion, null],
            terms: [italian.TermId, dinner.TermId, Guid.CreateVersion7()],
            source: "pantrypress",
            tested: true,
            totalMinutes: 75,
            picture: picture);
        await search.DeliverAsync(recipe);
        await search.RunIndexingAsync();

        var document = search.Index.Documents[recipe.RecipeId.ToString("D")];
        Assert.Equal(["Italian", "Dinner"], document.Tags);
        Assert.Equal(["cuisine:italian", "course:dinner"], document.TermKeys);
        Assert.Equal([onion.ToString("D")], document.IngredientIds);
        Assert.Equal("PantryPress", document.Byline);
        Assert.Equal((75, true), (document.TotalMinutes, document.Tested));
        Assert.Equal(Published.ToUnixTimeSeconds(), document.PublishedAt);

        // AVIF first and JPEG last, each format's renditions narrowest first, every URL Media's.
        var sources = document.Picture!.Sources;
        Assert.Equal(["avif", "webp", "jpeg"], sources.Select(source => source.Format));
        var jpegs = picture.Renditions.Where(rendition => rendition.Format == "jpeg").OrderBy(rendition => rendition.Width).ToList();
        Assert.Equal(
            $"{MediaRoutes.RenditionUrl(jpegs[0].Id)} 320w, {MediaRoutes.RenditionUrl(jpegs[1].Id)} 640w",
            sources[2].Srcset);
        Assert.Equal("A traybake on a wooden table.", document.Picture.AltText);
    }

    [Theory]
    [InlineData("editorial", "PantryCooks editors")]
    [InlineData("community", "PantryCooks community")]
    [InlineData("pantrypress", "PantryPress")]
    [InlineData("creatorpantry", "CreatorPantry")]
    public async Task The_byline_is_the_source_s_label_and_never_an_account(string source, string byline)
    {
        await using var search = await SearchHost.CreateAsync();
        var recipe = Recipe("Bylined", source: source);
        await search.DeliverAsync(recipe);
        await search.RunIndexingAsync();

        Assert.Equal(byline, search.Index.Documents[recipe.RecipeId.ToString("D")].Byline);
    }

    [Fact]
    public async Task The_bootstrap_rebuilds_an_empty_index_from_the_copy_and_leaves_a_full_one_alone()
    {
        await using var search = await SearchHost.CreateAsync();
        search.Recipes.Pages.Add([Recipe("One"), Recipe("Two"), Recipe("Three")]);
        await search.Projection(facade => facade.BackfillRecipesAsync(CancellationToken.None));
        await search.DeliverAsync(Ingredient("zucchini", ["zucchini", "courgette"]));

        // The engine lost its volume: the commands already ran, so only the rebuild brings the documents back.
        Assert.Equal(3, await search.Indexing(facade => facade.BootstrapAsync(CancellationToken.None)));
        Assert.Equal(3, search.Index.Documents.Count);
        Assert.Contains("courgette", search.Index.Synonyms["zucchini"]);
        Assert.Equal(1, search.Index.EnsureCalls);

        Assert.Equal(0, await search.Indexing(facade => facade.BootstrapAsync(CancellationToken.None)));
    }
}
