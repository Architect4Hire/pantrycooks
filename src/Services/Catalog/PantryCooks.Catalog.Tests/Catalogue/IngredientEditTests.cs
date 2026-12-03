using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Tests.Support;
using static PantryCooks.Catalog.Tests.Support.Ingredients;

namespace PantryCooks.Catalog.Tests.Catalogue;

/// <summary>
/// An editor's create and save (AD-03): what a valid ingredient is, that no allergen is recorded without a source, that
/// a word means one ingredient, and that a save from an old read is refused rather than lost.
/// </summary>
public sealed class IngredientEditTests : IAsyncLifetime
{
    private CatalogHost catalog = null!;

    public async ValueTask InitializeAsync() => catalog = await CatalogHost.CreateAsync();

    public ValueTask DisposeAsync() => catalog.DisposeAsync();

    [Fact]
    public async Task A_new_ingredient_is_stored_with_every_field_and_version_one()
    {
        var created = await catalog.CreatedAsync(New(
            "all-purpose-flour", "all-purpose flour",
            synonyms: [Term("plain flour"), Term("flour")],
            aisle: "baking",
            density: new DensityViewModel(125, 1, "cup", "USDA FDC 168894: 1 cup = 125 g."),
            allergens: [Contains("wheat"), DoesNotContain("milk")],
            nutrition: [new NutritionLinkViewModel("usda-fdc", "168894")]));

        Assert.Equal(1, created.Version);
        Assert.Equal(IngredientStatuses.Active, created.Status);
        Assert.Equal("all-purpose flour", Assert.Single(created.Names).Singular);
        Assert.Equal(["plain flour", "flour"], created.Synonyms.Select(synonym => synonym.Singular));
        Assert.Equal("baking", created.Aisle);
        Assert.Equal(["milk", "wheat"], created.Allergens.Select(flag => flag.Allergen));
        Assert.Equal("168894", Assert.Single(created.Nutrition).ExternalId);
    }

    [Theory]
    [InlineData(125, 1, "cup", 0.528344)]
    [InlineData(8, 1, "tbsp", 0.541024)]
    [InlineData(1000, 1, "l", 1.0)]
    [InlineData(30, 0.25, "cup", 0.507210)]
    public async Task The_server_works_out_grams_per_millilitre_from_what_the_editor_entered(
        double grams, double amount, string unit, double expected)
    {
        var created = await catalog.CreatedAsync(New("thing", "thing",
            density: new DensityViewModel((decimal)grams, (decimal)amount, unit, "Weighed in the test kitchen.")));

        Assert.Equal((decimal)expected, created.Density!.GramsPerMillilitre, 6);
        Assert.Equal((decimal)grams, created.Density.Grams);
        Assert.Equal(unit, created.Density.Unit);
    }

    [Fact]
    public async Task A_density_needs_a_volume_unit_a_source_and_a_figure_a_food_could_have()
    {
        var byWeight = await catalog.CreateAsync(New("a", "a", density: new DensityViewModel(100, 1, "oz", "x")));
        var noSource = await catalog.CreateAsync(New("b1", "b", density: new DensityViewModel(100, 1, "cup", " ")));
        var absurd = await catalog.CreateAsync(New("c1", "c", density: new DensityViewModel(5000, 1, "tsp", "Typed in a hurry.")));

        Assert.True(byWeight.Error!.FieldErrors.ContainsKey("density.unit"));
        Assert.True(noSource.Error!.FieldErrors.ContainsKey("density.citation"));
        Assert.True(absurd.Error!.FieldErrors.ContainsKey("density"));
    }

    [Theory]
    [InlineData(null, AllergenSources.RegulatoryList, "FD&C Act.", "allergens[0].status")]
    [InlineData(AllergenStatuses.Contains, null, "FD&C Act.", "allergens[0].source")]
    [InlineData(AllergenStatuses.Contains, "a-blog", "FD&C Act.", "allergens[0].source")]
    [InlineData(AllergenStatuses.Contains, AllergenSources.RegulatoryList, null, "allergens[0].citation")]
    [InlineData(AllergenStatuses.DoesNotContain, AllergenSources.EditorReview, "   ", "allergens[0].citation")]
    [InlineData(AllergenStatuses.NotConfirmed, AllergenSources.EditorReview, "Reviewed.", "allergens[0].status")]
    public async Task No_allergen_is_recorded_without_its_status_and_source(string? status, string? source, string? citation, string field)
    {
        var refused = await catalog.CreateAsync(New("peanut", "peanut", allergens: [new AllergenFlagViewModel("peanuts", status, source, citation)]));

        Assert.Equal(CatalogErrorCodes.IngredientInvalid, refused.Error?.Code);
        Assert.True(refused.Error!.FieldErrors.ContainsKey(field), string.Join(", ", refused.Error.FieldErrors.Keys));
        Assert.Null((await catalog.LookupAsync("peanut")).Value!.Match);
    }

    [Fact]
    public async Task Does_not_contain_rests_on_a_review_never_on_the_regulatory_list()
    {
        var refused = await catalog.CreateAsync(New("carrot", "carrot",
            allergens: [new AllergenFlagViewModel("milk", AllergenStatuses.DoesNotContain, AllergenSources.RegulatoryList, "FD&C Act.")]));

        Assert.True(refused.Error!.FieldErrors.ContainsKey("allergens[0].source"));
    }

    [Fact]
    public async Task An_allergen_outside_the_nine_or_listed_twice_is_refused()
    {
        var unknown = await catalog.CreateAsync(New("celery", "celery", allergens: [Contains("celery")]));
        var twice = await catalog.CreateAsync(New("milk", "milk", allergens: [Contains("milk"), DoesNotContain("milk")]));

        Assert.True(unknown.Error!.FieldErrors.ContainsKey("allergens[0].allergen"));
        Assert.True(twice.Error!.FieldErrors.ContainsKey("allergens[1].allergen"));
    }

    [Fact]
    public async Task Every_list_must_be_sent_so_none_is_cleared_by_leaving_it_out()
    {
        var refused = await catalog.CreateAsync(new CreateIngredientViewModel("salt", [Term("salt")], null, null, null, null, null));

        Assert.Equal(["allergens", "nutrition", "synonyms"], refused.Error!.FieldErrors.Keys.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("Red Onion")]
    [InlineData("red_onion")]
    [InlineData("-onion")]
    [InlineData("onion-")]
    [InlineData("red--onion")]
    [InlineData("o")]
    public async Task A_key_is_lower_case_letters_digits_and_single_hyphens(string key) =>
        Assert.True((await catalog.CreateAsync(New(key, "red onion"))).Error!.FieldErrors.ContainsKey("key"));

    [Fact]
    public async Task A_name_in_the_default_locale_is_required_and_only_supported_locales_are_taken()
    {
        var noName = await catalog.CreateAsync(new CreateIngredientViewModel("x1", [], [], null, null, [], []));
        var french = await catalog.CreateAsync(new CreateIngredientViewModel("x2", [Term("oignon", locale: "fr-FR")], [], null, null, [], []));
        var twoNames = await catalog.CreateAsync(new CreateIngredientViewModel("x3", [Term("onion"), Term("brown onion")], [], null, null, [], []));

        Assert.True(noName.Error!.FieldErrors.ContainsKey("names"));
        Assert.True(french.Error!.FieldErrors.ContainsKey("names[0].locale"));
        Assert.True(twoNames.Error!.FieldErrors.ContainsKey("names"));
    }

    [Fact]
    public async Task A_key_already_used_is_a_conflict_on_the_key()
    {
        await catalog.CreatedAsync(New("onion", "onion", "onions"));

        var again = await catalog.CreateAsync(New("onion", "yellow onion"));

        Assert.Equal(CatalogErrorCodes.KeyTaken, again.Error?.Code);
        Assert.True(again.Error!.FieldErrors.ContainsKey("key"));
    }

    [Fact]
    public async Task A_word_another_ingredient_has_is_refused_naming_whose_it_is()
    {
        await catalog.CreatedAsync(New("zucchini", "zucchini", synonyms: [Term("courgette", "courgettes")]));

        var refused = await catalog.CreateAsync(New("marrow", "marrow", synonyms: [Term("baby marrow"), Term("Courgettes")]));

        Assert.Equal(CatalogErrorCodes.TermTaken, refused.Error?.Code);
        var message = Assert.Single(refused.Error!.FieldErrors["synonyms[1].singular"]);
        Assert.Contains("zucchini (zucchini)", message, StringComparison.Ordinal);
        Assert.Null((await catalog.LookupAsync("marrow")).Value!.Match);
    }

    [Fact]
    public async Task One_ingredients_own_words_may_share_a_form_and_the_name_is_kept_for_it()
    {
        var created = await catalog.CreatedAsync(New("fish", "fish", "fish", synonyms: [Term("Fish")]));

        var match = (await catalog.LookupAsync("fish")).Value!.Match!;
        Assert.Equal(created.Id, match.Id);
        Assert.Equal(LookupKinds.Name, match.MatchedBy);
    }

    [Fact]
    public async Task A_save_replaces_the_ingredient_and_its_words_and_moves_the_version_on()
    {
        var created = await catalog.CreatedAsync(New("scallion", "scallion", "scallions", synonyms: [Term("spring onion", "spring onions")]));

        var saved = await catalog.Admin(admin => admin.SaveAsync(created.Id,
            Save(created, save => save with { Names = [Term("green onion", "green onions")], Synonyms = [Term("scallion", "scallions")] }),
            CancellationToken.None));

        Assert.True(saved.Succeeded);
        Assert.Equal(2, saved.Value!.Version);
        Assert.Equal("green onion", (await catalog.LookupAsync("scallions")).Value!.Match?.Name);
        Assert.Equal(LookupKinds.Name, (await catalog.LookupAsync("green onion")).Value!.Match?.MatchedBy);
        Assert.Null((await catalog.LookupAsync("spring onion")).Value!.Match);
    }

    [Fact]
    public async Task A_save_from_an_old_version_is_refused_and_writes_nothing()
    {
        var created = await catalog.CreatedAsync(New("leek", "leek", "leeks"));
        var first = await catalog.Admin(admin => admin.SaveAsync(created.Id, Save(created, save => save with { Aisle = "produce" }), CancellationToken.None));
        Assert.True(first.Succeeded);

        var stale = await catalog.Admin(admin => admin.SaveAsync(created.Id,
            Save(created, save => save with { Synonyms = [Term("allium")] }), CancellationToken.None));

        Assert.Equal(CatalogErrorCodes.Stale, stale.Error?.Code);
        Assert.Null((await catalog.LookupAsync("allium")).Value!.Match);
        Assert.Equal(2, (await catalog.Admin(admin => admin.GetAsync(created.Id, CancellationToken.None))).Value!.Version);
    }

    [Fact]
    public async Task Taking_a_density_or_an_allergen_away_removes_it()
    {
        var created = await catalog.CreatedAsync(New("honey", "honey", aisle: "baking",
            density: new DensityViewModel(339, 1, "cup", "USDA FDC 169640."), allergens: [DoesNotContain("milk")]));

        var saved = await catalog.Admin(admin => admin.SaveAsync(created.Id,
            Save(created, save => save with { Density = null, Allergens = [] }), CancellationToken.None));

        Assert.Null(saved.Value!.Density);
        Assert.Empty(saved.Value.Allergens);
    }

    [Fact]
    public async Task An_unknown_ingredient_is_not_found()
    {
        var unknown = Guid.NewGuid();

        Assert.Equal(CatalogErrorCodes.IngredientNotFound, (await catalog.Admin(admin => admin.GetAsync(unknown, CancellationToken.None))).Error?.Code);
        Assert.Equal(CatalogErrorCodes.IngredientNotFound,
            (await catalog.Admin(admin => admin.RetireAsync(unknown, new IngredientStateViewModel(1), CancellationToken.None))).Error?.Code);
    }

    [Fact]
    public async Task The_editors_list_pages_in_key_order_and_filters_by_status_and_words()
    {
        foreach (var key in new[] { "apple", "banana", "cherry", "date", "elderberry" })
        {
            await catalog.CreatedAsync(New(key, key));
        }

        var banana = (await catalog.LookupAsync("banana")).Value!.Match!;
        await catalog.Admin(admin => admin.RetireAsync(banana.Id, new IngredientStateViewModel(1), CancellationToken.None));

        var first = (await catalog.Admin(admin => admin.ListAsync(null, null, null, 2, CancellationToken.None))).Value!;
        var second = (await catalog.Admin(admin => admin.ListAsync(null, null, first.NextCursor, 2, CancellationToken.None))).Value!;
        var retired = (await catalog.Admin(admin => admin.ListAsync(null, "retired", null, null, CancellationToken.None))).Value!;
        var all = (await catalog.Admin(admin => admin.ListAsync(null, "all", null, null, CancellationToken.None))).Value!;
        var search = (await catalog.Admin(admin => admin.ListAsync("ELDER", null, null, null, CancellationToken.None))).Value!;

        Assert.Equal(["apple", "cherry"], first.Items.Select(item => item.Key));
        Assert.Equal(["date", "elderberry"], second.Items.Select(item => item.Key));
        Assert.Null(second.NextCursor);
        Assert.Equal(["banana"], retired.Items.Select(item => item.Key));
        Assert.Equal(5, all.Items.Count);
        Assert.Equal(["elderberry"], search.Items.Select(item => item.Key));
        Assert.Equal(CatalogErrorCodes.IngredientInvalid,
            (await catalog.Admin(admin => admin.ListAsync(null, "deleted", null, null, CancellationToken.None))).Error?.Code);
    }
}
