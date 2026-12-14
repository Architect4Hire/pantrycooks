using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Search.Tests.Support;
using static PantryCooks.Search.Tests.Support.TestMessages;

namespace PantryCooks.Search.Tests.Search;

/// <summary>
/// A recipe that has left the public (RP.3.2): moderation hid it, or an editor retired it. It goes out of Search's
/// copy and out of the index, so it leaves the search, the hubs and the home feed — the removal path RP.1.13 and
/// RP.1.18 both recorded as waiting for this prompt.
/// </summary>
public class RemovalTests
{
    private static RecipeHiddenV1 Hidden(Guid recipeId, long revision = 2, string slug = "gone", string state = "hidden") =>
        new(recipeId, revision, slug, state, Published.AddHours(1));

    [Fact]
    public async Task A_hidden_recipe_leaves_the_copy_and_the_index()
    {
        await using var search = await SearchHost.CreateAsync();
        var recipe = Recipe("Courgette soup", slug: "courgette-soup");
        await search.DeliverAsync(recipe);
        await search.RunIndexingAsync();
        Assert.Contains(recipe.RecipeId.ToString("D"), search.Index.Documents.Keys);

        var delivered = await search.DeliverAsync(Hidden(recipe.RecipeId, slug: "courgette-soup"));
        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        // The copy goes first, and the command to write the index again goes with it in the same transaction.
        await search.RunIndexingAsync();

        Assert.DoesNotContain(recipe.RecipeId.ToString("D"), search.Index.Documents.Keys);
        Assert.Empty((await search.SearchAsync("courgette")).Value!.Results);
    }

    [Fact]
    public async Task A_publication_still_in_flight_when_it_was_hidden_cannot_put_it_back()
    {
        await using var search = await SearchHost.CreateAsync();
        var recipe = Recipe("Courgette soup", revision: 3, slug: "courgette-soup");
        await search.DeliverAsync(recipe);
        await search.RunIndexingAsync();

        Assert.Equal(DeliveryKind.Completed, (await search.DeliverAsync(Hidden(recipe.RecipeId, revision: 4))).Kind);
        await search.RunIndexingAsync();

        // An older message about the same recipe, delivered after the hiding: the tombstone recognises it.
        var older = Recipe("Courgette soup", id: recipe.RecipeId, revision: 3, slug: "courgette-soup");
        Assert.Equal(DeliveryKind.Completed, (await search.DeliverAsync(older)).Kind);
        await search.RunIndexingAsync();

        Assert.DoesNotContain(recipe.RecipeId.ToString("D"), search.Index.Documents.Keys);
        Assert.Empty((await search.SearchAsync("courgette")).Value!.Results);
    }

    [Fact]
    public async Task A_recipe_moderation_lets_back_is_indexed_again()
    {
        await using var search = await SearchHost.CreateAsync();
        var recipe = Recipe("Courgette soup", revision: 3, slug: "courgette-soup");
        await search.DeliverAsync(recipe);
        await search.RunIndexingAsync();

        await search.DeliverAsync(Hidden(recipe.RecipeId, revision: 4));
        await search.RunIndexingAsync();

        // A later publication is newer than the hiding, so the tombstone goes with it.
        var again = Recipe("Courgette soup", id: recipe.RecipeId, revision: 5, slug: "courgette-soup");
        Assert.Equal(DeliveryKind.Completed, (await search.DeliverAsync(again)).Kind);
        await search.RunIndexingAsync();

        Assert.Contains(recipe.RecipeId.ToString("D"), search.Index.Documents.Keys);
        Assert.Single((await search.SearchAsync("courgette")).Value!.Results);
    }

    [Fact]
    public async Task The_same_hiding_delivered_twice_changes_nothing_the_second_time()
    {
        await using var search = await SearchHost.CreateAsync();
        var recipe = Recipe("Courgette soup", slug: "courgette-soup");
        await search.DeliverAsync(recipe);
        await search.RunIndexingAsync();

        var message = Hidden(recipe.RecipeId);
        Assert.Equal(DeliveryKind.Completed, (await search.DeliverAsync(message)).Kind);
        Assert.Equal(DeliveryKind.Completed, (await search.DeliverAsync(message)).Kind);

        await search.RunIndexingAsync();
        Assert.DoesNotContain(recipe.RecipeId.ToString("D"), search.Index.Documents.Keys);
    }

    [Fact]
    public async Task A_recipe_Search_never_held_is_still_taken_out_of_the_index()
    {
        await using var search = await SearchHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();

        // Search's copy may not hold it — a recipe published before Search's fill reached it, hidden before the fill
        // did. The removal is still recorded, so the fill cannot write it afterwards.
        var delivered = await search.DeliverAsync(Hidden(recipeId));

        Assert.Equal(DeliveryKind.Completed, delivered.Kind);
        await search.RunIndexingAsync();

        var publication = Recipe("Never held", id: recipeId, revision: 1);
        Assert.Equal(DeliveryKind.Completed, (await search.DeliverAsync(publication)).Kind);
        await search.RunIndexingAsync();

        Assert.DoesNotContain(recipeId.ToString("D"), search.Index.Documents.Keys);
    }

    [Fact]
    public async Task A_hiding_that_names_no_recipe_is_dead_lettered()
    {
        await using var search = await SearchHost.CreateAsync();

        var delivered = await search.DeliverAsync(Hidden(Guid.Empty));

        Assert.Equal(DeliveryKind.DeadLettered, delivered.Kind);
    }

    [Fact]
    public async Task A_hidden_recipe_leaves_the_trending_row()
    {
        await using var search = await SearchHost.CreateAsync();
        var recipe = Recipe("Courgette soup", slug: "courgette-soup");
        await search.DeliverAsync(recipe);
        await search.RunIndexingAsync();

        Assert.Equal(DeliveryKind.Completed, (await search.DeliverAsync(Hidden(recipe.RecipeId))).Kind);

        Assert.Empty(await search.Host.QueryAsync(async context =>
            await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
                context.TrendingRecipes.Where(trending => trending.RecipeId == recipe.RecipeId))));
    }
}
