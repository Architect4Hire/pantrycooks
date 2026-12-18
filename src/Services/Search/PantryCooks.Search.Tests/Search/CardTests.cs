using PantryCooks.Recipes.Contracts;
using PantryCooks.Search.Domain.Managers.Querying;
using PantryCooks.Search.Tests.Support;
using static PantryCooks.Search.Tests.Support.TestMessages;

namespace PantryCooks.Search.Tests.Search;

/// <summary>
/// The cards for a named set of recipes (ED-02, RP.4.4): what an article's embedded recipe cards are read from, out
/// of Search's own copy.
/// </summary>
public sealed class CardTests
{
    [Fact]
    public async Task The_cards_come_back_in_the_order_they_were_asked_for()
    {
        await using var search = await SearchHost.CreateAsync();

        var first = Recipe("Braised short ribs", slug: "braised-short-ribs");
        var second = Recipe("Coq au vin", slug: "coq-au-vin");
        await search.DeliverAsync(first);
        await search.DeliverAsync(second);

        var cards = await search.CardsAsync($"{second.RecipeId},{first.RecipeId}");

        // An article draws its cards in the order the writer put them in, so the answer is in the order asked for and
        // not the order the copy happens to hold.
        Assert.True(cards.Succeeded, cards.Error?.Code);
        Assert.Equal(["Coq au vin", "Braised short ribs"], cards.Value!.Recipes.Select(card => card.Title));
        Assert.Equal(["coq-au-vin", "braised-short-ribs"], cards.Value.Recipes.Select(card => card.Slug));
    }

    [Fact]
    public async Task A_card_carries_what_a_card_draws_and_the_rating_Community_last_said()
    {
        await using var search = await SearchHost.CreateAsync();
        var recipe = Recipe("Braised short ribs", slug: "braised-short-ribs", tested: true);
        await search.DeliverAsync(recipe);
        await search.DeliverAsync(Rating(recipe.RecipeId, average: 4.5m, ratingCount: 12));

        var card = Assert.Single((await search.CardsAsync(recipe.RecipeId.ToString())).Value!.Recipes);

        // The same card the home feed, the search page and every hub draw, so a recipe looks the same wherever it
        // appears — and its figures are whatever Community last said, read when the page renders.
        Assert.Equal(recipe.RecipeId, card.Id);
        Assert.True(card.Tested);
        Assert.Equal(4.5m, card.Rating);
        Assert.Equal(12, card.RatingCount);
    }

    [Fact]
    public async Task A_recipe_the_copy_does_not_hold_is_left_out_rather_than_answered_empty()
    {
        await using var search = await SearchHost.CreateAsync();
        var kept = Recipe("Braised short ribs", slug: "braised-short-ribs");
        var hidden = Recipe("Gone", slug: "gone");
        await search.DeliverAsync(kept);
        await search.DeliverAsync(hidden);
        await search.DeliverAsync(new RecipeHiddenV1(hidden.RecipeId, 2, "gone", "hidden", Published.AddHours(1)));

        var cards = await search.CardsAsync($"{kept.RecipeId},{hidden.RecipeId},{Guid.CreateVersion7()}");

        // An article naming a recipe that has left the public, or one nobody ever published, draws no card for it —
        // which is what a public page has to do.
        Assert.True(cards.Succeeded, cards.Error?.Code);
        Assert.Equal([kept.RecipeId], cards.Value!.Recipes.Select(card => card.Id));
    }

    [Fact]
    public async Task Nothing_asked_for_is_nothing_answered_rather_than_a_refusal()
    {
        await using var search = await SearchHost.CreateAsync();

        // An article that embeds no recipe reads this and draws no cards.
        Assert.Empty((await search.CardsAsync(null)).Value!.Recipes);
        Assert.Empty((await search.CardsAsync(string.Empty)).Value!.Recipes);
        Assert.Empty((await search.CardsAsync(" , ")).Value!.Recipes);
    }

    [Fact]
    public async Task One_id_asked_for_twice_is_read_and_answered_once()
    {
        await using var search = await SearchHost.CreateAsync();
        var recipe = Recipe("Braised short ribs", slug: "braised-short-ribs");
        await search.DeliverAsync(recipe);

        var cards = await search.CardsAsync($"{recipe.RecipeId},{recipe.RecipeId}");

        Assert.Single(cards.Value!.Recipes);
    }

    [Fact]
    public async Task A_value_that_is_not_a_recipe_is_refused_rather_than_skipped()
    {
        await using var search = await SearchHost.CreateAsync();

        var refused = await search.CardsAsync("not-a-recipe");

        // A caller that mistyped an id would otherwise be shown a page with a card quietly missing from it.
        Assert.Equal(SearchErrorCodes.QueryInvalid, refused.Error?.Code);
        Assert.Contains("ids", refused.Error!.FieldErrors.Keys);
    }

    [Fact]
    public async Task More_recipes_than_one_read_answers_for_is_refused()
    {
        await using var search = await SearchHost.CreateAsync();

        var tooMany = string.Join(',', Enumerable.Range(0, SearchLimits.MaxCards + 1).Select(_ => Guid.CreateVersion7()));

        var refused = await search.CardsAsync(tooMany);

        Assert.Equal(SearchErrorCodes.QueryInvalid, refused.Error?.Code);
        Assert.Contains("ids", refused.Error!.FieldErrors.Keys);
    }

    [Fact]
    public async Task The_cards_are_read_from_the_copy_and_never_from_the_engine()
    {
        await using var search = await SearchHost.CreateAsync();
        var recipe = Recipe("Braised short ribs", slug: "braised-short-ribs");
        await search.DeliverAsync(recipe);

        search.Index.Unavailable = true;

        // The copy is the store of record and the engine is disposable (PC-176), so an article's cards are drawn
        // while the index is being rebuilt.
        var cards = await search.CardsAsync(recipe.RecipeId.ToString());

        Assert.True(cards.Succeeded, cards.Error?.Code);
        Assert.Single(cards.Value!.Recipes);
    }
}
