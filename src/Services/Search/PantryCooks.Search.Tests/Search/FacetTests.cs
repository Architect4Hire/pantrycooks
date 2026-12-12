using PantryCooks.Catalog.Contracts;
using PantryCooks.Search.Domain.Managers.Querying;
using PantryCooks.Search.Tests.Support;
using static PantryCooks.Search.Tests.Support.TestMessages;

namespace PantryCooks.Search.Tests.Search;

/// <summary>
/// The search facets (RP.1.16, SR-03): time, diet, allergens, cuisine, course, equipment and difficulty, each with
/// its counts. One test per facet, the restriction's two rules — leaving out an allergen leaves out what is not
/// confirmed, and a count reflects the other active filters — and the bounds a request is held to.
/// </summary>
public class FacetTests
{
    private static readonly Guid Italian = Guid.CreateVersion7();
    private static readonly Guid Indian = Guid.CreateVersion7();
    private static readonly Guid Dessert = Guid.CreateVersion7();
    private static readonly Guid Wok = Guid.CreateVersion7();
    private static readonly Guid Fusion = Guid.CreateVersion7();

    /// <summary>
    /// Four recipes and the terms they name. "Quick stir-fry" is 15 minutes, Thai-by-wok, vegan and free of milk;
    /// "Slow ragu" is 180 minutes, Italian, nothing suited and nothing confirmed; "Lemon pasta" is 20 minutes,
    /// Italian, vegetarian and free of milk; "Kheer" is 40 minutes, Indian, a dessert, and carries no tags at all.
    /// </summary>
    private static async Task<SearchHost> KitchenAsync()
    {
        var search = await SearchHost.CreateAsync();
        await search.DeliverAsync(Term(TaxonomyFacets.Cuisine, "italian", "Italian", Italian));
        await search.DeliverAsync(Term(TaxonomyFacets.Cuisine, "indian", "Indian", Indian));
        await search.DeliverAsync(Term(TaxonomyFacets.Course, "dessert", "Dessert", Dessert));
        await search.DeliverAsync(Term(TaxonomyFacets.Equipment, "wok", "Wok", Wok));
        await search.DeliverAsync(
            Term(TaxonomyFacets.Cuisine, "fusion", "Fusion", Fusion, state: TaxonomyTermStates.Retired));

        var (stirFryDiets, stirFryAllergens) = Tags(["vegan", "vegetarian"], ["milk"]);
        await search.DeliverAsync(Recipe(
            "Quick stir-fry",
            totalMinutes: 15,
            difficulty: "easy",
            terms: [Wok],
            dietTags: stirFryDiets,
            allergenTags: stirFryAllergens));

        var (raguDiets, raguAllergens) = Tags([], []);
        await search.DeliverAsync(Recipe(
            "Slow ragu",
            totalMinutes: 180,
            difficulty: "hard",
            terms: [Italian],
            dietTags: raguDiets,
            allergenTags: raguAllergens));

        var (pastaDiets, pastaAllergens) = Tags(["vegetarian"], ["milk"]);
        await search.DeliverAsync(Recipe(
            "Lemon pasta",
            totalMinutes: 20,
            difficulty: "easy",
            terms: [Italian],
            dietTags: pastaDiets,
            allergenTags: pastaAllergens));

        // No tags at all, as a producer that predates them sends: nothing known.
        await search.DeliverAsync(Recipe("Kheer", totalMinutes: 40, difficulty: "medium", terms: [Indian, Dessert]));
        await search.RunIndexingAsync();
        return search;
    }

    private static IReadOnlyList<string> Titles(RecipeSearchServiceModel page) =>
        [.. page.Results.Select(result => result.Title).Order(StringComparer.Ordinal)];

    private static SearchFacetValueServiceModel Value(RecipeSearchServiceModel page, string facet, string value) =>
        page.Facets.Single(candidate => candidate.Facet == facet).Values
            .Single(candidate => candidate.Value == value);

    [Fact]
    public async Task A_time_band_is_a_ceiling_and_a_recipe_with_no_time_is_in_none()
    {
        await using var search = await KitchenAsync();
        await search.DeliverAsync(Recipe("Sourdough", totalMinutes: null));
        await search.RunIndexingAsync();

        var under30 = await search.SearchAsync(null, time: "30");
        Assert.Equal(["Lemon pasta", "Quick stir-fry"], Titles(under30.Value!));

        var under15 = await search.SearchAsync(null, time: "15");
        Assert.Equal(["Quick stir-fry"], Titles(under15.Value!));

        // Its author gave no time, so it is neither quick nor slow: it is unknown, and no band claims it.
        var under60 = await search.SearchAsync(null, time: "60");
        Assert.DoesNotContain("Sourdough", Titles(under60.Value!));
    }

    [Fact]
    public async Task A_diet_answers_only_where_the_tag_in_effect_is_suitable()
    {
        await using var search = await KitchenAsync();

        var vegan = await search.SearchAsync(null, diet: ["vegan"]);
        Assert.Equal(["Quick stir-fry"], Titles(vegan.Value!));

        // "Slow ragu" is not confirmed for vegetarian and "Kheer" carries no tags: neither is "suitable".
        var vegetarian = await search.SearchAsync(null, diet: ["vegetarian"]);
        Assert.Equal(["Lemon pasta", "Quick stir-fry"], Titles(vegetarian.Value!));
    }

    [Fact]
    public async Task Several_diets_all_hold()
    {
        await using var search = await KitchenAsync();

        var both = await search.SearchAsync(null, diet: ["vegan", "vegetarian"]);
        Assert.Equal(["Quick stir-fry"], Titles(both.Value!));

        var impossible = await search.SearchAsync(null, diet: ["vegan", "gluten-free"]);
        Assert.Empty(impossible.Value!.Results);
    }

    [Fact]
    public async Task Leaving_out_an_allergen_leaves_out_a_recipe_that_is_not_confirmed_for_it()
    {
        await using var search = await KitchenAsync();

        // Only the two Recipes has said do not contain milk. "Slow ragu" is not confirmed, and "Kheer" has no tags:
        // neither is "free of" it, which is RP.1.9's rule and this prompt's restriction.
        var withoutMilk = await search.SearchAsync(null, without: ["milk"]);
        Assert.Equal(["Lemon pasta", "Quick stir-fry"], Titles(withoutMilk.Value!));

        // Nothing is confirmed free of wheat, so leaving it out leaves out everything rather than keeping the unknown.
        var withoutWheat = await search.SearchAsync(null, without: ["wheat"]);
        Assert.Empty(withoutWheat.Value!.Results);
    }

    [Fact]
    public async Task Several_allergens_are_all_left_out()
    {
        await using var search = await KitchenAsync();

        var both = await search.SearchAsync(null, without: ["milk", "wheat"]);
        Assert.Empty(both.Value!.Results);
    }

    [Fact]
    public async Task A_taxonomy_facet_filters_on_its_own_terms_only()
    {
        await using var search = await KitchenAsync();

        var italian = await search.SearchAsync(null, cuisine: "italian");
        Assert.Equal(["Lemon pasta", "Slow ragu"], Titles(italian.Value!));

        var dessert = await search.SearchAsync(null, course: "dessert");
        Assert.Equal(["Kheer"], Titles(dessert.Value!));

        var wok = await search.SearchAsync(null, equipment: "wok");
        Assert.Equal(["Quick stir-fry"], Titles(wok.Value!));

        // The three share one index field, so a cuisine's key must never answer a course's facet.
        var courseItalian = await search.SearchAsync(null, course: "italian");
        Assert.False(courseItalian.Succeeded);
        Assert.Contains("course", courseItalian.Error!.FieldErrors.Keys);
    }

    [Fact]
    public async Task A_difficulty_narrows_to_its_own()
    {
        await using var search = await KitchenAsync();

        var easy = await search.SearchAsync(null, difficulty: "easy");
        Assert.Equal(["Lemon pasta", "Quick stir-fry"], Titles(easy.Value!));

        var hard = await search.SearchAsync(null, difficulty: "hard");
        Assert.Equal(["Slow ragu"], Titles(hard.Value!));
    }

    [Fact]
    public async Task Facets_hold_together_and_with_the_words_and_the_ingredients()
    {
        await using var search = await KitchenAsync();

        var narrowed = await search.SearchAsync(null, time: "30", cuisine: "italian", difficulty: "easy");
        Assert.Equal(["Lemon pasta"], Titles(narrowed.Value!));

        var withWords = await search.SearchAsync("pasta", diet: ["vegetarian"]);
        Assert.Equal(["Lemon pasta"], Titles(withWords.Value!));
    }

    [Fact]
    public async Task Every_facet_answers_every_value_it_offers_with_its_count_and_a_zero_is_an_answer()
    {
        await using var search = await KitchenAsync();

        var page = (await search.SearchAsync(null)).Value!;
        Assert.Equal(SearchFacets.All, [.. page.Facets.Select(facet => facet.Facet)]);
        Assert.Equal("Leave out allergens", page.Facets.Single(facet => facet.Facet == SearchFacets.Without).Label);

        // Three of the four are within an hour: "Slow ragu" is 180 minutes and in no band at all.
        Assert.Equal(3, Value(page, SearchFacets.Time, "60").Count);
        Assert.Equal(1, Value(page, SearchFacets.Time, "15").Count);
        Assert.Equal(2, Value(page, SearchFacets.Diet, "vegetarian").Count);
        Assert.Equal(2, Value(page, SearchFacets.Without, "milk").Count);
        Assert.Equal(2, Value(page, SearchFacets.Cuisine, "italian").Count);
        Assert.Equal(1, Value(page, SearchFacets.Equipment, "wok").Count);
        Assert.Equal(2, Value(page, SearchFacets.Difficulty, "easy").Count);

        // 0 is a fact about this search, not a gap: the facet still offers the value and the page shows the figure.
        Assert.Equal(0, Value(page, SearchFacets.Diet, "low-carb").Count);
        Assert.Equal(0, Value(page, SearchFacets.Without, "sesame").Count);

        // A diet and an allergen may be stacked; a time band, a cuisine and a difficulty answer one question.
        Assert.True(page.Facets.Single(facet => facet.Facet == SearchFacets.Diet).Multiple);
        Assert.False(page.Facets.Single(facet => facet.Facet == SearchFacets.Time).Multiple);
    }

    [Fact]
    public async Task A_facets_counts_reflect_the_other_active_filters_and_not_its_own_choice()
    {
        await using var search = await KitchenAsync();

        var italian = (await search.SearchAsync(null, cuisine: "italian")).Value!;

        // Its own choice is set aside, so the other cuisines say what swapping to them would give, and the chosen
        // one keeps the figure it had rather than reading as the whole answer.
        Assert.Equal(2, Value(italian, SearchFacets.Cuisine, "italian").Count);
        Assert.Equal(1, Value(italian, SearchFacets.Cuisine, "indian").Count);
        Assert.True(Value(italian, SearchFacets.Cuisine, "italian").Selected);
        Assert.False(Value(italian, SearchFacets.Cuisine, "indian").Selected);

        // Every other facet is counted with the cuisine in force: one easy Italian recipe, one hard.
        Assert.Equal(1, Value(italian, SearchFacets.Difficulty, "easy").Count);
        Assert.Equal(1, Value(italian, SearchFacets.Difficulty, "hard").Count);
        Assert.Equal(0, Value(italian, SearchFacets.Difficulty, "medium").Count);

        // A facet with several values is counted the same way: vegetarian is still 2 while vegan is chosen, because
        // the diets' own choice is what is set aside.
        var vegan = (await search.SearchAsync(null, diet: ["vegan"])).Value!;
        Assert.Equal(1, Value(vegan, SearchFacets.Diet, "vegan").Count);
        Assert.Equal(2, Value(vegan, SearchFacets.Diet, "vegetarian").Count);

        // Every other facet is counted with the diet in force: the one vegan recipe names no cuisine, so no cuisine
        // would give anything, and the panel says so rather than offering a filter that leads nowhere.
        Assert.Equal(0, Value(vegan, SearchFacets.Cuisine, "italian").Count);
        Assert.Equal(1, Value(vegan, SearchFacets.Equipment, "wok").Count);
    }

    [Fact]
    public async Task A_retired_term_is_never_offered_and_never_asked_for()
    {
        await using var search = await KitchenAsync();

        var page = (await search.SearchAsync(null)).Value!;
        Assert.DoesNotContain(
            page.Facets.Single(facet => facet.Facet == SearchFacets.Cuisine).Values,
            value => value.Value == "fusion");

        var asked = await search.SearchAsync(null, cuisine: "fusion");
        Assert.False(asked.Succeeded);
        Assert.Equal(SearchErrorCodes.QueryInvalid, asked.Error!.Code);
    }

    [Fact]
    public async Task A_term_Catalog_has_not_named_is_offered_by_its_key()
    {
        await using var search = await KitchenAsync();
        var unnamed = Guid.CreateVersion7();
        await search.DeliverAsync(Term(TaxonomyFacets.Cuisine, "greek", null!, unnamed));
        await search.RunIndexingAsync();

        var page = (await search.SearchAsync(null)).Value!;
        var greek = Value(page, SearchFacets.Cuisine, "greek");
        Assert.Equal("greek", greek.Label);
    }

    [Fact]
    public async Task The_taxonomy_values_are_held_between_searches_and_taken_again_when_the_hold_is_spent()
    {
        await using var search = await KitchenAsync();

        // One search takes the reading the rest are answered from.
        Assert.True((await search.SearchAsync(null)).Succeeded);

        await search.DeliverAsync(Term(TaxonomyFacets.Cuisine, "greek", "Greek", Guid.CreateVersion7()));

        // Held: the term is in the copy, but this search is answered from the reading already taken (PC-199).
        var held = (await search.SearchAsync(null)).Value!;
        Assert.DoesNotContain(
            held.Facets.Single(facet => facet.Facet == SearchFacets.Cuisine).Values,
            value => value.Value == "greek");

        // Spent: the next search takes the reading again, and the panel catches up with the copy.
        search.Host.Clock.Advance(TaxonomyFacetValues.Life);
        var fresh = (await search.SearchAsync(null)).Value!;
        Assert.Contains(
            fresh.Facets.Single(facet => facet.Facet == SearchFacets.Cuisine).Values,
            value => value.Value == "greek");
    }

    [Fact]
    public async Task A_value_a_facet_does_not_offer_is_refused_rather_than_ignored()
    {
        await using var search = await KitchenAsync();

        foreach (var (facet, bad) in new[]
        {
            (SearchFacets.Time, "20"),
            (SearchFacets.Diet, "paleo"),
            (SearchFacets.Without, "lupin"),
            (SearchFacets.Difficulty, "expert"),
        })
        {
            var asked = await search.AskAsync(new RecipeSearchViewModel
            {
                Time = facet == SearchFacets.Time ? bad : null,
                Diet = facet == SearchFacets.Diet ? [bad] : null,
                Without = facet == SearchFacets.Without ? [bad] : null,
                Difficulty = facet == SearchFacets.Difficulty ? bad : null,
            });

            Assert.False(asked.Succeeded, facet);
            Assert.Equal(SearchErrorCodes.QueryInvalid, asked.Error!.Code);
            Assert.Contains(facet, asked.Error.FieldErrors.Keys);
        }
    }

    [Fact]
    public async Task One_value_at_a_time_for_a_facet_that_answers_one_question()
    {
        await using var search = await KitchenAsync();

        var two = await search.AskAsync(new RecipeSearchViewModel { Cuisine = "italian", Diet = ["vegan"] });
        Assert.True(two.Succeeded, two.Error?.Code);

        // The model binder reads "?cuisine=italian&cuisine=indian" as two values; a cuisine takes one.
        var both = await search.AskAsync(new RecipeSearchViewModel { Diet = [.. SearchDietFacet.Keys, "vegan"] });
        Assert.True(both.Succeeded, both.Error?.Code);
    }

    [Fact]
    public async Task A_blank_value_is_no_filter_and_the_same_value_twice_is_one()
    {
        await using var search = await KitchenAsync();

        // A form's empty select submits a blank: it narrows nothing rather than being refused.
        var blank = await search.AskAsync(new RecipeSearchViewModel { Cuisine = "", Diet = ["", " "] });
        Assert.True(blank.Succeeded, blank.Error?.Code);
        Assert.Equal(4, blank.Value!.Total);
        Assert.DoesNotContain(blank.Value.Facets.SelectMany(facet => facet.Values), value => value.Selected);

        var twice = await search.SearchAsync(null, diet: ["vegan", "vegan"]);
        Assert.True(twice.Succeeded, twice.Error?.Code);
        Assert.Equal(["Quick stir-fry"], Titles(twice.Value!));
    }

    [Fact]
    public async Task A_later_page_carries_no_facets_because_the_panel_is_already_drawn()
    {
        await using var search = await KitchenAsync();

        var first = (await search.SearchAsync(null, limit: 2)).Value!;
        Assert.NotEmpty(first.Facets);
        Assert.NotNull(first.NextCursor);

        var second = (await search.SearchAsync(null, limit: 2, cursor: first.NextCursor)).Value!;
        Assert.Empty(second.Facets);
    }
}
