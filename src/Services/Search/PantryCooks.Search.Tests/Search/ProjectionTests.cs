using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Search.Contracts;
using PantryCooks.Search.Tests.Support;
using static PantryCooks.Search.Tests.Support.TestMessages;

namespace PantryCooks.Search.Tests.Search;

/// <summary>
/// Search's copies (RP.1.13): every message is applied once, newer than what is held or not at all, and every change
/// writes the index's work to the outbox in the same transaction — so the index is written by the Worker, never on the
/// thread that received the change.
/// </summary>
public class ProjectionTests
{
    [Fact]
    public async Task A_published_recipe_is_copied_and_its_indexing_is_written_with_it()
    {
        await using var search = await SearchHost.CreateAsync();
        var recipe = Recipe("Weeknight Chicken Traybake", lines: ["4 chicken thighs", "2 courgettes"]);

        Assert.Equal(DeliveryKind.Completed, (await search.DeliverAsync(recipe)).Kind);

        Assert.Equal("Weeknight Chicken Traybake", await search.TitleOfAsync(recipe.RecipeId));
        var command = Assert.Single(await search.CommandsAsync());
        Assert.Equal("Search.IndexRecipes.v1", command.EventType);
        Assert.Equal([recipe.RecipeId], SearchHost.Read<IndexRecipesV1>(command).RecipeIds);

        // Nothing reached the engine until the Worker ran the command.
        Assert.Empty(search.Index.Documents);
        await search.RunIndexingAsync();
        var document = Assert.Single(search.Index.Documents.Values);
        Assert.Equal(["4 chicken thighs", "2 courgettes"], document.Ingredients);
        Assert.Equal("PantryCooks editors", document.Byline);
    }

    [Fact]
    public async Task An_older_or_repeated_revision_changes_nothing()
    {
        await using var search = await SearchHost.CreateAsync();
        var id = Guid.CreateVersion7();

        await search.DeliverAsync(Recipe("Second Title", id, revision: 2));
        await search.DeliverAsync(Recipe("First Title", id, revision: 1));
        await search.DeliverAsync(Recipe("Second Title Again", id, revision: 2));

        Assert.Equal("Second Title", await search.TitleOfAsync(id));
        Assert.Single(await search.CommandsAsync());
    }

    [Theory]
    [InlineData("imported")]
    [InlineData("ai-adapted")]
    [InlineData("someone-elses")]
    public async Task A_recipe_from_a_private_or_unknown_source_is_dead_lettered_and_never_copied(string source)
    {
        await using var search = await SearchHost.CreateAsync();

        var delivered = await search.DeliverAsync(Recipe("Private Copy", source: source));

        Assert.Equal(DeliveryKind.DeadLettered, delivered.Kind);
        Assert.Equal(0, await search.DocumentCountAsync());
        Assert.Empty(await search.CommandsAsync());
    }

    [Fact]
    public async Task A_term_renamed_or_retired_indexes_again_every_recipe_that_names_it()
    {
        await using var search = await SearchHost.CreateAsync();
        var italian = Term(TaxonomyFacets.Cuisine, "italian", "Italian");
        await search.DeliverAsync(italian);

        var named = Recipe("Pasta al Limone", terms: [italian.TermId]);
        var other = Recipe("Plain Rice");
        await search.DeliverAsync(named);
        await search.DeliverAsync(other);
        await search.RunIndexingAsync();
        Assert.Equal(["Italian"], search.Index.Documents[named.RecipeId.ToString("D")].Tags);

        await search.DeliverAsync(italian with { Version = 2, Names = [new TaxonomyTermNameV1("en-US", "Italian food")] });
        var reindex = (await search.CommandsAsync()).Last();
        Assert.Equal([named.RecipeId], SearchHost.Read<IndexRecipesV1>(reindex).RecipeIds);
        await search.RunIndexingAsync();
        Assert.Equal(["Italian food"], search.Index.Documents[named.RecipeId.ToString("D")].Tags);

        // A retired term is shown to no visitor (PC-132), so no search matches it either.
        await search.DeliverAsync(italian with { Version = 3, State = TaxonomyTermStates.Retired });
        await search.RunIndexingAsync();
        Assert.Empty(search.Index.Documents[named.RecipeId.ToString("D")].Tags);
    }

    [Fact]
    public async Task An_ingredient_whose_words_change_replaces_the_synonyms_and_one_that_does_not_changes_nothing()
    {
        await using var search = await SearchHost.CreateAsync();
        var zucchini = Ingredient("zucchini", ["zucchini", "zucchinis", "courgette", "courgettes"]);

        await search.DeliverAsync(zucchini);
        Assert.Equal("Search.SyncSynonyms.v1", Assert.Single(await search.CommandsAsync()).EventType);
        await search.RunIndexingAsync();
        Assert.Contains("zucchini", search.Index.Synonyms["courgette"]);

        // A newer version with the same words: nothing for the index to do.
        await search.DeliverAsync(zucchini with { Version = 2 });
        Assert.Single(await search.CommandsAsync());

        // Retired: its words mean nothing any more.
        await search.DeliverAsync(zucchini with { Version = 3, State = IngredientStates.Retired });
        await search.RunIndexingAsync();
        Assert.False(search.Index.Synonyms.ContainsKey("courgette"));
    }

    [Fact]
    public async Task The_backfill_fills_an_empty_copy_and_never_reads_recipes_into_one_that_holds_any()
    {
        await using var search = await SearchHost.CreateAsync();
        search.Recipes.Pages.Add([Recipe("One"), Recipe("Two")]);
        search.Recipes.Pages.Add([Recipe("Three"), Recipe("Private", source: "imported")]);

        Assert.Equal(3, await search.Projection(facade => facade.BackfillRecipesAsync(CancellationToken.None)));
        Assert.Equal(3, await search.DocumentCountAsync());
        var calls = search.Recipes.Calls;

        // One command a page, not one a recipe.
        Assert.Equal(2, (await search.CommandsAsync()).Count);

        Assert.Equal(0, await search.Projection(facade => facade.BackfillRecipesAsync(CancellationToken.None)));
        Assert.Equal(calls, search.Recipes.Calls);
    }

    [Fact]
    public async Task A_backfill_that_stops_part_way_resumes_after_the_last_page_it_committed()
    {
        await using var search = await SearchHost.CreateAsync();
        search.Recipes.Pages.Add([Recipe("One"), Recipe("Two")]);
        search.Recipes.Pages.Add([Recipe("Three")]);
        search.Recipes.Pages.Add([Recipe("Four")]);
        search.Recipes.FailOnPage = 1;

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            search.Projection(facade => facade.BackfillRecipesAsync(CancellationToken.None)));
        Assert.Equal(2, await search.DocumentCountAsync());

        // The copy is not empty, and the fill is still not finished: it goes on from page two, not from nothing.
        Assert.Equal(2, await search.Projection(facade => facade.BackfillRecipesAsync(CancellationToken.None)));
        Assert.Equal(4, await search.DocumentCountAsync());
        Assert.Equal(0, await search.Projection(facade => facade.BackfillRecipesAsync(CancellationToken.None)));
    }

    [Fact]
    public async Task A_term_whose_key_changes_indexes_its_recipes_again()
    {
        await using var search = await SearchHost.CreateAsync();
        var term = Term(TaxonomyFacets.Cuisine, "italian", "Italian");
        await search.DeliverAsync(term);
        var recipe = Recipe("Risotto", terms: [term.TermId]);
        await search.DeliverAsync(recipe);
        await search.RunIndexingAsync();

        await search.DeliverAsync(term with { Version = 2, Key = "italian-food" });
        await search.RunIndexingAsync();

        Assert.Equal(["cuisine:italian-food"], search.Index.Documents[recipe.RecipeId.ToString("D")].TermKeys);
    }

    [Fact]
    public async Task The_catalog_backfill_meets_the_events_by_the_same_version_rule()
    {
        await using var search = await SearchHost.CreateAsync();
        var zucchini = Ingredient("zucchini", ["zucchini", "courgette"], version: 2);
        await search.DeliverAsync(zucchini);

        // Catalog's read still says version 1: older than the copy, so nothing changes.
        search.Catalog.Ingredients.Add(new IngredientV1(
            zucchini.IngredientId, "zucchini", IngredientStates.Active, null, 1, zucchini.Names, [zucchini.Words[0]]));
        search.Catalog.Terms.Add(new TaxonomyTermV1(Guid.CreateVersion7(), TaxonomyFacets.Course, "dinner", TaxonomyTermStates.Active, 1, [new TaxonomyTermNameV1("en-US", "Dinner")]));

        Assert.Equal(1, await search.Projection(facade => facade.BackfillCatalogAsync(CancellationToken.None)));
        await search.RunIndexingAsync();
        Assert.Contains("zucchini", search.Index.Synonyms["courgette"]);
    }
}
