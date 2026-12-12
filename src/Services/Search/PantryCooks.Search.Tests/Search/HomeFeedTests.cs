using PantryCooks.Catalog.Contracts;
using PantryCooks.Search.Domain.Managers.Home;
using PantryCooks.Search.Domain.Managers.Projection;
using PantryCooks.Search.Tests.Support;

namespace PantryCooks.Search.Tests.Search;

/// <summary>
/// The public home feed (RP.1.17, BR-01): the week's most popular, the season's, and the test kitchen's, each out of
/// Search's own copy of the published recipes.
/// </summary>
public sealed class HomeFeedTests
{
    /// <summary>A winter day, so the seasonal row reads <c>season:winter</c> in the northern hemisphere.</summary>
    private static readonly DateTimeOffset Winter = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_feed_with_no_recipes_at_all_has_no_rows()
    {
        await using var host = await SearchHost.CreateAsync();

        var feed = await host.HomeAsync();

        Assert.True(feed.Succeeded);
        Assert.Empty(feed.Value.Rows);
    }

    [Fact]
    public async Task The_trending_row_is_the_order_the_worker_wrote()
    {
        await using var host = await SearchHost.CreateAsync();
        host.Host.Clock.Set(Winter);

        var quiet = await PublishAsync(host, "Quiet soup");
        var popular = await PublishAsync(host, "Popular soup");
        var middling = await PublishAsync(host, "Middling soup");

        await host.DeliverAsync(TestMessages.Views([(quiet, 3), (popular, 90), (middling, 20)], Winter));
        Assert.Equal(3, await host.RankTrendingAsync());

        var trending = Row(await Feed(host), HomeFeedRows.Trending);

        Assert.Equal([popular, middling, quiet], trending.Recipes.Select(recipe => recipe.Id));
        Assert.Equal(Winter, trending.AsOf);
        Assert.Null(trending.FallbackOf);
    }

    [Fact]
    public async Task A_recipe_nobody_viewed_is_not_in_the_trending_row()
    {
        await using var host = await SearchHost.CreateAsync();
        host.Host.Clock.Set(Winter);

        var viewed = await PublishAsync(host, "Viewed soup");
        var unseen = await PublishAsync(host, "Unseen soup");

        await host.DeliverAsync(TestMessages.Views([(viewed, 5)], Winter));
        await host.RankTrendingAsync();

        var trending = Row(await Feed(host), HomeFeedRows.Trending);

        Assert.Equal([viewed], trending.Recipes.Select(recipe => recipe.Id));
        Assert.DoesNotContain(unseen, trending.Recipes.Select(recipe => recipe.Id));
    }

    [Fact]
    public async Task The_row_is_empty_until_the_worker_has_ranked()
    {
        await using var host = await SearchHost.CreateAsync();
        host.Host.Clock.Set(Winter);

        var recipe = await PublishAsync(host, "Popular soup");
        await host.DeliverAsync(TestMessages.Views([(recipe, 40)], Winter));

        // The leaderboard has arrived; nothing has ranked it yet. A row with nothing in it is left out, not sent
        // empty — a home page draws the rows it is given.
        var feed = await Feed(host);
        Assert.DoesNotContain(HomeFeedRows.Trending, feed.Rows.Select(row => row.Key));
    }

    [Fact]
    public async Task A_fresh_recipe_outranks_an_older_one_with_the_same_views()
    {
        await using var host = await SearchHost.CreateAsync();
        host.Host.Clock.Set(Winter);

        var old = await PublishAsync(host, "Old soup", publishedAt: Winter.AddDays(-60));
        var fresh = await PublishAsync(host, "Fresh soup", publishedAt: Winter.AddDays(-1));

        await host.DeliverAsync(TestMessages.Views([(old, 50), (fresh, 50)], Winter));
        await host.RankTrendingAsync();

        var trending = Row(await Feed(host), HomeFeedRows.Trending);
        Assert.Equal([fresh, old], trending.Recipes.Select(recipe => recipe.Id));
    }

    [Fact]
    public async Task The_seasonal_row_is_the_recipes_carrying_todays_season()
    {
        await using var host = await SearchHost.CreateAsync();
        host.Host.Clock.Set(Winter);

        var winter = TestMessages.Term(TaxonomyFacets.Season, "winter", "Winter");
        var summer = TestMessages.Term(TaxonomyFacets.Season, "summer", "Summer");
        await host.DeliverAsync(winter);
        await host.DeliverAsync(summer);

        var stew = await PublishAsync(host, "Winter stew", terms: [winter.TermId]);
        var salad = await PublishAsync(host, "Summer salad", terms: [summer.TermId]);

        var row = Row(await Feed(host), HomeFeedRows.Seasonal);

        Assert.Equal("In season this winter", row.Heading);
        Assert.Equal([stew], row.Recipes.Select(recipe => recipe.Id));
        Assert.DoesNotContain(salad, row.Recipes.Select(recipe => recipe.Id));
        Assert.Equal("season=winter", row.MoreQuery);
    }

    [Fact]
    public async Task A_retired_season_term_shows_nobody_its_recipes()
    {
        await using var host = await SearchHost.CreateAsync();
        host.Host.Clock.Set(Winter);

        var winter = TestMessages.Term(TaxonomyFacets.Season, "winter", "Winter");
        await host.DeliverAsync(winter);
        await PublishAsync(host, "Winter stew", terms: [winter.TermId]);

        // A retired term is never shown to a visitor (PC-132), so it never draws a row either.
        await host.DeliverAsync(TestMessages.Term(
            TaxonomyFacets.Season, "winter", "Winter", winter.TermId, version: 2, state: TaxonomyTermStates.Retired));

        var feed = await Feed(host);
        Assert.DoesNotContain(HomeFeedRows.Seasonal, feed.Rows.Select(row => row.Key));
    }

    [Fact]
    public async Task The_test_kitchens_row_is_tested_first_then_the_editors_own()
    {
        await using var host = await SearchHost.CreateAsync();
        host.Host.Clock.Set(Winter);

        var community = await PublishAsync(host, "A cook's soup", source: "community");
        var editorial = await PublishAsync(host, "An editor's soup", source: "editorial");
        var tested = await PublishAsync(host, "A tested soup", source: "community", tested: true);

        var row = Row(await Feed(host), HomeFeedRows.Picks);

        Assert.Equal("From the test kitchen", row.Heading);
        Assert.Equal([tested, editorial], row.Recipes.Select(recipe => recipe.Id));
        Assert.DoesNotContain(community, row.Recipes.Select(recipe => recipe.Id));
    }

    [Fact]
    public async Task A_row_carries_the_same_card_a_search_answers_with()
    {
        await using var host = await SearchHost.CreateAsync();
        host.Host.Clock.Set(Winter);

        var recipe = TestMessages.Recipe(
            "Winter traybake", source: "editorial", tested: true, totalMinutes: 45, difficulty: "medium",
            summary: "A tray, an hour, no fuss.", picture: TestMessages.Picture(), publishedAt: Winter.AddDays(-2));
        await host.DeliverAsync(recipe);

        var card = Row(await Feed(host), HomeFeedRows.Picks).Recipes.Single();


        Assert.Equal(recipe.RecipeId, card.Id);
        Assert.Equal(recipe.Slug, card.Slug);
        Assert.Equal("Winter traybake", card.Title);
        Assert.Equal("A tray, an hour, no fuss.", card.Summary);
        Assert.Equal("PantryCooks editors", card.Byline);
        Assert.True(card.Tested);
        Assert.Equal(45, card.TotalMinutes);
        Assert.Equal("medium", card.Difficulty);

        // The picture is the index's own shape, built by the same code (RP.1.17): AVIF first, JPEG last.
        Assert.NotNull(card.Picture);
        Assert.Equal(["avif", "webp", "jpeg"], card.Picture.Sources.Select(source => source.Format));
    }

    [Fact]
    public async Task A_signed_out_visitor_is_shown_the_trending_row_even_when_a_request_asks_for_their_own()
    {
        await using var host = await SearchHost.CreateAsync();
        host.Host.Clock.Set(Winter);

        var recipe = await PublishAsync(host, "Popular soup");
        await host.DeliverAsync(TestMessages.Views([(recipe, 10)], Winter));
        await host.RankTrendingAsync();

        // The request may say what it likes; who is asking comes from the token (.claude/rules/tenancy.md).
        var first = (await Feed(host, forYou: true)).Rows[0];

        Assert.Equal(HomeFeedRows.Trending, first.Key);
        Assert.Equal("Popular this week", first.Heading);
        Assert.Null(first.FallbackOf);
    }

    [Fact]
    public async Task A_signed_in_visitors_first_row_says_it_is_standing_in_for_trending()
    {
        await using var host = await SearchHost.CreateAsync();
        host.Host.Clock.Set(Winter);
        host.Caller.SignedIn(Guid.CreateVersion7());

        var recipe = await PublishAsync(host, "Popular soup");
        await host.DeliverAsync(TestMessages.Views([(recipe, 10)], Winter));
        await host.RankTrendingAsync();

        var first = (await Feed(host, forYou: true)).Rows[0];

        Assert.Equal(HomeFeedRows.ForYou, first.Key);
        Assert.Equal("For you", first.Heading);

        // Said in the answer, not implied: the row is trending until Search has a signal of its own (PC-204).
        Assert.Equal(HomeFeedRows.Trending, first.FallbackOf);
        Assert.Contains("Save a few recipes", first.Lede);
        Assert.Equal([recipe], first.Recipes.Select(result => result.Id));
    }

    [Fact]
    public async Task A_signed_in_visitor_who_does_not_ask_gets_the_same_answer_as_everyone_else()
    {
        await using var host = await SearchHost.CreateAsync();
        host.Host.Clock.Set(Winter);
        host.Caller.SignedIn(Guid.CreateVersion7());

        var recipe = await PublishAsync(host, "Popular soup");
        await host.DeliverAsync(TestMessages.Views([(recipe, 10)], Winter));
        await host.RankTrendingAsync();

        // What the server-rendered page reads: identical for every visitor, which is what lets the edge cache it.
        Assert.Equal(HomeFeedRows.Trending, (await Feed(host)).Rows[0].Key);
    }

    [Fact]
    public async Task The_rows_come_in_the_pages_order()
    {
        await using var host = await SearchHost.CreateAsync();
        host.Host.Clock.Set(Winter);

        var winter = TestMessages.Term(TaxonomyFacets.Season, "winter", "Winter");
        await host.DeliverAsync(winter);
        var recipe = await PublishAsync(host, "Winter stew", terms: [winter.TermId], tested: true);
        await host.DeliverAsync(TestMessages.Views([(recipe, 10)], Winter));
        await host.RankTrendingAsync();

        var feed = await Feed(host);
        Assert.Equal(
            [HomeFeedRows.Trending, HomeFeedRows.Seasonal, HomeFeedRows.Picks],
            feed.Rows.Select(row => row.Key));
    }

    [Fact]
    public async Task A_row_holds_at_most_what_a_page_shows()
    {
        await using var host = await SearchHost.CreateAsync();
        host.Host.Clock.Set(Winter);

        for (var index = 0; index < HomeFeedRows.RowSize + 4; index++)
        {
            await PublishAsync(host, $"Tested soup {index}", tested: true);
        }

        Assert.Equal(HomeFeedRows.RowSize, Row(await Feed(host), HomeFeedRows.Picks).Recipes.Count);
    }

    [Fact]
    public async Task The_feed_does_not_ask_the_search_engine()
    {
        await using var host = await SearchHost.CreateAsync();
        host.Host.Clock.Set(Winter);

        await PublishAsync(host, "Tested soup", tested: true);
        host.Index.Unavailable = true;

        // A row is a read of Search's own copy, so the home page draws when the engine is down (PC-205).
        Assert.Single(Row(await Feed(host), HomeFeedRows.Picks).Recipes);
    }

    /// <summary>Publishes one recipe into Search's copy and answers its id.</summary>
    private static async Task<Guid> PublishAsync(
        SearchHost host,
        string title,
        string source = "editorial",
        bool tested = false,
        IReadOnlyList<Guid>? terms = null,
        DateTimeOffset? publishedAt = null)
    {
        var recipe = TestMessages.Recipe(
            title, source: source, tested: tested, terms: terms, publishedAt: publishedAt ?? TestMessages.Published);
        var result = await host.DeliverAsync(recipe);
        Assert.Equal(BuildingBlocks.Testing.DeliveryKind.Completed, result.Kind);
        return recipe.RecipeId;
    }

    private static async Task<HomeFeedServiceModel> Feed(SearchHost host, bool? forYou = null)
    {
        var feed = await host.HomeAsync(forYou);
        Assert.True(feed.Succeeded);
        Assert.NotNull(feed.Value);
        return feed.Value;
    }

    private static HomeFeedRowServiceModel Row(HomeFeedServiceModel feed, string key) =>
        feed.Rows.Single(row => row.Key == key);
}
