using System.Text.Json;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Starter;
using PantryCooks.Catalog.Tests.Support;
using static PantryCooks.Catalog.Tests.Support.Ingredients;

namespace PantryCooks.Catalog.Tests.Catalogue;

/// <summary>
/// How a recipe measures an ingredient (RP.2.2, PC-235): weighed, by volume or poured, or unanswered. It decides whether
/// an amount of it is shown as a weight or a volume in the other measuring system, so Catalog publishes it with the
/// density it is converted by.
/// </summary>
public sealed class MeasureTests : IAsyncLifetime
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static readonly DensityViewModel Flour = new(125, 1, "cup", "USDA FoodData Central: 1 cup = 125 g.");

    private CatalogHost catalog = null!;

    public async ValueTask InitializeAsync() => catalog = await CatalogHost.CreateAsync();

    public ValueTask DisposeAsync() => catalog.DisposeAsync();

    private async Task<List<IngredientChangedV1>> EventsAsync() =>
    [
        .. (await catalog.Host.OutboxAsync())
            .Select(row => JsonSerializer.Deserialize<IngredientChangedV1>(row.Body, MessageEnvelope.JsonOptions)!),
    ];

    [Fact]
    public async Task An_ingredient_keeps_its_answer_and_anyone_reads_it()
    {
        var created = await catalog.CreatedAsync(New("flour", "flour", aisle: "baking", density: Flour) with { Measure = IngredientMeasures.Weighed });

        Assert.Equal(IngredientMeasures.Weighed, created.Measure);
        Assert.Equal(IngredientMeasures.Weighed, (await catalog.Catalog(facade => facade.GetIngredientAsync("flour", null, None))).Value!.Measure);

        // No answer is no answer: unanswered on a create stores nothing.
        var plain = await catalog.CreatedAsync(New("chicken", "chicken") with { Measure = IngredientMeasureRequests.Unanswered });
        Assert.Null(plain.Measure);
    }

    [Theory]
    [InlineData("heavy")]
    [InlineData("Weighed")]
    [InlineData("liquid")]
    public async Task An_answer_that_is_not_one_is_refused_under_measure(string measure)
    {
        var refused = await catalog.Admin(admin => admin.CreateAsync(New("flour", "flour") with { Measure = measure }, None));

        Assert.Equal(CatalogErrorCodes.IngredientInvalid, refused.Error?.Code);
        Assert.Equal(["measure"], refused.Error!.FieldErrors.Keys);
    }

    [Fact]
    public async Task A_save_that_leaves_the_answer_out_keeps_it_and_unanswered_clears_it()
    {
        var created = await catalog.CreatedAsync(New("milk", "milk") with { Measure = IngredientMeasures.Poured });

        var kept = await catalog.Admin(admin => admin.SaveAsync(created.Id, Save(created), None));
        Assert.Equal(IngredientMeasures.Poured, kept.Value!.Measure);

        var changed = await catalog.Admin(admin => admin.SaveAsync(kept.Value.Id, Save(kept.Value) with { Measure = IngredientMeasures.ByVolume }, None));
        Assert.Equal(IngredientMeasures.ByVolume, changed.Value!.Measure);

        var cleared = await catalog.Admin(admin => admin.SaveAsync(
            changed.Value.Id, Save(changed.Value) with { Measure = IngredientMeasureRequests.Unanswered }, None));
        Assert.Null(cleared.Value!.Measure);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_answer_is_refused_rather_than_read_as_keep_or_clear(string blank)
    {
        var refusedCreate = await catalog.Admin(admin => admin.CreateAsync(New("cocoa", "cocoa") with { Measure = blank }, None));
        Assert.Equal(["measure"], refusedCreate.Error!.FieldErrors.Keys);

        var cocoa = await catalog.CreatedAsync(New("cocoa", "cocoa") with { Measure = IngredientMeasures.Weighed });
        var refusedSave = await catalog.Admin(admin => admin.SaveAsync(cocoa.Id, Save(cocoa) with { Measure = blank }, None));

        Assert.Equal(CatalogErrorCodes.IngredientInvalid, refusedSave.Error?.Code);
        Assert.Equal(["measure"], refusedSave.Error!.FieldErrors.Keys);
        Assert.Equal(IngredientMeasures.Weighed, (await catalog.Admin(admin => admin.GetAsync(cocoa.Id, None))).Value!.Measure);
    }

    [Fact]
    public async Task A_merge_keeps_the_survivor_s_answer_and_takes_the_source_s_when_it_has_none()
    {
        var zucchini = await catalog.CreatedAsync(New("zucchini", "zucchini"));
        var courgette = await catalog.CreatedAsync(New("courgette", "courgette") with { Measure = IngredientMeasures.ByVolume });

        Assert.True((await catalog.Admin(admin => admin.MergeAsync(
            courgette.Id, new MergeIngredientViewModel(courgette.Version, zucchini.Id, zucchini.Version), None))).Succeeded);
        var survivor = (await catalog.Admin(admin => admin.GetAsync(zucchini.Id, None))).Value!;
        Assert.Equal(IngredientMeasures.ByVolume, survivor.Measure);

        var marrow = await catalog.CreatedAsync(New("marrow", "marrow") with { Measure = IngredientMeasures.Weighed });
        Assert.True((await catalog.Admin(admin => admin.MergeAsync(
            marrow.Id, new MergeIngredientViewModel(marrow.Version, zucchini.Id, survivor.Version), None))).Succeeded);
        Assert.Equal(IngredientMeasures.ByVolume, (await catalog.Admin(admin => admin.GetAsync(zucchini.Id, None))).Value!.Measure);
    }

    [Fact]
    public async Task Every_ingredient_event_carries_its_density_as_entered_and_its_answer()
    {
        await catalog.CreatedAsync(New("flour", "flour", aisle: "baking", density: Flour) with { Measure = IngredientMeasures.Weighed });
        await catalog.CreatedAsync(New("chicken", "chicken"));

        var events = await EventsAsync();
        var flour = events.Single(published => published.Key == "flour").Measures!;
        Assert.Equal(IngredientMeasures.Weighed, flour.Measure);
        Assert.Equal((125m, 1m, "cup"), (flour.Density!.Grams, flour.Density.Amount, flour.Density.Unit));
        Assert.Equal(0.528344m, flour.Density.GramsPerMillilitre);

        // Nothing known is an object with nothing in it, never a missing object: that is how a consumer tells it from
        // a message that predates measures.
        Assert.Equal(new IngredientMeasuresV1(null, null), events.Single(published => published.Key == "chicken").Measures);
    }

    [Fact]
    public async Task The_internal_read_carries_what_the_event_carries_and_a_merged_ingredient_carries_nothing()
    {
        var flour = await catalog.CreatedAsync(New("flour", "flour", aisle: "baking", density: Flour) with { Measure = IngredientMeasures.Weighed });
        var plain = await catalog.CreatedAsync(New("plain-flour", "plain flour") with { Measure = IngredientMeasures.Weighed });
        Assert.True((await catalog.Admin(admin => admin.MergeAsync(
            plain.Id, new MergeIngredientViewModel(plain.Version, flour.Id, flour.Version), None))).Succeeded);

        var page = await catalog.Catalog(facade => facade.IngredientsForServicesAsync(null, None));

        var read = page.Ingredients.Single(ingredient => ingredient.Key == "flour").Measures!;
        Assert.Equal((IngredientMeasures.Weighed, 125m, "cup"), (read.Measure, read.Density!.Grams, read.Density.Unit));
        Assert.Equal(new IngredientMeasuresV1(null, null), page.Ingredients.Single(ingredient => ingredient.Key == "plain-flour").Measures);
        Assert.Equal(new IngredientMeasuresV1(null, null), (await EventsAsync()).Last(published => published.Key == "plain-flour").Measures);
    }

    [Fact]
    public async Task The_starter_review_answers_the_starter_ingredients_once_each_with_its_event()
    {
        Assert.True(await catalog.ImportStarterAsync());
        var before = (await catalog.Host.OutboxAsync()).Count;

        Assert.True(await catalog.ImportStarterMeasuresAsync());
        Assert.False(await catalog.ImportStarterMeasuresAsync());

        var review = StarterMeasures.Load();
        var all = await EventsAsync();

        // The test's clock does not move, so the two loads' events share their time: the review's are the second
        // version of each ingredient it answered. Every entry passes the editors' rules, so every one is written.
        var events = all.Where(published => published.Version == 2).ToList();
        Assert.Equal(review.Ingredients.Count, events.Count);
        Assert.Equal(before + review.Ingredients.Count, all.Count);
        string? MeasureOf(string key) => events.SingleOrDefault(published => published.Key == key)?.Measures?.Measure;

        Assert.Equal(IngredientMeasures.Weighed, MeasureOf("all-purpose-flour"));
        Assert.Equal(IngredientMeasures.ByVolume, MeasureOf("butter"));
        Assert.Equal(IngredientMeasures.ByVolume, MeasureOf("rolled-oats"));
        Assert.Equal(IngredientMeasures.ByVolume, MeasureOf("walnuts"));
        Assert.Equal(IngredientMeasures.Poured, MeasureOf("milk"));

        // Meat, produce and cheese are deliberately unanswered: no event, and a weight of them stays a weight.
        Assert.Null(MeasureOf("chicken-thigh"));
        Assert.Null(MeasureOf("onion"));
        Assert.Null(MeasureOf("cheddar"));
    }

    [Fact]
    public async Task The_starter_review_leaves_an_ingredient_an_editor_has_answered_alone()
    {
        Assert.True(await catalog.ImportStarterAsync());
        var butter = (await catalog.Catalog(facade => facade.GetIngredientAsync("butter", null, None))).Value!;
        var admin = (await catalog.Admin(facade => facade.GetAsync(butter.Id, None))).Value!;
        Assert.True((await catalog.Admin(facade => facade.SaveAsync(admin.Id, Save(admin) with { Measure = IngredientMeasures.Weighed }, None))).Succeeded);

        Assert.True(await catalog.ImportStarterMeasuresAsync());

        Assert.Equal(IngredientMeasures.Weighed, (await catalog.Admin(facade => facade.GetAsync(butter.Id, None))).Value!.Measure);
    }

    [Fact]
    public void The_review_names_only_starter_ingredients_each_once_with_an_answer_Catalog_takes()
    {
        var review = StarterMeasures.Load();
        var starter = StarterCatalogue.Load().Ingredients.Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);

        Assert.Equal("measures-2026.12.1", review.Version);
        Assert.All(review.Ingredients, entry => Assert.Contains(entry.Key, starter));
        Assert.All(review.Ingredients, entry => Assert.Contains(entry.Measure, IngredientMeasures.All));
        Assert.Equal(review.Ingredients.Count, review.Ingredients.Select(entry => entry.Key).Distinct(StringComparer.Ordinal).Count());
    }
}
