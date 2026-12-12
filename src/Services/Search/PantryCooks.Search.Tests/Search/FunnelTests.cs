using System.Text.Json;
using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.Search.Domain.Managers.Querying;
using PantryCooks.Search.Tests.Support;

namespace PantryCooks.Search.Tests.Search;

/// <summary>
/// What Search records in the funnel (RP.0.11, NF-11): one event, for an answered recipe search — how many words,
/// how many filters, how many recipes and in which order. Never the words, never which filters, never the asker.
/// </summary>
public sealed class FunnelTests
{
    [Fact]
    public async Task An_answered_search_is_recorded_with_its_counts_and_its_order()
    {
        await using var host = await SearchHost.CreateAsync();
        await host.DeliverAsync(TestMessages.Recipe("Chicken traybake"));
        await host.RunIndexingAsync();

        var answer = await host.SearchAsync("chicken traybake", sort: SearchSorts.Quickest);
        Assert.True(answer.Succeeded);

        var fields = Fields(host.Funnel.Single(AnalyticsEventNames.SearchPerformed));

        Assert.Equal("recipe-search", fields["surface"].GetString());
        Assert.Equal(2, fields["termCount"].GetInt32());
        Assert.Equal(0, fields["filterCount"].GetInt32());
        Assert.Equal(1, fields["resultCount"].GetInt32());

        // The catalogue's list is shared across surfaces, so Search's "quickest" is recorded as its "time".
        Assert.Equal("time", fields["sort"].GetString());
    }

    [Fact]
    public async Task The_filters_in_force_are_counted_and_never_named()
    {
        await using var host = await SearchHost.CreateAsync();
        var (diets, allergens) = TestMessages.Tags(suitable: ["vegan"], freeOf: ["milk"]);
        await host.DeliverAsync(TestMessages.Recipe(
            "Vegan traybake", lines: ["2 courgettes"], dietTags: diets, allergenTags: allergens));
        await host.RunIndexingAsync();

        var answer = await host.SearchAsync(
            null, include: ["courgettes"], diet: ["vegan"], without: ["milk"], time: "60");
        Assert.True(answer.Succeeded);

        var captured = host.Funnel.Single(AnalyticsEventNames.SearchPerformed);
        var fields = Fields(captured);

        // One ingredient, one diet, one allergen, one time band.
        Assert.Equal(4, fields["filterCount"].GetInt32());
        Assert.Equal(0, fields["termCount"].GetInt32());

        // A diet or an allergen never reaches a funnel row (.claude/rules/tenancy.md): the row says how many
        // filters there were and nothing about which.
        Assert.DoesNotContain("vegan", captured.Fields, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("milk", captured.Fields, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("courgette", captured.Fields, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_refused_search_records_nothing()
    {
        await using var host = await SearchHost.CreateAsync();

        var answer = await host.SearchAsync(null, sort: "popularity");

        Assert.False(answer.Succeeded);
        Assert.Empty(host.Funnel.Recorded);
    }

    [Fact]
    public async Task A_search_the_engine_could_not_answer_records_nothing()
    {
        await using var host = await SearchHost.CreateAsync();
        host.Index.Unavailable = true;

        var answer = await host.SearchAsync("chicken");

        Assert.False(answer.Succeeded);
        Assert.Empty(host.Funnel.Recorded);
    }

    [Fact]
    public async Task The_home_feed_records_nothing()
    {
        await using var host = await SearchHost.CreateAsync();
        await host.DeliverAsync(TestMessages.Recipe("Chicken traybake", tested: true));

        // A page served is not a question asked; Recipes records the recipe page's own view (RP.1.17).
        Assert.True((await host.HomeAsync()).Succeeded);
        Assert.Empty(host.Funnel.Recorded);
    }

    private static Dictionary<string, JsonElement> Fields(BuildingBlocks.Testing.CapturedAnalyticsEvent captured) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(captured.Fields)!;
}
