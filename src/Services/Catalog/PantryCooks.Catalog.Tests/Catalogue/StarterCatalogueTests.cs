using Microsoft.EntityFrameworkCore;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Reference;
using PantryCooks.Catalog.Domain.Managers.Starter;
using PantryCooks.Catalog.Tests.Support;
using static PantryCooks.Catalog.Tests.Support.Ingredients;

namespace PantryCooks.Catalog.Tests.Catalogue;

/// <summary>
/// The starter catalogue (RP.0.9): every entry passes the editors' own rules, it loads once per version, it never
/// overwrites an editor's ingredient, and every allergen flag and density in it names its source.
/// </summary>
public sealed class StarterCatalogueTests : IAsyncLifetime
{
    private CatalogHost catalog = null!;

    public async ValueTask InitializeAsync() => catalog = await CatalogHost.CreateAsync();

    public ValueTask DisposeAsync() => catalog.DisposeAsync();

    [Fact]
    public async Task Every_entry_loads_on_an_empty_catalogue_and_a_second_load_does_nothing()
    {
        var starter = StarterCatalogue.Load();

        Assert.True(await catalog.ImportStarterAsync());
        Assert.False(await catalog.ImportStarterAsync());

        var (ingredients, imports) = await catalog.Host.QueryAsync(async context =>
            (await context.Ingredients.CountAsync(), await context.StarterImports.SingleAsync()));

        Assert.Equal(starter.Ingredients.Count, ingredients);
        Assert.Equal(starter.Version, imports.Version);
        Assert.Equal(starter.Ingredients.Count, imports.Added);
        Assert.Equal(0, imports.Skipped);
    }

    [Theory]
    [InlineData("courgettes", "zucchini")]
    [InlineData("scallion", "green onion")]
    [InlineData("Jalapeno", "jalapeño")]
    [InlineData("confectioners sugar", "powdered sugar")]
    [InlineData("garbanzo beans", "chickpeas")]
    [InlineData("blueberries", "blueberry")]
    [InlineData("cherry tomatoes", "cherry tomato")]
    [InlineData("bay leaves", "bay leaf")]
    [InlineData("flour", "all-purpose flour")]
    public async Task The_starter_catalogue_answers_the_words_cooks_type(string query, string name)
    {
        await catalog.ImportStarterAsync();

        Assert.Equal(name, (await catalog.LookupAsync(query)).Value!.Match?.Name);
    }

    [Fact]
    public async Task An_editors_ingredient_is_never_overwritten_by_the_starter_catalogue()
    {
        var mine = await catalog.CreatedAsync(New("zucchini", "summer squash, green", synonyms: [Term("my squash")]));
        var mineToo = await catalog.CreatedAsync(New("my-onion", "spring onion"));

        await catalog.ImportStarterAsync();

        var zucchini = (await catalog.Admin(admin => admin.GetAsync(mine.Id, CancellationToken.None))).Value!;
        Assert.Equal("summer squash, green", zucchini.Names[0].Singular);
        Assert.Equal(1, zucchini.Version);
        Assert.Equal(mineToo.Id, (await catalog.LookupAsync("spring onion")).Value!.Match?.Id);

        // The starter's green onion claims "spring onion" too, so it is left out rather than taking the word.
        Assert.Null((await catalog.LookupAsync("scallion")).Value!.Match);
        var import = await catalog.Host.QueryAsync(context => context.StarterImports.SingleAsync());
        Assert.Equal(2, import.Skipped);
    }

    [Fact]
    public void Every_allergen_flag_in_the_starter_catalogue_names_its_source()
    {
        var flags = StarterCatalogue.Load().Ingredients.SelectMany(entry => entry.Allergens ?? []).ToList();

        Assert.NotEmpty(flags);
        Assert.All(flags, flag =>
        {
            Assert.Contains(flag.Status, AllergenStatuses.Stored);
            Assert.Contains(flag.Source, AllergenSources.All);
            Assert.False(string.IsNullOrWhiteSpace(flag.Citation));
        });
        Assert.All(flags.Where(flag => flag.Status == AllergenStatuses.Contains), flag => Assert.Equal(AllergenSources.RegulatoryList, flag.Source));
    }

    [Fact]
    public void A_packaged_or_mixed_food_is_never_said_to_be_free_of_an_allergen()
    {
        var soySauce = StarterCatalogue.Load().Ingredients.Single(entry => entry.Key == "soy-sauce");

        var flag = Assert.Single(soySauce.Allergens!);
        Assert.Equal(("soybeans", AllergenStatuses.Contains), (flag.Key, flag.Status));
    }

    [Fact]
    public void Every_density_cites_usda_fooddata_central_and_its_nutrition_link_names_the_same_food()
    {
        var withDensity = StarterCatalogue.Load().Ingredients.Where(entry => entry.Density is not null).ToList();

        Assert.NotEmpty(withDensity);
        Assert.All(withDensity, entry =>
        {
            var link = Assert.Single(entry.Nutrition!);
            Assert.Equal("usda-fdc", link!.Source);
            Assert.StartsWith("USDA FoodData Central, SR Legacy", entry.Density!.Citation, StringComparison.Ordinal);
            Assert.Contains($"FDC {link.ExternalId} ", entry.Density.Citation, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Starter_densities_are_worked_out_by_the_server_from_the_usda_portion()
    {
        await catalog.ImportStarterAsync();

        var onion = (await catalog.Catalog(facade => facade.GetIngredientAsync("onion", null, CancellationToken.None))).Value!;

        // USDA FDC 170000 "Onions, raw": 1 cup, chopped = 160 g.
        Assert.Equal(160m, onion.Density!.Grams);
        Assert.Equal("cup", onion.Density.Unit);
        Assert.Equal(0.676280m, onion.Density.GramsPerMillilitre);
        Assert.Equal("170000", Assert.Single(onion.Nutrition).ExternalId);
    }

    [Fact]
    public void The_allergen_and_diet_keys_are_identitys_preference_keys()
    {
        // PC-41: Identity's preferences store these keys; Catalog's terms take exactly the same ones.
        Assert.Equal(
            ["milk", "eggs", "fish", "crustacean-shellfish", "tree-nuts", "peanuts", "wheat", "soybeans", "sesame"],
            CatalogVocabulary.Allergens.Select(term => term.Key));
        Assert.Equal(
            ["vegetarian", "vegan", "pescatarian", "gluten-free", "dairy-free", "low-carb", "keto", "paleo"],
            CatalogVocabulary.Diets.Select(term => term.Key));
    }

    [Fact]
    public void Every_reference_term_has_words_in_every_locale_the_catalogue_can_serve()
    {
        var terms = CatalogVocabulary.Aisles.Concat(CatalogVocabulary.Allergens).Concat(CatalogVocabulary.Diets)
            .Concat(CatalogVocabulary.NutritionSources).Select(term => term.Labels)
            .Concat(CatalogVocabulary.Units.Select(unit => unit.Labels));

        Assert.All(terms, labels => Assert.All(CatalogVocabulary.LocalesWithWords, locale => Assert.True(labels.ContainsKey(locale))));
    }
}
