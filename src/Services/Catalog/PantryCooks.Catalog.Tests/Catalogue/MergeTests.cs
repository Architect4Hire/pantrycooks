using Microsoft.EntityFrameworkCore;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Tests.Support;
using static PantryCooks.Catalog.Tests.Support.Ingredients;

namespace PantryCooks.Catalog.Tests.Catalogue;

/// <summary>
/// Merging a duplicate into the ingredient it duplicates (RP.0.9): never a hard delete. The merged one's words move to
/// the survivor, the survivor takes what it lacks, the merged one answers as the survivor from then on, and two that
/// disagree about an allergen are not merged until an editor settles it.
/// </summary>
public sealed class MergeTests : IAsyncLifetime
{
    private CatalogHost catalog = null!;

    public async ValueTask InitializeAsync() => catalog = await CatalogHost.CreateAsync();

    public ValueTask DisposeAsync() => catalog.DisposeAsync();

    private Task<PantryCooks.BuildingBlocks.Results.OperationResult<AdminIngredientServiceModel>> MergeAsync(
        AdminIngredientServiceModel source, AdminIngredientServiceModel target) =>
        catalog.Admin(admin => admin.MergeAsync(source.Id, new MergeIngredientViewModel(source.Version, target.Id, target.Version), CancellationToken.None));

    [Fact]
    public async Task The_merged_ingredients_words_become_the_survivors_and_its_lookups_follow()
    {
        var courgette = await catalog.CreatedAsync(New("courgette", "courgette", "courgettes", synonyms: [Term("marrow", "marrows")]));
        var zucchini = await catalog.CreatedAsync(New("zucchini", "zucchini", "zucchini"));

        var merged = await MergeAsync(courgette, zucchini);

        Assert.True(merged.Succeeded, merged.Error?.Code);
        Assert.Equal(zucchini.Id, merged.Value!.Id);
        Assert.Equal(zucchini.Version + 1, merged.Value.Version);
        Assert.Equal(["courgette", "marrow"], merged.Value.Synonyms.Select(synonym => synonym.Singular));
        Assert.Equal(["courgettes", "marrows"], merged.Value.Synonyms.Select(synonym => synonym.Plural));

        foreach (var word in new[] { "courgette", "courgettes", "marrow", "marrows", "zucchini" })
        {
            Assert.Equal(zucchini.Id, (await catalog.LookupAsync(word)).Value!.Match?.Id);
        }

        var source = (await catalog.Admin(admin => admin.GetAsync(courgette.Id, CancellationToken.None))).Value!;
        Assert.Equal(IngredientStatuses.Merged, source.Status);
        Assert.Equal(zucchini.Id, source.MergedInto?.Id);
        Assert.Equal("zucchini", source.MergedInto?.Name);
    }

    [Fact]
    public async Task Every_word_of_the_merged_ingredient_comes_across_its_plurals_included()
    {
        // The merged one's synonym repeats its own name and carries the plural the name lacks: "chive", then "Chive",
        // "chives". The plural must come across on its own rather than be left with an ingredient no lookup offers.
        var chive = await catalog.CreatedAsync(New("chive", "chive", plural: null, synonyms: [Term("Chive", "chives")]));
        var allium = await catalog.CreatedAsync(New("allium", "allium"));
        Assert.Equal(chive.Id, (await catalog.LookupAsync("chives")).Value!.Match?.Id);

        var merged = await MergeAsync(chive, allium);

        Assert.True(merged.Succeeded, merged.Error?.Code);
        Assert.Equal(allium.Id, (await catalog.LookupAsync("chive")).Value!.Match?.Id);
        var chives = (await catalog.LookupAsync("chives")).Value!.Match!;
        Assert.Equal(allium.Id, chives.Id);
        Assert.Equal(LookupKinds.Synonym, chives.MatchedBy);
        Assert.Equal(0, await catalog.Host.QueryAsync(context =>
            context.IngredientLookupKeys.CountAsync(key => key.IngredientId == chive.Id)));
    }

    [Fact]
    public async Task A_merged_ingredients_key_answers_with_the_survivor_and_says_so()
    {
        var courgette = await catalog.CreatedAsync(New("courgette", "courgette"));
        var zucchini = await catalog.CreatedAsync(New("zucchini", "zucchini"));
        await MergeAsync(courgette, zucchini);

        var read = (await catalog.Catalog(facade => facade.GetIngredientAsync("courgette", null, CancellationToken.None))).Value!;

        Assert.Equal("zucchini", read.Key);
        Assert.Equal("courgette", read.RedirectedFromKey);
    }

    [Fact]
    public async Task The_survivor_takes_the_flags_density_aisle_and_links_it_lacks_and_keeps_its_own()
    {
        var source = await catalog.CreatedAsync(New("double-cream", "double cream", aisle: "dairy-eggs",
            density: new DensityViewModel(238, 1, "cup", "USDA FDC 170859."),
            allergens: [Contains("milk"), DoesNotContain("eggs")],
            nutrition: [new NutritionLinkViewModel("usda-fdc", "170859")]));
        var target = await catalog.CreatedAsync(New("heavy-cream", "heavy cream", aisle: null,
            allergens: [Contains("milk")]));

        var merged = (await MergeAsync(source, target)).Value!;

        Assert.Equal("dairy-eggs", merged.Aisle);
        Assert.Equal(238, merged.Density!.Grams);
        Assert.Equal("170859", Assert.Single(merged.Nutrition).ExternalId);
        Assert.Equal(["milk", "eggs"], merged.Allergens.Select(flag => flag.Allergen));
        Assert.Equal(Ingredients.RegulatoryCitation, merged.Allergens[0].Citation);
        Assert.Equal(Ingredients.ReviewCitation, merged.Allergens[1].Citation);
    }

    [Fact]
    public async Task Two_ingredients_that_disagree_about_an_allergen_are_not_merged()
    {
        var source = await catalog.CreatedAsync(New("worcestershire", "worcestershire", allergens: [Contains("fish")]));
        var target = await catalog.CreatedAsync(New("worcester-sauce", "worcester sauce", allergens: [DoesNotContain("fish")]));

        var refused = await MergeAsync(source, target);

        Assert.Equal(CatalogErrorCodes.MergeAllergenConflict, refused.Error?.Code);
        Assert.Contains("Fish", refused.Error!.Message, StringComparison.Ordinal);
        Assert.Equal(source.Id, (await catalog.LookupAsync("worcestershire")).Value!.Match?.Id);
        Assert.Equal(IngredientStatuses.Active, (await catalog.Admin(admin => admin.GetAsync(source.Id, CancellationToken.None))).Value!.Status);
    }

    [Fact]
    public async Task What_was_merged_into_the_merged_one_now_points_straight_at_the_survivor()
    {
        var a = await catalog.CreatedAsync(New("aubergine", "aubergine"));
        var b = await catalog.CreatedAsync(New("brinjal", "brinjal"));
        var c = await catalog.CreatedAsync(New("eggplant", "eggplant"));

        var bAfter = (await MergeAsync(a, b)).Value!;
        await MergeAsync(bAfter, c);

        var aAfter = (await catalog.Admin(admin => admin.GetAsync(a.Id, CancellationToken.None))).Value!;
        Assert.Equal(c.Id, aAfter.MergedInto?.Id);
        Assert.Equal("eggplant", (await catalog.Catalog(facade => facade.GetIngredientAsync("aubergine", null, CancellationToken.None))).Value!.Key);
        Assert.Equal(c.Id, (await catalog.LookupAsync("aubergine")).Value!.Match?.Id);
    }

    [Fact]
    public async Task A_merged_ingredient_is_not_changed_again()
    {
        var a = await catalog.CreatedAsync(New("aubergine", "aubergine"));
        var b = await catalog.CreatedAsync(New("eggplant", "eggplant"));
        await MergeAsync(a, b);
        var merged = (await catalog.Admin(admin => admin.GetAsync(a.Id, CancellationToken.None))).Value!;

        var save = await catalog.Admin(admin => admin.SaveAsync(a.Id, Save(merged), CancellationToken.None));
        var retire = await catalog.Admin(admin => admin.RetireAsync(a.Id, new IngredientStateViewModel(merged.Version), CancellationToken.None));
        var again = await MergeAsync(merged, b);

        Assert.Equal(CatalogErrorCodes.Merged, save.Error?.Code);
        Assert.Equal(CatalogErrorCodes.Merged, retire.Error?.Code);
        Assert.Equal(CatalogErrorCodes.Merged, again.Error?.Code);
    }

    [Fact]
    public async Task An_ingredient_is_not_merged_into_itself_a_stranger_or_a_retired_one()
    {
        var a = await catalog.CreatedAsync(New("aubergine", "aubergine"));
        var b = await catalog.CreatedAsync(New("eggplant", "eggplant"));
        var retired = (await catalog.Admin(admin => admin.RetireAsync(b.Id, new IngredientStateViewModel(b.Version), CancellationToken.None))).Value!;

        var itself = await MergeAsync(a, a);
        var stranger = await catalog.Admin(admin => admin.MergeAsync(a.Id, new MergeIngredientViewModel(a.Version, Guid.NewGuid(), 1), CancellationToken.None));
        var intoRetired = await MergeAsync(a, retired);

        Assert.All([itself, stranger, intoRetired], refused =>
        {
            Assert.Equal(CatalogErrorCodes.MergeInvalid, refused.Error?.Code);
            Assert.True(refused.Error!.FieldErrors.ContainsKey("intoIngredientId"));
        });
    }

    [Fact]
    public async Task A_merge_from_an_old_read_of_either_ingredient_is_stale()
    {
        var a = await catalog.CreatedAsync(New("aubergine", "aubergine"));
        var b = await catalog.CreatedAsync(New("eggplant", "eggplant"));
        await catalog.Admin(admin => admin.SaveAsync(b.Id, Save(b, save => save with { Aisle = "other" }), CancellationToken.None));

        var stale = await MergeAsync(a, b);

        Assert.Equal(CatalogErrorCodes.Stale, stale.Error?.Code);
        Assert.Equal(a.Id, (await catalog.LookupAsync("aubergine")).Value!.Match?.Id);
    }

    [Fact]
    public async Task A_retired_ingredient_may_be_merged_into_an_active_one()
    {
        var a = await catalog.CreatedAsync(New("aubergine", "aubergine"));
        var b = await catalog.CreatedAsync(New("eggplant", "eggplant"));
        var retired = (await catalog.Admin(admin => admin.RetireAsync(a.Id, new IngredientStateViewModel(a.Version), CancellationToken.None))).Value!;

        var merged = await MergeAsync(retired, b);

        Assert.True(merged.Succeeded);
        Assert.Equal(b.Id, (await catalog.LookupAsync("aubergine")).Value!.Match?.Id);
    }
}
