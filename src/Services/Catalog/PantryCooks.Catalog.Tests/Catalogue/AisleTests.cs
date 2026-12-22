using System.Text.Json;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Reference;
using PantryCooks.Catalog.Tests.Support;
using static PantryCooks.Catalog.Tests.Support.Ingredients;

namespace PantryCooks.Catalog.Tests.Catalogue;

/// <summary>
/// The aisle an ingredient is shopped from, as Catalog tells other services (SL-04, RP.5.4): on every ingredient event
/// and on the internal read, and the aisles themselves in the catalogue's order. Household's shopping lists group by it.
/// </summary>
public sealed class AisleTests : IAsyncLifetime
{
    private static readonly CancellationToken None = CancellationToken.None;

    private CatalogHost catalog = null!;

    public async ValueTask InitializeAsync() => catalog = await CatalogHost.CreateAsync();

    public ValueTask DisposeAsync() => catalog.DisposeAsync();

    private async Task<List<IngredientChangedV1>> EventsAsync() =>
    [
        .. (await catalog.Host.OutboxAsync())
            .Select(row => JsonSerializer.Deserialize<IngredientChangedV1>(row.Body, MessageEnvelope.JsonOptions)!),
    ];

    [Fact]
    public async Task Every_ingredient_event_and_the_internal_read_say_its_aisle_or_none()
    {
        await catalog.CreatedAsync(New("flour", "flour", aisle: "baking"));
        await catalog.CreatedAsync(New("chicken", "chicken", aisle: null));

        var events = await EventsAsync();
        Assert.Equal("baking", events.Single(published => published.Key == "flour").Aisle);
        Assert.Null(events.Single(published => published.Key == "chicken").Aisle);

        var page = await catalog.Catalog(facade => facade.IngredientsForServicesAsync(null, None));
        Assert.Equal(("baking", (string?)null), (
            page.Ingredients.Single(ingredient => ingredient.Key == "flour").Aisle,
            page.Ingredients.Single(ingredient => ingredient.Key == "chicken").Aisle));
    }

    [Fact]
    public async Task A_merged_ingredient_carries_no_aisle_because_its_survivors_is_the_one_that_counts()
    {
        var flour = await catalog.CreatedAsync(New("flour", "flour", aisle: "baking"));
        var plain = await catalog.CreatedAsync(New("plain-flour", "plain flour", aisle: "pasta-grains"));
        Assert.True((await catalog.Admin(admin => admin.MergeAsync(
            plain.Id, new MergeIngredientViewModel(plain.Version, flour.Id, flour.Version), None))).Succeeded);

        Assert.Null((await EventsAsync()).Last(published => published.Key == "plain-flour").Aisle);
        var page = await catalog.Catalog(facade => facade.IngredientsForServicesAsync(null, None));
        Assert.Null(page.Ingredients.Single(ingredient => ingredient.Key == "plain-flour").Aisle);
        Assert.Equal("baking", page.Ingredients.Single(ingredient => ingredient.Key == "flour").Aisle);
    }

    [Fact]
    public async Task The_aisles_are_every_one_in_the_catalogues_order_with_other_last()
    {
        var aisles = (await catalog.Catalog(facade => Task.FromResult(facade.AislesForServices()))).Aisles;

        Assert.Equal(CatalogVocabulary.Aisles.Select(aisle => aisle.Key), aisles.Select(aisle => aisle.Key));
        Assert.Equal(Enumerable.Range(0, aisles.Count), aisles.Select(aisle => aisle.Position));
        Assert.Equal(new AisleV1(CatalogVocabulary.OtherAisle, "Other", aisles.Count - 1), aisles[^1]);
        Assert.Equal("Dairy and eggs", aisles.Single(aisle => aisle.Key == "dairy-eggs").Name);
    }
}
