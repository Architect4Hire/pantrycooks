using System.Text.Json;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Starter;
using PantryCooks.Catalog.Tests.Support;
using static PantryCooks.Catalog.Tests.Support.Ingredients;

namespace PantryCooks.Catalog.Tests.Catalogue;

/// <summary>
/// An ingredient's diet answers (RP.1.9): vegetarian, vegan and gluten-free, each suitable or not with its source, or
/// unanswered — which is not confirmed, never suitable. They may never say less than the allergens do.
/// </summary>
public sealed class DietTests : IAsyncLifetime
{
    private const string Review = "Reviewed by an editor: made only from the plant.";

    private static readonly CancellationToken None = CancellationToken.None;

    private CatalogHost catalog = null!;

    public async ValueTask InitializeAsync() => catalog = await CatalogHost.CreateAsync();

    public ValueTask DisposeAsync() => catalog.DisposeAsync();

    private static DietAnswerViewModel Diet(string diet, string status = DietStatuses.Suitable, string? source = DietSources.EditorReview, string? citation = Review) =>
        new(diet, status, source, citation);

    [Fact]
    public async Task An_ingredient_keeps_its_answers_and_a_visitor_reads_every_diet_unanswered_ones_as_not_confirmed()
    {
        var created = await catalog.Admin(admin => admin.CreateAsync(
            New("lentil", "lentil", "lentils") with { Diets = [Diet("vegan"), Diet("vegetarian")] }, None));

        Assert.True(created.Succeeded, created.Error?.Code);
        Assert.Equal(
            [new DietAnswerServiceModel("vegetarian", "suitable", "editor-review", Review), new DietAnswerServiceModel("vegan", "suitable", "editor-review", Review)],
            created.Value!.Diets);

        var read = await catalog.Catalog(facade => facade.GetIngredientAsync("lentil", null, None));
        Assert.Equal(
            [("vegetarian", "suitable"), ("vegan", "suitable"), ("gluten-free", "not-confirmed")],
            read.Value!.Diets.Select(diet => (diet.Diet, diet.Status)));
        Assert.Null(read.Value.Diets[2].Source);
    }

    [Theory]
    [InlineData("dairy-free", DietStatuses.Suitable, DietSources.EditorReview, Review, "diets[0].diet")]
    [InlineData("low-carb", DietStatuses.Suitable, DietSources.EditorReview, Review, "diets[0].diet")]
    [InlineData("vegan", "not-confirmed", DietSources.EditorReview, Review, "diets[0].status")]
    [InlineData("vegan", DietStatuses.Suitable, "regulatory-list", Review, "diets[0].source")]
    [InlineData("vegan", DietStatuses.Suitable, null, Review, "diets[0].source")]
    [InlineData("vegan", DietStatuses.Suitable, DietSources.EditorReview, null, "diets[0].citation")]
    public async Task An_answer_that_is_not_one_is_refused_under_its_field(string diet, string status, string? source, string? citation, string field)
    {
        var refused = await catalog.Admin(admin => admin.CreateAsync(
            New("lentil", "lentil") with { Diets = [Diet(diet, status, source, citation)] }, None));

        Assert.Equal(CatalogErrorCodes.IngredientInvalid, refused.Error?.Code);
        Assert.Contains(field, refused.Error!.FieldErrors!.Keys);
    }

    [Fact]
    public async Task A_diet_answered_twice_is_refused()
    {
        var refused = await catalog.Admin(admin => admin.CreateAsync(
            New("lentil", "lentil") with { Diets = [Diet("vegan"), Diet("vegan", DietStatuses.NotSuitable)] }, None));

        Assert.Contains("diets[1].diet", refused.Error!.FieldErrors!.Keys);
    }

    [Theory]
    [InlineData("milk", "vegan")]
    [InlineData("eggs", "vegan")]
    [InlineData("fish", "vegan")]
    [InlineData("fish", "vegetarian")]
    [InlineData("crustacean-shellfish", "vegetarian")]
    [InlineData("wheat", "gluten-free")]
    public async Task An_answer_that_says_less_than_the_allergens_is_refused(string allergen, string diet)
    {
        var refused = await catalog.Admin(admin => admin.CreateAsync(
            New("mixed", "mixed thing", allergens: [Contains(allergen)]) with { Diets = [Diet(diet)] }, None));

        Assert.Equal(CatalogErrorCodes.IngredientInvalid, refused.Error?.Code);
        Assert.Contains("diets", refused.Error!.FieldErrors!.Keys);
    }

    [Fact]
    public async Task Vegan_and_not_vegetarian_is_refused()
    {
        var refused = await catalog.Admin(admin => admin.CreateAsync(
            New("odd", "odd thing") with { Diets = [Diet("vegetarian", DietStatuses.NotSuitable), Diet("vegan")] }, None));

        Assert.Contains("diets", refused.Error!.FieldErrors!.Keys);
    }

    [Fact]
    public async Task A_save_that_leaves_diets_out_keeps_them_and_an_empty_list_clears_them()
    {
        var created = await catalog.CreatedAsync(New("lentil", "lentil") with { Diets = [Diet("vegan")] });

        var kept = await catalog.Admin(admin => admin.SaveAsync(created.Id, Save(created) with { Diets = null }, None));
        Assert.Equal(["vegan"], kept.Value!.Diets.Select(diet => diet.Diet));

        var cleared = await catalog.Admin(admin => admin.SaveAsync(kept.Value.Id, Save(kept.Value) with { Diets = [] }, None));
        Assert.Empty(cleared.Value!.Diets);
    }

    [Fact]
    public async Task A_merge_takes_the_answers_the_survivor_lacks_and_refuses_two_that_disagree()
    {
        var zucchini = await catalog.CreatedAsync(New("zucchini", "zucchini") with { Diets = [Diet("vegan")] });
        var courgette = await catalog.CreatedAsync(New("courgette", "courgette") with { Diets = [Diet("vegan"), Diet("gluten-free")] });

        var merged = await catalog.Admin(admin => admin.MergeAsync(
            courgette.Id, new MergeIngredientViewModel(courgette.Version, zucchini.Id, zucchini.Version), None));
        Assert.True(merged.Succeeded, merged.Error?.Code);

        var survivor = await catalog.Admin(admin => admin.GetAsync(zucchini.Id, None));
        Assert.Equal(["vegan", "gluten-free"], survivor.Value!.Diets.Select(diet => diet.Diet));

        var marrow = await catalog.CreatedAsync(New("marrow", "marrow") with { Diets = [Diet("vegan", DietStatuses.NotSuitable, citation: "Reviewed: sold glazed with honey.")] });
        var refused = await catalog.Admin(admin => admin.MergeAsync(
            marrow.Id, new MergeIngredientViewModel(marrow.Version, zucchini.Id, survivor.Value.Version), None));

        Assert.Equal(CatalogErrorCodes.MergeDietConflict, refused.Error?.Code);
    }

    [Fact]
    public async Task A_merge_whose_answers_would_contradict_its_allergens_together_is_refused()
    {
        var milk = await catalog.CreatedAsync(New("whole-milk", "whole milk", allergens: [Contains("milk")]));
        var oatDrink = await catalog.CreatedAsync(New("oat-drink", "oat drink") with { Diets = [Diet("vegan")] });

        var refused = await catalog.Admin(admin => admin.MergeAsync(
            oatDrink.Id, new MergeIngredientViewModel(oatDrink.Version, milk.Id, milk.Version), None));

        Assert.Equal(CatalogErrorCodes.MergeDietConflict, refused.Error?.Code);
    }

    [Fact]
    public async Task The_starter_review_answers_the_starter_ingredients_once_each_with_its_event()
    {
        Assert.True(await catalog.ImportStarterAsync());
        var before = (await catalog.Host.OutboxAsync()).Count;

        Assert.True(await catalog.ImportStarterDietsAsync());
        Assert.False(await catalog.ImportStarterDietsAsync());

        var review = StarterDiets.Load();
        var answered = await catalog.Host.QueryAsync(context =>
            Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
                context.IngredientDiets.Select(diet => diet.IngredientId).Distinct()));

        // Every entry the review has passes the editors' rules, so every one is written.
        Assert.Equal(review.Ingredients.Count, answered.Count);

        // The test's clock does not move, so the two loads' events share their time: the review's are the second
        // version of each ingredient it answered.
        var all = (await catalog.Host.OutboxAsync())
            .Select(row => JsonSerializer.Deserialize<IngredientChangedV1>(row.Body, MessageEnvelope.JsonOptions)!)
            .ToList();
        var events = all.Where(published => published.Version == 2).ToList();
        Assert.Equal(review.Ingredients.Count, events.Count);
        Assert.Equal(before + review.Ingredients.Count, all.Count);

        IReadOnlyList<(string, string)> DietsOf(string key) =>
            [.. events.Single(published => published.Key == key).Diets!.Select(diet => (diet.Diet, diet.Status))];

        Assert.Equal([("vegetarian", "not-suitable"), ("vegan", "not-suitable"), ("gluten-free", "suitable")], DietsOf("parmesan"));
        Assert.Equal([("vegetarian", "suitable"), ("vegan", "not-suitable"), ("gluten-free", "suitable")], DietsOf("honey"));
        Assert.Equal([("vegetarian", "suitable"), ("vegan", "suitable"), ("gluten-free", "not-suitable")], DietsOf("barley"));
        Assert.Equal([("vegetarian", "suitable"), ("vegan", "suitable")], DietsOf("rolled-oats"));
        Assert.DoesNotContain(events, published => published.Key == "dry-red-wine");

        // And the allergens beside them, as Catalog holds them.
        Assert.Contains(new IngredientAllergenV1("milk", "contains"), events.Single(published => published.Key == "parmesan").Allergens!);
    }

    [Fact]
    public async Task The_starter_review_leaves_an_ingredient_an_editor_has_answered_alone()
    {
        Assert.True(await catalog.ImportStarterAsync());
        var honey = (await catalog.Catalog(facade => facade.GetIngredientAsync("honey", null, None))).Value!;
        var admin = (await catalog.Admin(facade => facade.GetAsync(honey.Id, None))).Value!;
        var answered = await catalog.Admin(facade => facade.SaveAsync(
            admin.Id, Save(admin) with { Diets = [Diet("gluten-free", citation: "Our own review.")] }, None));
        Assert.True(answered.Succeeded, answered.Error?.Code);

        Assert.True(await catalog.ImportStarterDietsAsync());

        var after = await catalog.Admin(facade => facade.GetAsync(honey.Id, None));
        Assert.Equal([("gluten-free", "Our own review.")], after.Value!.Diets.Select(diet => (diet.Diet, diet.Citation)));
    }

    [Fact]
    public async Task Every_ingredient_event_carries_its_allergen_and_diet_answers()
    {
        await catalog.CreatedAsync(New("butter", "butter", allergens: [Contains("milk")]) with { Diets = [Diet("vegan", DietStatuses.NotSuitable)] });

        var published = JsonSerializer.Deserialize<IngredientChangedV1>(
            Assert.Single(await catalog.Host.OutboxAsync()).Body, MessageEnvelope.JsonOptions)!;

        Assert.Equal([new IngredientAllergenV1("milk", "contains")], published.Allergens);
        Assert.Equal([new IngredientDietV1("vegan", "not-suitable")], published.Diets);
    }

    [Fact]
    public void Catalog_s_allergen_and_diet_keys_are_the_ones_it_publishes()
    {
        Assert.Equal(PantryCooks.Catalog.Domain.Managers.Reference.CatalogVocabulary.Allergens.Select(term => term.Key), IngredientFacts.Allergens);
        Assert.Equal(DietStatuses.Answerable, IngredientFacts.Diets);
        Assert.All(IngredientFacts.Diets, diet => Assert.Contains(diet, PantryCooks.Catalog.Domain.Managers.Reference.CatalogVocabulary.Diets.Select(term => term.Key)));
    }
}
