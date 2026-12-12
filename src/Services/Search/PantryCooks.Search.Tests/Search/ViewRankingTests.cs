using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Search.Domain.Managers.Home;
using PantryCooks.Search.Domain.Managers.Projection;
using PantryCooks.Search.Tests.Support;

namespace PantryCooks.Search.Tests.Search;

/// <summary>
/// Search's copy of Recipes' view leaderboard (RP.1.17, PC-202), which the trending row is ranked from: a snapshot,
/// replaced whole, and the same copy whatever order the deliveries arrive in.
/// </summary>
public sealed class ViewRankingTests
{
    private static readonly DateTimeOffset Counted = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_snapshot_replaces_the_copy_rather_than_adding_to_it()
    {
        await using var host = await SearchHost.CreateAsync();
        var first = await PublishAsync(host, "First soup");
        var second = await PublishAsync(host, "Second soup");

        await host.DeliverAsync(TestMessages.Views([(first, 10), (second, 4)], Counted));
        await host.DeliverAsync(TestMessages.Views([(second, 7)], Counted.AddHours(1)));

        // The leaderboard is what the latest snapshot says, so a recipe that dropped out of the week's top is gone.
        Assert.Equal([(second, 7)], await CountsAsync(host));
    }

    [Fact]
    public async Task The_same_snapshot_delivered_twice_leaves_the_same_copy()
    {
        await using var host = await SearchHost.CreateAsync();
        var recipe = await PublishAsync(host, "Soup");
        var snapshot = TestMessages.Views([(recipe, 10)], Counted);
        var messageId = Guid.CreateVersion7();

        Assert.Equal(
            DeliveryKind.Completed,
            (await host.DeliverAsync(snapshot, envelope => envelope.MessageId = messageId)).Kind);
        var afterOne = await host.Host.InboxCountAsync();
        Assert.Equal(
            DeliveryKind.Completed,
            (await host.DeliverAsync(snapshot, envelope => envelope.MessageId = messageId)).Kind);

        Assert.Equal([(recipe, 10)], await CountsAsync(host));

        // The second delivery was recognised in the inbox and the handler never ran again.
        Assert.Equal(afterOne, await host.Host.InboxCountAsync());
    }

    [Fact]
    public async Task A_snapshot_older_than_the_copy_changes_nothing()
    {
        await using var host = await SearchHost.CreateAsync();
        var recipe = await PublishAsync(host, "Soup");

        await host.DeliverAsync(TestMessages.Views([(recipe, 10)], Counted));
        var late = await host.DeliverAsync(TestMessages.Views([(recipe, 1)], Counted.AddHours(-1)));

        Assert.Equal(DeliveryKind.Completed, late.Kind);
        Assert.Equal([(recipe, 10)], await CountsAsync(host));
    }

    [Fact]
    public async Task A_recipe_search_does_not_hold_is_left_out_of_the_copy()
    {
        await using var host = await SearchHost.CreateAsync();
        var held = await PublishAsync(host, "Soup");
        var unknown = Guid.CreateVersion7();

        await host.DeliverAsync(TestMessages.Views([(held, 10), (unknown, 99)], Counted));

        Assert.Equal([(held, 10)], await CountsAsync(host));
    }

    [Fact]
    public async Task A_recipe_that_leaves_searchs_copy_takes_its_count_and_its_place_with_it()
    {
        await using var host = await SearchHost.CreateAsync();
        var recipe = await PublishAsync(host, "Soup");

        await host.DeliverAsync(TestMessages.Views([(recipe, 10)], Counted));
        await host.RankTrendingAsync();
        Assert.NotEmpty(await CountsAsync(host));

        await host.Host.QueryAsync(context => context.Database.ExecuteSqlRawAsync(
            "DELETE FROM RecipeDocuments WHERE RecipeId = {0}", recipe));

        // The foreign key is the guarantee: the leaderboard and the trending row can never name a recipe the copy
        // no longer holds, which is what a card is drawn from.
        Assert.Empty(await CountsAsync(host));
        Assert.Equal(0, await host.Host.QueryAsync(context => context.TrendingRecipes.CountAsync()));
    }

    [Fact]
    public async Task A_count_of_nothing_or_less_is_not_a_count()
    {
        await using var host = await SearchHost.CreateAsync();
        var real = await PublishAsync(host, "Real soup");
        var zero = await PublishAsync(host, "Unviewed soup");

        await host.DeliverAsync(new RecipeViewsRankedV1(
            Counted.AddDays(-7), Counted, Counted, false,
            [new RecipeViewCountV1(real, 5), new RecipeViewCountV1(zero, 0), new RecipeViewCountV1(Guid.Empty, 3)]));

        Assert.Equal([(real, 5)], await CountsAsync(host));
    }

    [Fact]
    public async Task A_window_that_ends_before_it_starts_is_dead_lettered()
    {
        await using var host = await SearchHost.CreateAsync();
        var recipe = await PublishAsync(host, "Soup");

        var result = await host.DeliverAsync(new RecipeViewsRankedV1(
            Counted, Counted.AddDays(-7), Counted, false, [new RecipeViewCountV1(recipe, 5)]));

        // A producer defect no retry will cure, said with its reason where the monitoring sees it.
        Assert.Equal(DeliveryKind.DeadLettered, result.Kind);
        Assert.Empty(await CountsAsync(host));
    }

    [Fact]
    public async Task A_snapshot_naming_more_recipes_than_search_holds_is_dead_lettered()
    {
        await using var host = await SearchHost.CreateAsync();

        var result = await host.DeliverAsync(new RecipeViewsRankedV1(
            Counted.AddDays(-7), Counted, Counted, false,
            [.. Enumerable.Range(0, ViewRankingUpdate.MaxRecipes + 1)
                .Select(_ => new RecipeViewCountV1(Guid.CreateVersion7(), 1))]));

        Assert.Equal(DeliveryKind.DeadLettered, result.Kind);
    }

    [Fact]
    public async Task An_unknown_field_on_the_snapshot_is_ignored()
    {
        await using var host = await SearchHost.CreateAsync();
        var recipe = await PublishAsync(host, "Soup");

        // A consumer ignores fields it does not know (.claude/rules/messaging.md, "Versioning").
        var result = await host.DeliverAsync(TestMessages.Views([(recipe, 6)], Counted));

        Assert.Equal(DeliveryKind.Completed, result.Kind);
        Assert.Equal([(recipe, 6)], await CountsAsync(host));
    }

    [Fact]
    public async Task A_snapshot_does_not_index_anything()
    {
        await using var host = await SearchHost.CreateAsync();
        var recipe = await PublishAsync(host, "Soup");
        await host.RunIndexingAsync();

        await host.DeliverAsync(TestMessages.Views([(recipe, 6)], Counted));

        // A count does not change a recipe's document, so nothing is written to the index's queue.
        Assert.Equal(0, await host.RunIndexingAsync());
    }

    [Fact]
    public async Task The_trending_row_keeps_its_last_order_until_a_pass_runs_again()
    {
        await using var host = await SearchHost.CreateAsync();
        host.Host.Clock.Set(Counted);
        var first = await PublishAsync(host, "First soup");
        var second = await PublishAsync(host, "Second soup");

        await host.DeliverAsync(TestMessages.Views([(first, 10), (second, 2)], Counted));
        await host.RankTrendingAsync();

        // A newer leaderboard arrives; nothing has ranked it yet, so the page still draws the last pass's row.
        await host.DeliverAsync(TestMessages.Views([(second, 90), (first, 1)], Counted.AddHours(1)));
        var before = await RowAsync(host);
        Assert.Equal([first, second], before);

        await host.RankTrendingAsync();
        Assert.Equal([second, first], await RowAsync(host));
    }

    private static async Task<Guid> PublishAsync(SearchHost host, string title)
    {
        var recipe = TestMessages.Recipe(title);
        Assert.Equal(DeliveryKind.Completed, (await host.DeliverAsync(recipe)).Kind);
        return recipe.RecipeId;
    }

    private static async Task<List<(Guid RecipeId, int Views)>> CountsAsync(SearchHost host) =>
        [.. (await host.Host.QueryAsync(context => context.RecipeViewCounts.AsNoTracking()
                .OrderByDescending(count => count.Views)
                .Select(count => new { count.RecipeId, count.Views })
                .ToListAsync()))
            .Select(row => (row.RecipeId, row.Views))];

    private static async Task<List<Guid>> RowAsync(SearchHost host)
    {
        var feed = await host.HomeAsync();
        Assert.True(feed.Succeeded);
        return [.. feed.Value!.Rows.Single(row => row.Key == HomeFeedRows.Trending).Recipes.Select(recipe => recipe.Id)];
    }
}
