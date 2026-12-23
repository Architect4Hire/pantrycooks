using PantryCooks.Catalog.Contracts;
using PantryCooks.Search.Domain.Managers.Hubs;
using PantryCooks.Search.Domain.Managers.Projection;
using PantryCooks.Search.Domain.Managers.Querying;
using PantryCooks.Search.Tests.Support;
using static PantryCooks.Search.Tests.Support.TestMessages;

namespace PantryCooks.Search.Tests.Search;

/// <summary>
/// The category hubs (RP.1.18, BR-02): a page per cuisine, main ingredient and occasion, each with its own copy, its
/// own figures and the first page of its recipes, out of Search's own copy and never the engine.
/// </summary>
public class HubTests
{
    private static readonly Guid Italian = Guid.CreateVersion7();
    private static readonly Guid Indian = Guid.CreateVersion7();
    private static readonly Guid Chicken = Guid.CreateVersion7();
    private static readonly Guid Weeknight = Guid.CreateVersion7();
    private static readonly Guid Dessert = Guid.CreateVersion7();
    private static readonly Guid Fusion = Guid.CreateVersion7();

    private static readonly DateTimeOffset Noon = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Catalog's terms as Search holds them: two cuisines, a main ingredient, an occasion, a course that is no hub's
    /// facet, and a retired cuisine.
    /// </summary>
    private static async Task<SearchHost> TermsAsync()
    {
        var host = await SearchHost.CreateAsync();
        host.Host.Clock.Set(Noon);
        await host.DeliverAsync(Term(TaxonomyFacets.Cuisine, "italian", "Italian", Italian));
        await host.DeliverAsync(Term(TaxonomyFacets.Cuisine, "indian", "Indian", Indian));
        await host.DeliverAsync(Term(TaxonomyFacets.MainIngredient, "chicken", "Chicken", Chicken));
        await host.DeliverAsync(Term(TaxonomyFacets.Occasion, "weeknight", "Weeknight", Weeknight));
        await host.DeliverAsync(Term(TaxonomyFacets.Course, "dessert", "Dessert", Dessert));
        await host.DeliverAsync(
            Term(TaxonomyFacets.Cuisine, "fusion", "Fusion", Fusion, state: TaxonomyTermStates.Retired));
        return host;
    }

    private static HubSummaryServiceModel? Hub(HubDirectoryServiceModel directory, string kind, string key) =>
        directory.Groups.Single(group => group.Kind == kind).Hubs.SingleOrDefault(hub => hub.Key == key);

    [Fact]
    public async Task Every_kind_of_hub_is_listed_with_its_terms_and_none_of_another_facets()
    {
        await using var host = await TermsAsync();

        var directory = (await host.HubsAsync()).Value!;

        Assert.Equal(HubKinds.All, [.. directory.Groups.Select(group => group.Kind)]);
        Assert.Equal(["By cuisine", "By main ingredient", "By occasion"], [.. directory.Groups.Select(group => group.Heading)]);

        // Indian before Italian: a directory is read by its words. The course term is no hub's, and the retired
        // cuisine is offered nowhere a visitor can see (PC-132).
        Assert.Equal(["indian", "italian"], [.. directory.Groups[0].Hubs.Select(hub => hub.Key)]);
        Assert.Equal(["chicken"], [.. directory.Groups[1].Hubs.Select(hub => hub.Key)]);
        Assert.Equal(["weeknight"], [.. directory.Groups[2].Hubs.Select(hub => hub.Key)]);
        Assert.Null(Hub(directory, HubKinds.Cuisines, "fusion"));
        Assert.DoesNotContain("dessert", directory.Groups.SelectMany(group => group.Hubs).Select(hub => hub.Key));
    }

    [Fact]
    public async Task A_hub_answers_its_recipes_most_read_first_and_the_search_that_means_the_same_thing()
    {
        await using var host = await TermsAsync();

        var quiet = Recipe("Lemon pasta", terms: [Italian], totalMinutes: 20);
        var popular = Recipe("Slow ragu", terms: [Italian], totalMinutes: 180);
        var other = Recipe("Kheer", terms: [Indian]);
        await host.DeliverAsync(quiet);
        await host.DeliverAsync(popular);
        await host.DeliverAsync(other);
        await host.DeliverAsync(Views([(popular.RecipeId, 40), (quiet.RecipeId, 2)], Noon));

        var hub = (await host.HubAsync(HubKinds.Cuisines, "italian")).Value!;

        Assert.Equal("Italian", hub.Name);
        Assert.Equal("Italian recipes", hub.Heading);
        Assert.Equal("cuisine=italian", hub.SearchQuery);
        Assert.Equal([popular.RecipeId, quiet.RecipeId], hub.Recipes.Select(recipe => recipe.Id));
        Assert.DoesNotContain(other.RecipeId, hub.Recipes.Select(recipe => recipe.Id));
        Assert.True(hub.Indexable);

        // The page shows both, so there is nothing further behind the search: the server says so, and the page
        // offers a way to narrow rather than a way to see more.
        Assert.Equal(0, hub.MoreInSearch);

        // The card is the one a search answers with, built by the same code (RP.1.17's rule, RP.1.18's page).
        Assert.Equal("Slow ragu", hub.Recipes[0].Title);
        Assert.Equal("PantryCooks editors", hub.Recipes[0].Byline);
        Assert.Equal(180, hub.Recipes[0].TotalMinutes);
    }

    [Fact]
    public async Task A_hubs_figures_are_its_recipes_its_tested_ones_and_its_quick_ones()
    {
        await using var host = await TermsAsync();

        await host.DeliverAsync(Recipe("Quick roast chicken", terms: [Chicken], totalMinutes: 25, tested: true));
        await host.DeliverAsync(Recipe("Chicken curry", terms: [Chicken], totalMinutes: 90));
        await host.DeliverAsync(Recipe("Chicken stock", terms: [Chicken], totalMinutes: null));

        var hub = (await host.HubAsync(HubKinds.Ingredients, "chicken")).Value!;

        Assert.Equal(3, hub.Facts.Recipes);
        Assert.Equal(1, hub.Facts.Tested);

        // One recipe is within the threshold; the one whose author entered no times is neither quick nor slow
        // (PC-122), so it is in neither figure.
        Assert.Equal(1, hub.Facts.Quick);
        Assert.Equal(30, hub.Facts.QuickMinutes);
    }

    [Fact]
    public async Task A_hub_reads_as_its_editors_wrote_it_and_a_rewrite_shows_at_once()
    {
        await using var host = await TermsAsync();
        await host.DeliverAsync(Recipe("Lemon pasta", terms: [Italian]));
        await host.RunIndexingAsync();
        var composed = (await host.HubAsync(HubKinds.Cuisines, "italian")).Value!;
        var queued = (await host.Host.OutboxAsync()).Count;

        await host.DeliverAsync(Written(Italian, "italian", "Italian", 2, "Pasta, mostly.", "It starts with good oil.", "It ends with cheese."));
        var hub = (await host.HubAsync(HubKinds.Cuisines, "italian")).Value!;

        // Catalog's words (RP.4.5, PC-389), not a sentence composed from its own count — with no wait for the held
        // figures beside them, and no document written again for words no document holds.
        Assert.NotEqual(composed.Lede, hub.Lede);
        Assert.Equal("Pasta, mostly.", hub.Lede);
        Assert.Equal(["It starts with good oil.", "It ends with cheese."], hub.Paragraphs);
        Assert.Equal(queued, (await host.Host.OutboxAsync()).Count);

        // An older message arriving late does not bring the old words back; an editor clearing them does.
        await host.DeliverAsync(Term(TaxonomyFacets.Cuisine, "italian", "Italian", Italian));
        Assert.Equal("Pasta, mostly.", (await host.HubAsync(HubKinds.Cuisines, "italian")).Value!.Lede);
        await host.DeliverAsync(Term(TaxonomyFacets.Cuisine, "italian", "Italian", Italian, version: 3));
        Assert.Equal(composed.Lede, (await host.HubAsync(HubKinds.Cuisines, "italian")).Value!.Lede);
    }

    [Fact]
    public async Task Words_that_are_not_whole_or_not_in_the_hubs_language_are_no_words()
    {
        await using var host = await TermsAsync();
        await host.DeliverAsync(Recipe("Lemon pasta", terms: [Italian]));
        var composed = (await host.HubAsync(HubKinds.Cuisines, "italian")).Value!.Lede;

        TaxonomyTermLandingV1[] unusable =
        [
            new(TaxonomyLocales.Default, " ", ["A paragraph."]),
            new(TaxonomyLocales.Default, "A sentence.", []),
            new(TaxonomyLocales.Default, new string('x', 501), ["A paragraph."]),
            new("it-IT", "Una frase.", ["Un paragrafo."]),
        ];

        for (var at = 0; at < unusable.Length; at++)
        {
            await host.DeliverAsync(Term(TaxonomyFacets.Cuisine, "italian", "Italian", Italian, version: 2 + at) with { Landing = [unusable[at]] });
            Assert.Equal(composed, (await host.HubAsync(HubKinds.Cuisines, "italian")).Value!.Lede);
        }
    }

    // ---- Terms merged away (AD-04, RP.4.5) ---------------------------------------------------------------------------

    [Fact]
    public async Task A_merged_terms_hub_answers_with_the_one_that_stands_for_it_and_says_which_key_was_asked_for()
    {
        await using var host = await TermsAsync();
        var sicilian = Term(TaxonomyFacets.Cuisine, "sicilian", "Sicilian");
        await host.DeliverAsync(sicilian);
        await host.DeliverAsync(Recipe("Caponata", terms: [sicilian.TermId]));
        await host.DeliverAsync(Recipe("Lemon pasta", terms: [Italian]));

        // Read once first, so the figures are held: the redirect must not wait for them.
        Assert.Null((await host.HubAsync(HubKinds.Cuisines, "sicilian")).Value!.RedirectedFromKey);

        await host.DeliverAsync(Merged(sicilian, Italian));

        var old = (await host.HubAsync(HubKinds.Cuisines, "sicilian")).Value!;
        Assert.Equal(("italian", "sicilian", "Italian recipes"), (old.Key, old.RedirectedFromKey, old.Heading));
        Assert.Equal("cuisine=italian", old.SearchQuery);
        Assert.Null((await host.HubAsync(HubKinds.Cuisines, "italian")).Value!.RedirectedFromKey);

        // It is a key of its own kind only, and it is listed nowhere once the held figures are taken again.
        Assert.False((await host.HubAsync(HubKinds.Occasions, "sicilian")).Succeeded);
        host.Host.Clock.Advance(TimeSpan.FromMinutes(6));
        Assert.Null(Hub((await host.HubsAsync()).Value!, HubKinds.Cuisines, "sicilian"));
    }

    [Fact]
    public async Task A_merged_terms_hub_is_not_found_when_what_it_stands_for_is_not_offered_or_has_not_arrived()
    {
        await using var host = await TermsAsync();
        var sicilian = Term(TaxonomyFacets.Cuisine, "sicilian", "Sicilian");
        await host.DeliverAsync(sicilian);

        // The merge's event has arrived and the survivor's own has not.
        var southern = Term(TaxonomyFacets.Cuisine, "southern-italian", "Southern Italian");
        await host.DeliverAsync(Merged(sicilian, southern.TermId));
        Assert.False((await host.HubAsync(HubKinds.Cuisines, "sicilian")).Succeeded);

        await host.DeliverAsync(southern);
        Assert.Equal("southern-italian", (await host.HubAsync(HubKinds.Cuisines, "sicilian")).Value!.Key);

        await host.DeliverAsync(southern with { Version = 2, State = TaxonomyTermStates.Retired });
        Assert.False((await host.HubAsync(HubKinds.Cuisines, "sicilian")).Succeeded);
        Assert.False((await host.HubAsync(HubKinds.Cuisines, "southern-italian")).Succeeded);
    }

    [Fact]
    public async Task Two_merges_in_flight_already_lead_to_the_last_survivor()
    {
        await using var host = await TermsAsync();
        var sicilian = Term(TaxonomyFacets.Cuisine, "sicilian", "Sicilian");
        var southern = Term(TaxonomyFacets.Cuisine, "southern-italian", "Southern Italian");
        await host.DeliverAsync(sicilian);
        await host.DeliverAsync(southern);

        // Sicilian into Southern Italian, then that into Italian — with the second event about Sicilian still to come.
        await host.DeliverAsync(Merged(sicilian, southern.TermId));
        await host.DeliverAsync(Merged(southern, Italian));
        await host.DeliverAsync(Recipe("Lemon pasta", terms: [Italian]));
        await host.RunIndexingAsync();

        var hub = (await host.HubAsync(HubKinds.Cuisines, "sicilian")).Value!;
        Assert.Equal(("italian", "sicilian"), (hub.Key, hub.RedirectedFromKey));
        Assert.Equal(["Lemon pasta"], (await host.SearchAsync(null, cuisine: "sicilian")).Value!.Results.Select(result => result.Title));
    }

    [Fact]
    public void A_merged_term_that_names_no_survivor_cannot_be_copied()
    {
        static string? Problem(Guid? into) => TermUpdate.From(
            Guid.CreateVersion7(), TaxonomyFacets.Cuisine, "sicilian", TaxonomyTermStates.Merged, 2, [], into, null).Problem();

        Assert.Null(Problem(Guid.CreateVersion7()));
        Assert.NotNull(Problem(null));
        Assert.NotNull(Problem(Guid.Empty));
    }

    [Fact]
    public async Task A_new_terms_hub_answers_before_the_held_figures_know_of_it()
    {
        await using var host = await TermsAsync();
        await host.HubsAsync();

        await host.DeliverAsync(Term(TaxonomyFacets.Cuisine, "nordic", "Nordic"));

        var hub = (await host.HubAsync(HubKinds.Cuisines, "nordic")).Value!;
        Assert.Equal((0, false), (hub.Facts.Recipes, hub.Indexable));
    }

    [Fact]
    public async Task A_search_that_names_a_merged_term_is_narrowed_by_the_one_that_stands_for_it()
    {
        await using var host = await TermsAsync();
        var sicilian = Term(TaxonomyFacets.Cuisine, "sicilian", "Sicilian");
        await host.DeliverAsync(sicilian);
        await host.DeliverAsync(Merged(sicilian, Italian));
        await host.DeliverAsync(Recipe("Lemon pasta", terms: [Italian]));
        await host.RunIndexingAsync();

        var answer = await host.SearchAsync(null, cuisine: "sicilian");

        Assert.True(answer.Succeeded, answer.Error?.Code);
        Assert.Equal(["Lemon pasta"], answer.Value!.Results.Select(result => result.Title));

        // The panel shows the value the search used, and never offers the old one.
        var cuisines = answer.Value.Facets.Single(facet => facet.Facet == SearchFacets.Cuisine).Values;
        Assert.Equal("italian", Assert.Single(cuisines, value => value.Selected).Value);
        Assert.DoesNotContain(cuisines, value => value.Value == "sicilian");
    }

    [Fact]
    public void The_hubs_are_built_from_the_facets_catalog_takes_copy_for() =>
        Assert.Equal(TaxonomyFacets.WithHubs.Order(StringComparer.Ordinal), HubKinds.Facets.Order(StringComparer.Ordinal));

    private static TaxonomyTermChangedV1 Written(Guid id, string key, string name, int version, string lede, params string[] paragraphs) =>
        Term(TaxonomyFacets.Cuisine, key, name, id, version) with { Landing = [new(TaxonomyLocales.Default, lede, paragraphs)] };

    private static TaxonomyTermChangedV1 Merged(TaxonomyTermChangedV1 term, Guid survivor) =>
        term with { State = TaxonomyTermStates.Merged, Version = term.Version + 1, MergedIntoId = survivor };

    [Fact]
    public async Task A_term_nobody_has_written_copy_for_is_described_by_its_own_library()
    {
        await using var host = await TermsAsync();

        // A cuisine an editor has added and not written for (RP.4.5): still not a bare list (PC-214).
        var nordic = Term(TaxonomyFacets.Cuisine, "nordic", "Nordic");
        await host.DeliverAsync(nordic);
        await host.DeliverAsync(Recipe("Rye bread", terms: [nordic.TermId], totalMinutes: 20, tested: true));

        var hub = (await host.HubAsync(HubKinds.Cuisines, "nordic")).Value!;

        Assert.Equal("1 recipe tagged Nordic, the most-read first.", hub.Lede);
        Assert.Contains("1 published recipe", hub.Paragraphs[0]);
        Assert.Contains("carries the cuisine Nordic", hub.Paragraphs[0]);
        Assert.Contains("test kitchen", hub.Paragraphs[0]);
        Assert.Contains("30 minutes or less", hub.Paragraphs[0]);
    }

    [Fact]
    public async Task A_hub_says_how_many_of_its_recipes_are_only_in_the_search()
    {
        await using var host = await TermsAsync();
        for (var at = 0; at < HubKinds.PageSize + 3; at++)
        {
            await host.DeliverAsync(Recipe($"Pasta {at}", terms: [Italian]));
        }

        var hub = (await host.HubAsync(HubKinds.Cuisines, "italian")).Value!;

        Assert.Equal(HubKinds.PageSize, hub.Recipes.Count);
        Assert.Equal(HubKinds.PageSize + 3, hub.Facts.Recipes);
        Assert.Equal(3, hub.MoreInSearch);
    }

    [Fact]
    public async Task A_hub_with_no_recipes_yet_says_so_and_asks_not_to_be_indexed()
    {
        await using var host = await TermsAsync();

        var hub = (await host.HubAsync(HubKinds.Occasions, "weeknight")).Value!;

        Assert.Empty(hub.Recipes);
        Assert.Equal(0, hub.Facts.Recipes);
        Assert.Equal(0, hub.MoreInSearch);

        // It still says what it is; what it is not is a page worth a crawler's time (PC-215).
        Assert.NotEmpty(hub.Paragraphs);
        Assert.False(hub.Indexable);
        Assert.Empty(hub.Siblings);
    }

    [Fact]
    public async Task A_hub_links_the_other_hubs_of_its_kind_biggest_first_and_never_an_empty_one()
    {
        await using var host = await TermsAsync();
        var nordic = Term(TaxonomyFacets.Cuisine, "nordic", "Nordic");
        await host.DeliverAsync(nordic);

        await host.DeliverAsync(Recipe("Kheer", terms: [Indian]));
        await host.DeliverAsync(Recipe("Dal", terms: [Indian]));
        await host.DeliverAsync(Recipe("Rye bread", terms: [nordic.TermId]));
        await host.DeliverAsync(Recipe("Lemon pasta", terms: [Italian]));

        var hub = (await host.HubAsync(HubKinds.Cuisines, "italian")).Value!;

        Assert.Equal(["indian", "nordic"], [.. hub.Siblings.Select(sibling => sibling.Key)]);
        Assert.Equal(2, hub.Siblings[0].RecipeCount);
        Assert.Equal("Indian recipes", hub.Siblings[0].Heading);

        // Never itself, and never a hub we have asked crawlers to leave.
        Assert.DoesNotContain("italian", hub.Siblings.Select(sibling => sibling.Key));
        Assert.DoesNotContain("weeknight", hub.Siblings.Select(sibling => sibling.Key));
    }

    [Theory]
    [InlineData("cuisines", "klingon")]
    [InlineData("cuisines", "fusion")]
    [InlineData("cuisines", "Italian")]
    [InlineData("courses", "dessert")]
    [InlineData("recipes", "italian")]
    [InlineData("cuisines", "")]
    public async Task There_is_no_such_hub(string kind, string key)
    {
        await using var host = await TermsAsync();
        await host.DeliverAsync(Recipe("Lemon pasta", terms: [Italian]));

        var answer = await host.HubAsync(kind, key);

        // A kind that is not one of the three, a term Catalog does not hold, a retired one, a course (no hub's
        // facet), and a capitalised key, which the SSR host sends to the one address with a 301 (PC-173).
        Assert.False(answer.Succeeded);
        Assert.Equal(SearchErrorCodes.HubNotFound, answer.Error!.Code);
    }

    [Fact]
    public async Task A_hub_answers_when_the_engine_does_not()
    {
        await using var host = await TermsAsync();
        await host.DeliverAsync(Recipe("Lemon pasta", terms: [Italian]));

        // Every figure and every card is a read of Search's own copy (PC-210): the engine is never asked, so a hub
        // draws through an index outage, which is what a crawled page needs.
        host.Index.Unavailable = true;

        var hub = await host.HubAsync(HubKinds.Cuisines, "italian");
        var directory = await host.HubsAsync();
        var search = await host.SearchAsync("pasta");

        Assert.True(hub.Succeeded);
        Assert.Single(hub.Value!.Recipes);
        Assert.True(directory.Succeeded);
        Assert.False(search.Succeeded);
    }

    [Fact]
    public async Task A_hubs_figures_are_held_for_a_moment_and_then_taken_again()
    {
        await using var host = await TermsAsync();
        await host.DeliverAsync(Recipe("Lemon pasta", terms: [Italian]));

        Assert.Equal(1, (await host.HubAsync(HubKinds.Cuisines, "italian")).Value!.Facts.Recipes);

        // Counting every hub is one grouped read over the whole library, held between requests so a crawler walking
        // sixty hubs does not ask for it sixty times (PC-212). What that costs is a count that lags: here, a
        // sibling's in the directory.
        await host.DeliverAsync(Recipe("Slow ragu", terms: [Italian]));
        var directory = (await host.HubsAsync()).Value!;
        Assert.Equal(1, Hub(directory, HubKinds.Cuisines, "italian")!.RecipeCount);

        // The hub's own page does not wait for it: its cards are read on every request, and where the held count and
        // the cards disagree the cards win, so the page never says "no recipes" over a card of one (the review).
        var hub = (await host.HubAsync(HubKinds.Cuisines, "italian")).Value!;
        Assert.Equal(2, hub.Recipes.Count);
        Assert.Equal(2, hub.Facts.Recipes);
        Assert.Equal(0, hub.MoreInSearch);

        host.Host.Clock.Advance(TimeSpan.FromMinutes(6));
        var fresh = (await host.HubsAsync()).Value!;

        Assert.Equal(2, Hub(fresh, HubKinds.Cuisines, "italian")!.RecipeCount);
    }

    [Fact]
    public async Task A_hub_is_listed_with_when_its_recipes_last_changed()
    {
        await using var host = await TermsAsync();
        var changed = new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);
        await host.DeliverAsync(Recipe("Lemon pasta", terms: [Italian], publishedAt: changed));

        var directory = (await host.HubsAsync()).Value!;

        // What a sitemap entry's lastmod is: a crawler reads a hub again when its recipes have moved on.
        Assert.Equal(changed, Hub(directory, HubKinds.Cuisines, "italian")!.LastModified);
        Assert.Null(Hub(directory, HubKinds.Occasions, "weeknight")!.LastModified);
    }

    [Fact]
    public async Task A_main_ingredient_and_an_occasion_narrow_a_search_as_a_cuisine_does()
    {
        await using var host = await TermsAsync();
        await host.DeliverAsync(Recipe("Chicken curry", terms: [Chicken, Indian]));
        await host.DeliverAsync(Recipe("Weeknight pasta", terms: [Weeknight, Italian]));
        await host.RunIndexingAsync();

        // What a hub's "See all" link leads to (PC-211): the same route, two more facets.
        var chicken = await host.SearchAsync(null, mainIngredient: "chicken");
        var weeknight = await host.SearchAsync(null, occasion: "weeknight");
        var unknown = await host.SearchAsync(null, mainIngredient: "unicorn");

        Assert.Equal(["Chicken curry"], chicken.Value!.Results.Select(result => result.Title));
        Assert.Equal(["Weeknight pasta"], weeknight.Value!.Results.Select(result => result.Title));

        // A value the facet does not offer is refused, not quietly ignored (PC-200).
        Assert.False(unknown.Succeeded);
        Assert.Equal(SearchErrorCodes.QueryInvalid, unknown.Error!.Code);

        var facets = chicken.Value!.Facets.Select(facet => facet.Facet).ToList();
        Assert.Contains(SearchFacets.MainIngredient, facets);
        Assert.Contains(SearchFacets.Occasion, facets);
        Assert.Equal("Main ingredient", chicken.Value!.Facets.Single(facet => facet.Facet == SearchFacets.MainIngredient).Label);
    }
}
