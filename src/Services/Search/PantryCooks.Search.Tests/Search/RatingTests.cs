using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Search.Contracts;
using PantryCooks.Search.Domain.Managers.Querying;
using PantryCooks.Search.Tests.Support;
using static PantryCooks.Search.Tests.Support.TestMessages;

namespace PantryCooks.Search.Tests.Search;

/// <summary>
/// The rating figures every card draws (CM-03, RP.3.7): Community's, copied into Search's own store and written into
/// the index, never worked out here.
/// </summary>
public class RatingTests
{
    [Fact]
    public async Task A_rating_is_copied_and_the_recipe_document_is_written_again()
    {
        await using var search = await SearchHost.CreateAsync();
        var recipe = Recipe("Courgette Soup");

        await search.DeliverAsync(recipe);
        await search.RunIndexingAsync();

        Assert.Equal(DeliveryKind.Completed, (await search.DeliverAsync(Rating(recipe.RecipeId, 4.5m, 12, 3))).Kind);

        var command = (await search.CommandsAsync())[^1];
        Assert.Equal("Search.IndexRecipes.v1", command.EventType);
        Assert.Equal([recipe.RecipeId], SearchHost.Read<IndexRecipesV1>(command).RecipeIds);

        await search.RunIndexingAsync();
        var document = Assert.Single(search.Index.Documents.Values);
        Assert.Equal(4.5, document.Rating);
        Assert.Equal(12, document.RatingCount);

        // And the card carries the figures as Community worked them out, rounded nowhere else.
        var answer = await search.SearchAsync("courgette");
        Assert.True(answer.Succeeded, answer.Error?.Code);
        var card = Assert.Single(answer.Value!.Results);
        Assert.Equal(4.5m, card.Rating);
        Assert.Equal(12, card.RatingCount);
    }

    [Fact]
    public async Task A_recipe_nobody_has_rated_carries_no_rating_on_its_card()
    {
        await using var search = await SearchHost.CreateAsync();
        await search.DeliverAsync(Recipe("Plain Rice"));
        await search.RunIndexingAsync();

        var answer = await search.SearchAsync("rice");
        var card = Assert.Single(answer.Value!.Results);

        // Null, never 0: a card draws no stars rather than five empty ones.
        Assert.Null(card.Rating);
        Assert.Equal(0, card.RatingCount);
    }

    [Fact]
    public async Task An_older_or_repeated_revision_changes_nothing()
    {
        await using var search = await SearchHost.CreateAsync();
        var recipe = Recipe("Soda Bread");

        await search.DeliverAsync(recipe);
        await search.RunIndexingAsync();

        await search.DeliverAsync(Rating(recipe.RecipeId, 5m, 2, revision: 2));
        await search.DeliverAsync(Rating(recipe.RecipeId, 1m, 9, revision: 1));
        await search.RunIndexingAsync();

        var document = Assert.Single(search.Index.Documents.Values);
        Assert.Equal(5, document.Rating);
        Assert.Equal(2, document.RatingCount);
    }

    [Fact]
    public async Task A_rating_for_a_recipe_Search_does_not_hold_is_kept_for_when_it_arrives()
    {
        await using var search = await SearchHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();

        // A rating written while the recipe was hidden, or before its publication was delivered.
        Assert.Equal(DeliveryKind.Completed, (await search.DeliverAsync(Rating(recipeId, 4m, 6))).Kind);

        // Nothing to index yet: a document that cannot be built is not asked for.
        Assert.Empty(await search.CommandsAsync());

        await search.DeliverAsync(Recipe("Late Arrival", recipeId));
        await search.RunIndexingAsync();

        var document = Assert.Single(search.Index.Documents.Values);
        Assert.Equal(4, document.Rating);
        Assert.Equal(6, document.RatingCount);
    }

    [Fact]
    public async Task A_rating_after_a_recipe_is_hidden_does_not_put_it_back_in_the_index()
    {
        await using var search = await SearchHost.CreateAsync();
        var recipe = Recipe("Taken Down");

        await search.DeliverAsync(recipe);
        await search.RunIndexingAsync();
        Assert.Single(search.Index.Documents.Values);

        await search.DeliverAsync(new PantryCooks.Recipes.Contracts.RecipeHiddenV1(
            recipe.RecipeId, 2, recipe.Slug, "hidden", Published));
        await search.RunIndexingAsync();
        Assert.Empty(search.Index.Documents.Values);

        // A cook's rating arriving after the recipe was taken down: the figures are kept, and nothing asks the Worker
        // to write a document that cannot be built — a hidden recipe does not come back because somebody rated it.
        Assert.Equal(DeliveryKind.Completed, (await search.DeliverAsync(Rating(recipe.RecipeId, 5m, 3, revision: 2))).Kind);
        await search.RunIndexingAsync();

        Assert.Empty(search.Index.Documents.Values);
        Assert.Equal(0, await search.DocumentCountAsync());

        // And when the recipe is published again, its stars are there rather than having been lost.
        await search.DeliverAsync(Recipe("Taken Down", recipe.RecipeId, revision: 3));
        await search.RunIndexingAsync();

        var document = Assert.Single(search.Index.Documents.Values);
        Assert.Equal(5, document.Rating);
        Assert.Equal(3, document.RatingCount);
    }

    [Fact]
    public async Task The_same_rating_delivered_twice_is_applied_once()
    {
        await using var search = await SearchHost.CreateAsync();
        var recipe = Recipe("Twice Told");
        await search.DeliverAsync(recipe);
        await search.RunIndexingAsync();

        var before = (await search.CommandsAsync()).Count;
        var delivered = Guid.CreateVersion7();
        var rating = Rating(recipe.RecipeId, 4m, 2);

        Assert.Equal(DeliveryKind.Completed, (await search.DeliverAsync(rating, envelope => envelope.MessageId = delivered)).Kind);
        Assert.Equal(DeliveryKind.Completed, (await search.DeliverAsync(rating, envelope => envelope.MessageId = delivered)).Kind);

        // The inbox completes the second without running the handler, so the rating asked for one indexing, not two.
        Assert.Equal(before + 1, (await search.CommandsAsync()).Count);
    }

    [Theory]
    [InlineData(0, 3, 0)]
    [InlineData(6, 3, 0)]
    [InlineData(4, 0, 0)]
    [InlineData(4, 2, 5)]
    public async Task Figures_that_cannot_be_true_are_dead_lettered_rather_than_drawn(
        decimal average, int ratingCount, int reviewCount)
    {
        await using var search = await SearchHost.CreateAsync();
        var recipe = Recipe("Checked Twice");
        await search.DeliverAsync(recipe);

        var delivered = await search.DeliverAsync(
            Rating(recipe.RecipeId, average, ratingCount, reviewCount));

        // The producer's outbox wrote it and it is still checked: a card drawing a figure nobody can explain is
        // worse than a card drawing none (.claude/rules/messaging.md, "Consuming").
        Assert.Equal(DeliveryKind.DeadLettered, delivered.Kind);
    }

    [Fact]
    public async Task Top_rated_puts_the_best_first_and_the_unrated_last()
    {
        await using var search = await SearchHost.CreateAsync();
        var best = Recipe("Best Stew");
        var middling = Recipe("Middling Stew");
        var unrated = Recipe("Unrated Stew");

        foreach (var recipe in new[] { best, middling, unrated })
        {
            await search.DeliverAsync(recipe);
        }

        await search.DeliverAsync(Rating(best.RecipeId, 4.8m, 40));
        await search.DeliverAsync(Rating(middling.RecipeId, 3.2m, 100));
        await search.RunIndexingAsync();

        var answer = await search.SearchAsync("stew", sort: SearchSorts.TopRated);

        Assert.True(answer.Succeeded, answer.Error?.Code);
        Assert.Equal(
            ["Best Stew", "Middling Stew", "Unrated Stew"],
            answer.Value!.Results.Select(result => result.Title));
    }

    [Fact]
    public async Task The_rating_facet_counts_and_narrows_by_a_floor()
    {
        await using var search = await SearchHost.CreateAsync();
        var four = Recipe("Four Star Pie");
        var three = Recipe("Three Star Pie");
        var unrated = Recipe("Unrated Pie");

        foreach (var recipe in new[] { four, three, unrated })
        {
            await search.DeliverAsync(recipe);
        }

        await search.DeliverAsync(Rating(four.RecipeId, 4.2m, 10));
        await search.DeliverAsync(Rating(three.RecipeId, 3.9m, 10));
        await search.RunIndexingAsync();

        var all = await search.SearchAsync("pie");
        var facet = Assert.Single(all.Value!.Facets, candidate => candidate.Facet == SearchFacets.Rating);

        Assert.Equal("Rating", facet.Label);
        Assert.False(facet.Multiple);
        Assert.Equal(1, Assert.Single(facet.Values, value => value.Value == "4").Count);

        // 3.9 is in "3 and up" and not in "4 and up": a band is a floor, and 3.9 is not four stars.
        Assert.Equal(2, Assert.Single(facet.Values, value => value.Value == "3").Count);

        var narrowed = await search.SearchAsync("pie", rating: "4");
        Assert.True(narrowed.Succeeded, narrowed.Error?.Code);
        Assert.Equal("Four Star Pie", Assert.Single(narrowed.Value!.Results).Title);

        // A recipe nobody has rated is in no band: it is not good and not bad, it is unrated.
        var three_plus = await search.SearchAsync("pie", rating: "3");
        Assert.Equal(2, three_plus.Value!.Results.Count);
    }

    [Fact]
    public async Task A_rating_band_the_facet_does_not_offer_is_refused()
    {
        await using var search = await SearchHost.CreateAsync();

        var answer = await search.SearchAsync("pie", rating: "5");

        Assert.False(answer.Succeeded);
        Assert.Equal(SearchErrorCodes.QueryInvalid, answer.Error!.Code);
    }
}
