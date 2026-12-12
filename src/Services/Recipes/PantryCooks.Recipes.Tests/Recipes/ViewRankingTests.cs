using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Managers.Views;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// What a recipe page being served records, and the leaderboard Recipes publishes from it (RP.1.17, PC-202): the one
/// signal Search's trending row is ranked on.
/// </summary>
/// <remarks>
/// Each service holds its own funnel rows and no query crosses a schema (RP.0.11, PC-73, PC-81), so this is a read
/// model Recipes feeds from its own table, not a question Search may ask.
/// </remarks>
public sealed class ViewRankingTests
{
    [Fact]
    public async Task An_answered_public_read_records_one_view_of_that_recipe()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Weeknight Chicken Traybake");

        var read = await recipes.Public(facade => facade.GetBySlugAsync(recipe.Slug, CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);
        Assert.Equal(1, await recipes.Host.WriteAnalyticsAsync());

        var row = Assert.Single(await recipes.Host.AnalyticsAsync());
        var fields = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(row.Fields)!;

        Assert.Equal(AnalyticsEventNames.RecipeViewed, row.EventName);
        Assert.Equal(recipe.Id, Guid.Parse(fields[RecipeViews.RecipeIdField].GetString()!));
        Assert.Equal("recipe-page", fields["surface"].GetString());

        // Recipes records anonymous counts: it has not declared ErasesAnalyticsAccounts() (PC-82). And nothing says
        // where the visitor came from — a referrer is a string no field may hold.
        Assert.Null(row.AccountId);
        Assert.DoesNotContain("arrivedFrom", row.Fields, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_read_that_found_nothing_records_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.Editor(facade => facade.CreateAsync(
            new Domain.Managers.Recipes.CreateRecipeViewModel("Being Written", "being-written", null, null, null),
            CancellationToken.None));

        foreach (var slug in new[] { "being-written", "no-such-recipe" })
        {
            Assert.False((await recipes.Public(facade => facade.GetBySlugAsync(slug, CancellationToken.None))).Succeeded);
        }

        Assert.Equal(0, await recipes.Host.WriteAnalyticsAsync());
        Assert.Empty(await recipes.Host.AnalyticsAsync());
    }

    [Fact]
    public async Task A_window_nobody_viewed_publishes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.PublishedAsync("Weeknight Chicken Traybake");

        // An empty snapshot would ask a consumer to throw away a leaderboard it has for one that says nothing.
        Assert.Equal(0, await recipes.PublishViewRankingAsync());
        Assert.Empty(await Snapshots(recipes));
    }

    [Fact]
    public async Task The_snapshot_names_the_most_viewed_recipes_most_first()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var quiet = await recipes.PublishedAsync("Quiet Soup");
        var popular = await recipes.PublishedAsync("Popular Soup");

        await ViewAsync(recipes, quiet.Slug, times: 1);
        await ViewAsync(recipes, popular.Slug, times: 3);

        Assert.Equal(2, await recipes.PublishViewRankingAsync());

        var snapshot = Assert.Single(await Snapshots(recipes));
        Assert.Equal([(popular.Id, 3), (quiet.Id, 1)], snapshot.Recipes.Select(count => (count.RecipeId, count.Views)));
        Assert.False(snapshot.Partial);
        Assert.Equal(new RecipeViewRankingOptions().Window, snapshot.WindowEnd - snapshot.WindowStart);
    }

    [Fact]
    public async Task The_window_a_pass_counts_is_configuration()
    {
        // A developer watching the loop close turns the pass down, and a deployment keeps the defaults (RP.1.17).
        await using var recipes = await RecipesHost.CreateAsync(services =>
            services.Configure<RecipeViewRankingOptions>(options => options.Window = TimeSpan.FromHours(1)));
        var recipe = await recipes.PublishedAsync("Weeknight Chicken Traybake");

        await ViewAsync(recipes, recipe.Slug, times: 1);
        recipes.Host.Clock.Advance(TimeSpan.FromHours(2));

        // Inside the default week, outside the hour this host was told to count.
        Assert.Equal(0, await recipes.PublishViewRankingAsync());
        Assert.Empty(await Snapshots(recipes));
    }

    [Fact]
    public async Task A_view_from_before_the_window_is_not_counted()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Weeknight Chicken Traybake");

        await ViewAsync(recipes, recipe.Slug, times: 1);
        recipes.Host.Clock.Advance(new RecipeViewRankingOptions().Window + TimeSpan.FromHours(1));

        Assert.Equal(0, await recipes.PublishViewRankingAsync());
        Assert.Empty(await Snapshots(recipes));
    }

    [Fact]
    public async Task A_recipe_hidden_since_it_was_viewed_is_not_named()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Weeknight Chicken Traybake");
        await ViewAsync(recipes, recipe.Slug, times: 2);

        await recipes.Host.QueryAsync(context => context.Database.ExecuteSqlRawAsync(
            "UPDATE Recipes SET Status = 'hidden' WHERE Id = {0}", recipe.Id));

        // A snapshot never names a recipe this service would not answer for publicly now.
        Assert.Equal(0, await recipes.PublishViewRankingAsync());
        Assert.Empty(await Snapshots(recipes));
    }

    [Fact]
    public async Task The_snapshot_goes_through_the_outbox()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Weeknight Chicken Traybake");
        await ViewAsync(recipes, recipe.Slug, times: 1);

        await recipes.PublishViewRankingAsync();

        var row = Assert.Single(
            await recipes.Host.OutboxAsync(), message => message.EventType == "Recipes.RecipeViewsRanked.v1");

        // Never published straight from the pass: an event outside the outbox is a defect
        // (.claude/rules/messaging.md, "Publishing").
        Assert.Equal(PantryCooks.BuildingBlocks.Persistence.Outbox.OutboxMessageStatus.Pending, row.Status);
    }

    /// <summary>Serves the recipe's page <paramref name="times"/> times and writes the rows the funnel buffered.</summary>
    private static async Task ViewAsync(RecipesHost recipes, string slug, int times)
    {
        for (var view = 0; view < times; view++)
        {
            var read = await recipes.Public(facade => facade.GetBySlugAsync(slug, CancellationToken.None));
            Assert.True(read.Succeeded, read.Error?.Code);
        }

        Assert.Equal(times, await recipes.Host.WriteAnalyticsAsync());
    }

    private static async Task<List<RecipeViewsRankedV1>> Snapshots(RecipesHost recipes) =>
        [.. (await recipes.Host.OutboxAsync())
            .Where(row => row.EventType == "Recipes.RecipeViewsRanked.v1")
            .Select(row => JsonSerializer.Deserialize<RecipeViewsRankedV1>(
                row.Body, BuildingBlocks.Messages.MessageEnvelope.JsonOptions)!)];
}
