using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Starter;
using PantryCooks.Catalog.Tests.Support;
using static PantryCooks.Catalog.Tests.Support.Ingredients;

namespace PantryCooks.Catalog.Tests.Catalogue;

/// <summary>
/// <c>Catalog.IngredientChanged.v1</c> (RP.1.8, PC-141; designed in RP.0.9's PC-60): every write that creates or changes
/// an ingredient puts the ingredient as it now stands in the outbox, in the write's own transaction — and the internal
/// read that a consumer backfills from answers the same facts, a page at a time.
/// </summary>
public sealed class IngredientEventTests : IAsyncLifetime
{
    private static readonly CancellationToken None = CancellationToken.None;

    private CatalogHost catalog = null!;

    public async ValueTask InitializeAsync() => catalog = await CatalogHost.CreateAsync();

    public ValueTask DisposeAsync() => catalog.DisposeAsync();

    [Fact]
    public async Task A_new_ingredient_is_published_with_its_names_and_every_word_in_its_matching_form()
    {
        var created = await catalog.CreatedAsync(New(
            "jalapeno", "Jalapeño", "Jalapeños", [Term("jalapeño pepper", "jalapeño peppers")]));

        var published = Assert.Single(await EventsAsync());

        Assert.Equal(created.Id, published.IngredientId);
        Assert.Equal(("jalapeno", IngredientStates.Active, 1), (published.Key, published.State, published.Version));
        Assert.Null(published.MergedIntoId);
        Assert.Equal(new IngredientNameV1(CatalogHost.Locale, "Jalapeño", "Jalapeños"), Assert.Single(published.Names));
        Assert.Equal(
            [
                new IngredientWordV1(CatalogHost.Locale, "jalapeno", IngredientWordKinds.Name),
                new IngredientWordV1(CatalogHost.Locale, "jalapeno pepper", IngredientWordKinds.Synonym),
                new IngredientWordV1(CatalogHost.Locale, "jalapeno peppers", IngredientWordKinds.SynonymPlural),
                new IngredientWordV1(CatalogHost.Locale, "jalapenos", IngredientWordKinds.NamePlural),
            ],
            published.Words);

        // Platform reference data: nobody's, on Catalog's topic.
        var row = Assert.Single(await catalog.Host.OutboxAsync());
        Assert.Equal(("Catalog.IngredientChanged.v1", "catalog-events"), (row.EventType, row.Destination));
        Assert.Null(row.AccountId);
        Assert.Null(row.HouseholdId);
    }

    [Fact]
    public async Task A_save_publishes_the_ingredient_again_at_its_new_version_with_the_words_it_now_has()
    {
        var created = await catalog.CreatedAsync(New("scallion", "scallion", "scallions", [Term("green onion")]));

        var saved = await catalog.Admin(admin => admin.SaveAsync(
            created.Id, Save(created, save => save with { Synonyms = [Term("spring onion")] }), None));
        Assert.True(saved.Succeeded, saved.Error?.Code);

        var latest = (await EventsAsync()).Last();
        Assert.Equal(2, latest.Version);
        Assert.Equal(["scallion", "scallions", "spring onion"], latest.Words.Select(word => word.Form).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Retiring_and_reinstating_each_publish_the_state()
    {
        var created = await catalog.CreatedAsync(New("lard", "lard"));

        var retired = await catalog.Admin(admin => admin.RetireAsync(created.Id, new IngredientStateViewModel(created.Version), None));
        var reinstated = await catalog.Admin(admin => admin.ReinstateAsync(created.Id, new IngredientStateViewModel(retired.Value!.Version), None));
        Assert.True(reinstated.Succeeded);

        var events = await EventsAsync();
        Assert.Equal(
            [(IngredientStates.Active, 1), (IngredientStates.Retired, 2), (IngredientStates.Active, 3)],
            events.Select(published => (published.State, published.Version)));

        // A retired ingredient's words stay reserved in Catalog, so the event still carries them.
        Assert.Equal(["lard"], events[1].Words.Select(word => word.Form));
    }

    [Fact]
    public async Task A_merge_publishes_the_source_merged_with_no_words_and_the_survivor_with_them_all()
    {
        var zucchini = await catalog.CreatedAsync(New("zucchini", "zucchini", "zucchini"));
        var courgette = await catalog.CreatedAsync(New("courgette", "courgette", "courgettes"));
        var marrow = await catalog.CreatedAsync(New("baby-marrow", "baby marrow", "baby marrows"));

        // An earlier merge into the source, which the later merge re-points at the survivor.
        var first = await catalog.Admin(admin => admin.MergeAsync(
            marrow.Id, new MergeIngredientViewModel(marrow.Version, courgette.Id, courgette.Version), None));
        Assert.True(first.Succeeded, first.Error?.Code);
        var courgetteNow = first.Value!;

        var merged = await catalog.Admin(admin => admin.MergeAsync(
            courgette.Id, new MergeIngredientViewModel(courgetteNow.Version, zucchini.Id, zucchini.Version), None));
        Assert.True(merged.Succeeded, merged.Error?.Code);

        var latest = (await EventsAsync())
            .GroupBy(published => published.IngredientId)
            .ToDictionary(group => group.Key, group => group.MaxBy(published => published.Version)!);

        var source = latest[courgette.Id];
        Assert.Equal((IngredientStates.Merged, zucchini.Id), (source.State, source.MergedIntoId));
        Assert.Empty(source.Words);

        var earlier = latest[marrow.Id];
        Assert.Equal((IngredientStates.Merged, zucchini.Id), (earlier.State, earlier.MergedIntoId));

        var survivor = latest[zucchini.Id];
        Assert.Equal(IngredientStates.Active, survivor.State);
        Assert.Equal(
            ["baby marrow", "baby marrows", "courgette", "courgettes", "zucchini"],
            survivor.Words.Select(word => word.Form).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_refused_write_publishes_nothing()
    {
        var created = await catalog.CreatedAsync(New("basil", "basil"));
        var before = (await catalog.Host.OutboxAsync()).Count;

        var stale = await catalog.Admin(admin => admin.SaveAsync(created.Id, Save(created) with { Version = 99 }, None));
        Assert.False(stale.Succeeded);

        var taken = await catalog.Admin(admin => admin.CreateAsync(New("sweet-basil", "basil"), None));
        Assert.False(taken.Succeeded);

        Assert.Equal(before, (await catalog.Host.OutboxAsync()).Count);
    }

    [Fact]
    public async Task Every_starter_ingredient_is_born_with_its_event_and_a_second_load_publishes_nothing()
    {
        Assert.True(await catalog.ImportStarterAsync());
        Assert.False(await catalog.ImportStarterAsync());

        var events = await EventsAsync();
        var count = await catalog.Host.QueryAsync(context => context.Ingredients.CountAsync());

        Assert.Equal(StarterCatalogue.Load().Ingredients.Count, count);
        Assert.Equal(count, events.Count);
        Assert.Equal(count, events.Select(published => published.IngredientId).Distinct().Count());
        Assert.All(events, published => Assert.NotEmpty(published.Words));
    }

    [Fact]
    public async Task The_internal_read_answers_every_ingredient_in_key_order_with_the_event_s_facts_a_page_at_a_time()
    {
        Assert.True(await catalog.ImportStarterAsync());
        var retired = await catalog.CreatedAsync(New("zzz-retired", "zzz retired"));
        await catalog.Admin(admin => admin.RetireAsync(retired.Id, new IngredientStateViewModel(retired.Version), None));

        var first = await catalog.Catalog(facade => facade.IngredientsForServicesAsync(null, None));
        var all = first.Ingredients.ToList();
        var next = first.NextAfter;
        while (next is not null)
        {
            var page = await catalog.Catalog(facade => facade.IngredientsForServicesAsync(next, None));
            Assert.True(page.Ingredients.Count <= CatalogInternalRoutes.MaxIngredientsPage);
            all.AddRange(page.Ingredients);
            next = page.NextAfter;
        }

        Assert.Equal(all.Select(ingredient => ingredient.Key).Order(StringComparer.Ordinal), all.Select(ingredient => ingredient.Key));
        Assert.Equal(await catalog.Host.QueryAsync(context => context.Ingredients.CountAsync()), all.Count);

        // The same facts the latest event carries, state included.
        var events = (await EventsAsync()).GroupBy(published => published.IngredientId).ToDictionary(group => group.Key, group => group.Last());
        Assert.All(all, ingredient =>
        {
            var published = events[ingredient.IngredientId];
            Assert.Equal((published.Key, published.State, published.Version), (ingredient.Key, ingredient.State, ingredient.Version));
            Assert.Equal(published.Words, ingredient.Words);
            Assert.Equal(published.Names, ingredient.Names);
        });
        Assert.Equal(IngredientStates.Retired, all.Single(ingredient => ingredient.Key == "zzz-retired").State);

        // After the last key there is nothing, and no next page.
        var beyond = await catalog.Catalog(facade => facade.IngredientsForServicesAsync("zzzz", None));
        Assert.Empty(beyond.Ingredients);
        Assert.Null(beyond.NextAfter);
    }

    private async Task<List<IngredientChangedV1>> EventsAsync() =>
        [
            .. (await catalog.Host.OutboxAsync())
                .Where(row => row.EventType == "Catalog.IngredientChanged.v1")
                .Select(row => JsonSerializer.Deserialize<IngredientChangedV1>(row.Body, MessageEnvelope.JsonOptions)!),
        ];
}
