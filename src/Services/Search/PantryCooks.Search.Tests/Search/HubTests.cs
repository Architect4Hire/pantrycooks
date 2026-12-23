using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Search.Domain.Managers.Hubs;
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
    public async Task Every_hub_carries_copy_of_its_own_and_a_cuisines_is_written_for_it()
    {
        await using var host = await TermsAsync();
        await host.DeliverAsync(Recipe("Lemon pasta", terms: [Italian]));

        var hub = (await host.HubAsync(HubKinds.Cuisines, "italian")).Value!;

        // The words written for Italian cooking, not a sentence composed from its own count.
        Assert.Equal(HubCopy.Written(TaxonomyFacets.Cuisine, "italian")!.Lede, hub.Lede);
        Assert.Equal(HubCopy.Written(TaxonomyFacets.Cuisine, "italian")!.Paragraphs, hub.Paragraphs);
        Assert.NotEmpty(hub.Paragraphs);
        Assert.DoesNotContain("Italian recipes", hub.Paragraphs[0]);
    }

    [Fact]
    public async Task A_term_nobody_has_written_copy_for_is_described_by_its_own_library()
    {
        await using var host = await TermsAsync();

        // A cuisine an editor adds after this prompt (RP.4.5): no written copy, and still not a bare list (PC-214).
        var nordic = Term(TaxonomyFacets.Cuisine, "nordic", "Nordic");
        await host.DeliverAsync(nordic);
        await host.DeliverAsync(Recipe("Rye bread", terms: [nordic.TermId], totalMinutes: 20, tested: true));

        var hub = (await host.HubAsync(HubKinds.Cuisines, "nordic")).Value!;

        Assert.Null(HubCopy.Written(TaxonomyFacets.Cuisine, "nordic"));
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

        // Its written copy is still true; what it is not is a page worth a crawler's time (PC-215).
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
    public void Every_starter_term_of_the_three_facets_has_written_copy()
    {
        // The composed words are the floor, never the norm (PC-214): a term Catalog ships with is written for.
        var written = HubCopy.Ids;

        Assert.Equal(61, written.Count);
        Assert.All(written, id => Assert.Contains('|', id));
        Assert.All(
            HubKinds.Facets,
            facet => Assert.Contains(written, id => id.StartsWith(facet + "|", StringComparison.Ordinal)));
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

    // ---- An editor's own landing copy, and a merged term's address (AD-04, RP.4.5) ---------------------------

    [Fact]
    public async Task An_editors_copy_wins_over_the_written_words_and_over_the_composed_ones()
    {
        await using var host = await TermsAsync();
        await host.DeliverAsync(Recipe("Lemon pasta", terms: [Italian], totalMinutes: 20));

        var before = (await host.HubAsync(HubKinds.Cuisines, "italian")).Value!;
        Assert.Equal(HubCopy.Written(TaxonomyFacets.Cuisine, "italian")!.Lede, before.Lede);

        await host.DeliverAsync(Term(
            TaxonomyFacets.Cuisine,
            "italian",
            "Italian",
            Italian,
            version: 2,
            lede: "The cooking of twenty regions that argue with each other.",
            paragraphs: ["Butter and rice in the north, tomato and olive oil in the south."]));

        // The copy comes with the hub's figures, so it carries their lag (PC-212): the reading in hand is served
        // until it is older than `CountsLife`, and an editor's new words appear on the page with the next one.
        host.Host.Clock.Set(Noon.AddMinutes(6));

        var after = (await host.HubAsync(HubKinds.Cuisines, "italian")).Value!;
        Assert.Equal("The cooking of twenty regions that argue with each other.", after.Lede);
        Assert.Equal("Butter and rice in the north, tomato and olive oil in the south.", Assert.Single(after.Paragraphs));
    }

    [Fact]
    public async Task A_term_nobody_has_written_copy_for_still_reads_its_own_words()
    {
        await using var host = await TermsAsync();
        await host.DeliverAsync(Term(TaxonomyFacets.Cuisine, "brandenburgian", "Brandenburgian"));

        var hub = (await host.HubAsync(HubKinds.Cuisines, "brandenburgian")).Value!;

        Assert.False(string.IsNullOrWhiteSpace(hub.Lede));
        Assert.NotEmpty(hub.Paragraphs);
    }

    [Fact]
    public async Task Writing_landing_copy_does_not_write_a_library_to_the_index_again()
    {
        await using var host = await TermsAsync();
        await host.DeliverAsync(Recipe("Lemon pasta", terms: [Italian]));
        await host.RunIndexingAsync();
        var before = (await host.CommandsAsync()).Count;

        // The copy is in no document: the hub reads it from Search's own row on its next request.
        await host.DeliverAsync(Term(
            TaxonomyFacets.Cuisine, "italian", "Italian", Italian, version: 2, lede: "Pasta, risotto and slow ragus.", paragraphs: ["Bought well."]));
        Assert.Equal(before, (await host.CommandsAsync()).Count);

        // A rename does write them again, because the index holds the term's words.
        await host.DeliverAsync(Term(TaxonomyFacets.Cuisine, "italian", "Italian food", Italian, version: 3));
        Assert.True((await host.CommandsAsync()).Count > before);
    }

    [Fact]
    public async Task A_merged_terms_address_answers_the_survivors_hub_and_says_what_it_was_asked_by()
    {
        await using var host = await TermsAsync();
        var italiano = Guid.CreateVersion7();
        await host.DeliverAsync(Term(TaxonomyFacets.Cuisine, "italiano", "Italiano", italiano));
        await host.DeliverAsync(Recipe("Lemon pasta", terms: [Italian]));

        await host.DeliverAsync(Term(
            TaxonomyFacets.Cuisine, "italiano", "Italiano", italiano, version: 2, state: TaxonomyTermStates.Merged, mergedIntoId: Italian));

        var redirected = (await host.HubAsync(HubKinds.Cuisines, "italiano")).Value!;

        Assert.Equal("italian", redirected.Key);
        Assert.Equal("italiano", redirected.RedirectedFromKey);
        Assert.Equal("Italian recipes", redirected.Heading);

        // The survivor's own address answers without a redirect: one address per hub.
        var direct = (await host.HubAsync(HubKinds.Cuisines, "italian")).Value!;
        Assert.Null(direct.RedirectedFromKey);

        // And a merged term is no longer in the directory a crawler and the sitemap read.
        var directory = (await host.HubsAsync()).Value!;
        Assert.Null(Hub(directory, HubKinds.Cuisines, "italiano"));
    }

    [Fact]
    public async Task A_merge_moves_every_recipe_in_the_copy_to_the_survivors_hub()
    {
        await using var host = await TermsAsync();
        var italiano = Guid.CreateVersion7();
        await host.DeliverAsync(Term(TaxonomyFacets.Cuisine, "italiano", "Italiano", italiano));

        var both = Recipe("Lemon pasta", terms: [Italian, italiano]);
        var only = Recipe("Slow ragu", terms: [italiano]);
        await host.DeliverAsync(both);
        await host.DeliverAsync(only);

        Assert.Single((await host.HubAsync(HubKinds.Cuisines, "italian")).Value!.Recipes);

        await host.DeliverAsync(Term(
            TaxonomyFacets.Cuisine, "italiano", "Italiano", italiano, version: 2, state: TaxonomyTermStates.Merged, mergedIntoId: Italian));

        // Both recipes are the survivor's now, and the one that carried both is there once.
        var hub = (await host.HubAsync(HubKinds.Cuisines, "italian")).Value!;
        Assert.Equal(2, hub.Facts.Recipes);
        Assert.Equal(2, hub.Recipes.Count);
        Assert.Equal(
            new[] { both.RecipeId, only.RecipeId }.Order(),
            hub.Recipes.Select(card => card.Id).Order());

        // And a search by the survivor's key finds them, because the copy's terms are what a document is written from.
        await host.RunIndexingAsync();
        var searched = await host.SearchAsync(null, cuisine: "italian");
        Assert.Equal(2, searched.Value!.Total);
    }

    [Fact]
    public async Task A_publication_still_naming_a_merged_term_is_stored_as_the_survivors()
    {
        await using var host = await TermsAsync();
        var italiano = Guid.CreateVersion7();
        await host.DeliverAsync(Term(TaxonomyFacets.Cuisine, "italiano", "Italiano", italiano));
        await host.DeliverAsync(Term(
            TaxonomyFacets.Cuisine, "italiano", "Italiano", italiano, version: 2, state: TaxonomyTermStates.Merged, mergedIntoId: Italian));

        // Recipes wrote this publication before it applied the merge: the two services apply it independently, so the
        // order of the two arrivals must not put the merged term back into the copy.
        await host.DeliverAsync(Recipe("Lemon pasta", terms: [italiano]));

        Assert.Single((await host.HubAsync(HubKinds.Cuisines, "italian")).Value!.Recipes);
        Assert.Equal("italian", (await host.HubAsync(HubKinds.Cuisines, "italiano")).Value!.Key);
    }

    [Fact]
    public async Task A_retired_terms_address_stays_a_404_because_retiring_is_not_a_move()
    {
        await using var host = await TermsAsync();

        var retired = await host.HubAsync(HubKinds.Cuisines, "fusion");

        Assert.False(retired.Succeeded);
        Assert.Equal(SearchErrorCodes.HubNotFound, retired.Error!.Code);
    }

    [Fact]
    public async Task A_term_merged_into_a_term_that_was_then_retired_answers_no_hub()
    {
        await using var host = await TermsAsync();
        var italiano = Guid.CreateVersion7();
        await host.DeliverAsync(Term(TaxonomyFacets.Cuisine, "italiano", "Italiano", italiano));
        await host.DeliverAsync(Term(
            TaxonomyFacets.Cuisine, "italiano", "Italiano", italiano, version: 2, state: TaxonomyTermStates.Merged, mergedIntoId: Italian));
        await host.DeliverAsync(Term(TaxonomyFacets.Cuisine, "italian", "Italian", Italian, version: 3, state: TaxonomyTermStates.Retired));

        var redirected = await host.HubAsync(HubKinds.Cuisines, "italiano");

        Assert.False(redirected.Succeeded);
        Assert.Equal(SearchErrorCodes.HubNotFound, redirected.Error!.Code);
    }

    [Fact]
    public async Task A_chain_of_merges_is_followed_to_the_term_that_answers_for_them_all()
    {
        await using var host = await TermsAsync();
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        await host.DeliverAsync(Term(TaxonomyFacets.Cuisine, "italiano", "Italiano", first));
        await host.DeliverAsync(Term(TaxonomyFacets.Cuisine, "italienne", "Italienne", second));
        await host.DeliverAsync(Recipe("Lemon pasta", terms: [Italian]));

        // An editor tidied up twice: italienne into italiano, then italiano into italian.
        await host.DeliverAsync(Term(
            TaxonomyFacets.Cuisine, "italienne", "Italienne", second, version: 2, state: TaxonomyTermStates.Merged, mergedIntoId: first));
        await host.DeliverAsync(Term(
            TaxonomyFacets.Cuisine, "italiano", "Italiano", first, version: 2, state: TaxonomyTermStates.Merged, mergedIntoId: Italian));

        var hub = (await host.HubAsync(HubKinds.Cuisines, "italienne")).Value!;

        Assert.Equal("italian", hub.Key);
        Assert.Equal("italienne", hub.RedirectedFromKey);
    }

    [Fact]
    public async Task A_term_merged_into_nothing_or_into_itself_is_dead_lettered()
    {
        await using var host = await TermsAsync();
        var italiano = Guid.CreateVersion7();

        var nowhere = await host.DeliverAsync(
            Term(TaxonomyFacets.Cuisine, "italiano", "Italiano", italiano, state: TaxonomyTermStates.Merged));
        Assert.Equal(DeliveryKind.DeadLettered, nowhere.Kind);

        var itself = await host.DeliverAsync(Term(
            TaxonomyFacets.Cuisine, "italiano", "Italiano", italiano, state: TaxonomyTermStates.Merged, mergedIntoId: italiano));
        Assert.Equal(DeliveryKind.DeadLettered, itself.Kind);
    }
}
