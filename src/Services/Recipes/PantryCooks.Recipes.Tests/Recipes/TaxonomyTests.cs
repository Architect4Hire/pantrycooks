using System.Text;
using System.Text.Json;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// A recipe's taxonomy (RP.1.6, RC-06): the terms it is described by, checked against Recipes' projection of
/// Catalog's managed list — and that projection, kept by Catalog's event and by the backfill when the service starts
/// (PC-127..PC-132).
/// </summary>
public class TaxonomyTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    // ---- The recipe's terms ----------------------------------------------------------------------------------

    [Fact]
    public async Task A_recipe_keeps_a_term_of_every_facet_in_its_editors_order_and_both_reads_carry_them()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterTermsAsync();

        var created = await CreateAsync(recipes, "tagine", new RecipeTaxonomyViewModel(
            Cuisines: ["middle-eastern", "thai"],
            Courses: ["main-dish"],
            MealTypes: ["dinner"],
            Occasions: ["weeknight"],
            Seasons: ["winter", "fall"],
            MainIngredients: ["chicken"],
            Techniques: ["braising"],
            Equipment: ["dutch-oven"]));

        Assert.True(created.Succeeded, Describe(created));
        var taxonomy = created.Value!.Taxonomy;

        // The editor's order, not the alphabet's: the first cuisine named is the one the recipe is most.
        Assert.Equal(
            [new AdminRecipeTermServiceModel("middle-eastern", "Middle Eastern", false), new AdminRecipeTermServiceModel("thai", "Thai", false)],
            taxonomy.Cuisines);
        Assert.Equal(["winter", "fall"], taxonomy.Seasons.Select(term => term.Key));
        Assert.Equal("Dutch oven", Assert.Single(taxonomy.Equipment).Name);
        Assert.Equal("main-dish", Assert.Single(taxonomy.Courses).Key);
        Assert.Equal("dinner", Assert.Single(taxonomy.MealTypes).Key);
        Assert.Equal("weeknight", Assert.Single(taxonomy.Occasions).Key);
        Assert.Equal("chicken", Assert.Single(taxonomy.MainIngredients).Key);
        Assert.Equal("braising", Assert.Single(taxonomy.Techniques).Key);

        await PublishAsync(recipes, created.Value);
        var read = await recipes.Public(facade => facade.GetBySlugAsync("tagine", None));

        Assert.True(read.Succeeded, read.Error?.Code);
        Assert.Equal(
            [new RecipeTermServiceModel("middle-eastern", "Middle Eastern"), new RecipeTermServiceModel("thai", "Thai")],
            read.Value!.Taxonomy.Cuisines);
        Assert.Equal(["winter", "fall"], read.Value.Taxonomy.Seasons.Select(term => term.Key));
        Assert.Equal(new RecipeTermServiceModel("dutch-oven", "Dutch oven"), Assert.Single(read.Value.Taxonomy.Equipment));
    }

    [Fact]
    public async Task A_recipe_with_no_terms_answers_every_facet_as_an_empty_list()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await CreateAsync(recipes, "plain", taxonomy: null);

        Assert.True(created.Succeeded, Describe(created));
        AssertEmpty(created.Value!.Taxonomy);
        Assert.Empty(await recipes.RecipeTermRowsAsync(created.Value.Id));
    }

    [Fact]
    public async Task A_key_that_is_not_on_the_list_is_refused_under_its_own_path_and_nothing_is_written()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterTermsAsync();

        var created = await CreateAsync(recipes, "fusion", new RecipeTaxonomyViewModel(
            Cuisines: ["italian", "klingon"],
            Equipment: ["tagine-pot"]));

        AssertRefused(created, "taxonomy.cuisines[1]", "taxonomy.equipment[0]");
        Assert.Contains("'klingon' is not a cuisine", created.Error!.FieldErrors["taxonomy.cuisines[1]"][0], StringComparison.Ordinal);
        Assert.Contains("'tagine-pot' is not a piece of equipment", created.Error.FieldErrors["taxonomy.equipment[0]"][0], StringComparison.Ordinal);
        Assert.Equal(0, await recipes.RecipeCountAsync());
    }

    [Fact]
    public async Task A_key_of_one_facet_is_not_a_term_of_another()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterTermsAsync();

        // "dinner" is a meal type and "grill" a piece of equipment. Facets do not share a namespace, so neither is a
        // cuisine or a technique merely because the word exists somewhere on the list.
        var created = await CreateAsync(recipes, "mixed-up", new RecipeTaxonomyViewModel(
            Cuisines: ["dinner"], Techniques: ["grill"]));

        AssertRefused(created, "taxonomy.cuisines[0]", "taxonomy.techniques[0]");
    }

    [Fact]
    public async Task One_key_may_name_a_term_in_two_facets_and_each_facet_gets_its_own()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterTermsAsync();
        Assert.True(await recipes.ApplyTermAsync(TestTerms.Term(TaxonomyFacets.Course, "snack")));
        Assert.True(await recipes.ApplyTermAsync(TestTerms.Term(TaxonomyFacets.MealType, "snack")));

        var created = await CreateAsync(recipes, "trail-mix", new RecipeTaxonomyViewModel(Courses: ["snack"], MealTypes: ["snack"]));

        Assert.True(created.Succeeded, Describe(created));
        Assert.Equal("snack", Assert.Single(created.Value!.Taxonomy.Courses).Key);
        Assert.Equal("snack", Assert.Single(created.Value.Taxonomy.MealTypes).Key);
        Assert.Equal(2, (await recipes.RecipeTermRowsAsync(created.Value.Id)).Select(row => row.TermId).Distinct().Count());
    }

    [Theory]
    [InlineData("Italian")]
    [InlineData("italian food")]
    [InlineData("italian_")]
    [InlineData("-italian")]
    [InlineData("italian--food")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task A_key_that_is_not_one_is_refused_before_anything_is_looked_up(string? key)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterTermsAsync();

        var created = await CreateAsync(recipes, "malformed", new RecipeTaxonomyViewModel(Cuisines: [key]));

        AssertRefused(created, "taxonomy.cuisines[0]");
    }

    [Fact]
    public async Task A_key_longer_than_any_term_can_have_is_refused_and_not_repeated_back_whole()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var key = string.Join('-', Enumerable.Repeat("long", 20));

        var created = await CreateAsync(recipes, "long-key", new RecipeTaxonomyViewModel(Cuisines: [key]));

        AssertRefused(created, "taxonomy.cuisines[0]");
        Assert.DoesNotContain(key, created.Error!.FieldErrors["taxonomy.cuisines[0]"][0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_key_named_twice_in_one_facet_is_refused_at_its_second_place()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterTermsAsync();

        var created = await CreateAsync(recipes, "twice", new RecipeTaxonomyViewModel(Cuisines: ["italian", "thai", "italian"]));

        AssertRefused(created, "taxonomy.cuisines[2]");
    }

    [Fact]
    public async Task Ten_terms_of_a_facet_are_kept_and_eleven_are_refused_on_the_facet()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var keys = Enumerable.Range(1, RecipeTaxonomyLimits.MaxTermsPerFacet + 1).Select(index => $"cuisine-{index}").ToList();
        foreach (var key in keys)
        {
            Assert.True(await recipes.ApplyTermAsync(TestTerms.Term(TaxonomyFacets.Cuisine, key)));
        }

        var ten = await CreateAsync(recipes, "ten", new RecipeTaxonomyViewModel(Cuisines: [.. keys.Take(10)]));
        Assert.True(ten.Succeeded, Describe(ten));
        Assert.Equal(10, ten.Value!.Taxonomy.Cuisines.Count);

        var eleven = await CreateAsync(recipes, "eleven", new RecipeTaxonomyViewModel(Cuisines: [.. keys]));
        AssertRefused(eleven, "taxonomy.cuisines");
    }

    [Fact]
    public async Task Every_problem_with_the_terms_and_the_rest_of_the_recipe_is_answered_at_once()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterTermsAsync();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "Everything wrong",
                Times: new RecipeTimesViewModel(PrepMinutes: -1),
                Difficulty: "Easy",
                Taxonomy: new RecipeTaxonomyViewModel(Cuisines: ["klingon"], Seasons: ["Fall"])),
            None));

        AssertRefused(created, "times.prepMinutes", "difficulty", "taxonomy.cuisines[0]", "taxonomy.seasons[0]");
    }

    [Fact]
    public async Task A_term_whose_event_has_not_arrived_yet_is_refused_and_accepted_once_it_has()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var before = await CreateAsync(recipes, "early", new RecipeTaxonomyViewModel(Cuisines: ["korean"]));
        AssertRefused(before, "taxonomy.cuisines[0]");

        Assert.True(await recipes.ApplyTermAsync(TestTerms.Term(TaxonomyFacets.Cuisine, "korean")));

        var after = await CreateAsync(recipes, "early", new RecipeTaxonomyViewModel(Cuisines: ["korean"]));
        Assert.True(after.Succeeded, Describe(after));
    }

    // ---- Saving ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_save_replaces_the_terms_and_a_facet_or_the_whole_taxonomy_left_out_is_cleared()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterTermsAsync();

        var created = await CreateAsync(recipes, "stew", new RecipeTaxonomyViewModel(
            Cuisines: ["italian"], Seasons: ["winter"], Techniques: ["braising"]));
        Assert.True(created.Succeeded, Describe(created));

        // Seasons and techniques left out of the taxonomy: cleared, because a PUT replaces (PC-131).
        var narrowed = await SaveAsync(recipes, created.Value!, new RecipeTaxonomyViewModel(Cuisines: ["italian", "mexican"]));
        Assert.True(narrowed.Succeeded, Describe(narrowed));
        Assert.Equal(["italian", "mexican"], narrowed.Value!.Taxonomy.Cuisines.Select(term => term.Key));
        Assert.Empty(narrowed.Value.Taxonomy.Seasons);
        Assert.Empty(narrowed.Value.Taxonomy.Techniques);

        // The whole taxonomy left out: every term cleared.
        var cleared = await SaveAsync(recipes, narrowed.Value, taxonomy: null);
        Assert.True(cleared.Succeeded, Describe(cleared));
        AssertEmpty(cleared.Value!.Taxonomy);
        Assert.Empty(await recipes.RecipeTermRowsAsync(created.Value!.Id));
    }

    [Fact]
    public async Task A_reorder_keeps_each_terms_row_and_moves_its_place()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterTermsAsync();

        var created = await CreateAsync(recipes, "fusion", new RecipeTaxonomyViewModel(Cuisines: ["italian", "mexican", "thai"]));
        var before = await recipes.RecipeTermRowsAsync(created.Value!.Id);

        var reordered = await SaveAsync(recipes, created.Value, new RecipeTaxonomyViewModel(Cuisines: ["thai", "italian", "mexican"]));

        Assert.True(reordered.Succeeded, Describe(reordered));
        Assert.Equal(["thai", "italian", "mexican"], reordered.Value!.Taxonomy.Cuisines.Select(term => term.Key));

        var after = await recipes.RecipeTermRowsAsync(created.Value.Id);
        Assert.Equal(before.Select(row => row.TermId).Order(), after.Select(row => row.TermId).Order());
        Assert.Equal([1, 2, 3], after.Select(row => row.Position));
    }

    [Fact]
    public async Task A_save_that_sends_back_what_it_was_answered_with_changes_no_term()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterTermsAsync();

        var created = await CreateAsync(recipes, "roast", new RecipeTaxonomyViewModel(
            Cuisines: ["italian"], Courses: ["main-dish", "side-dish"], Techniques: ["grilling"]));
        var rows = await recipes.RecipeTermRowsAsync(created.Value!.Id);

        var saved = await recipes.RenameAsync(created.Value, "roast");

        Assert.True(saved.Succeeded, Describe(saved));
        Assert.Equal(
            JsonSerializer.Serialize(created.Value.Taxonomy),
            JsonSerializer.Serialize(saved.Value!.Taxonomy));
        Assert.Equal(rows, await recipes.RecipeTermRowsAsync(created.Value.Id));
    }

    [Fact]
    public async Task A_refused_save_and_a_stale_save_write_none_of_the_terms()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterTermsAsync();

        var created = await CreateAsync(recipes, "soup", new RecipeTaxonomyViewModel(Cuisines: ["italian"]));
        var rows = await recipes.RecipeTermRowsAsync(created.Value!.Id);

        var refused = await SaveAsync(recipes, created.Value, new RecipeTaxonomyViewModel(Cuisines: ["thai", "klingon"]));
        AssertRefused(refused, "taxonomy.cuisines[1]");

        var stale = await SaveAsync(recipes, created.Value, new RecipeTaxonomyViewModel(Cuisines: ["thai"]), version: created.Value.Version - 1);
        Assert.Equal(RecipeErrorCodes.Stale, stale.Error?.Code);

        Assert.Equal(rows, await recipes.RecipeTermRowsAsync(created.Value.Id));
    }

    // ---- Retired terms -------------------------------------------------------------------------------------

    [Fact]
    public async Task A_retired_term_cannot_be_added_to_a_recipe_that_does_not_have_it()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        Assert.True(await recipes.ApplyTermAsync(TestTerms.Term(TaxonomyFacets.Cuisine, "fusion", state: TaxonomyTermStates.Retired)));

        var created = await CreateAsync(recipes, "fusion-bowl", new RecipeTaxonomyViewModel(Cuisines: ["fusion"]));

        AssertRefused(created, "taxonomy.cuisines[0]");
        Assert.Contains("retired", created.Error!.FieldErrors["taxonomy.cuisines[0]"][0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_recipe_keeps_a_term_retired_after_it_was_given_its_editors_see_it_marked_and_visitors_do_not_see_it()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var fusion = TestTerms.Term(TaxonomyFacets.Cuisine, "fusion");
        Assert.True(await recipes.ApplyTermAsync(fusion));
        await recipes.StarterTermsAsync();

        var created = await CreateAsync(recipes, "bowl", new RecipeTaxonomyViewModel(Cuisines: ["fusion", "thai"]));
        var published = await PublishAsync(recipes, created.Value!);

        // RP.4.5's editors retire it in Catalog; the event arrives.
        Assert.True(await recipes.ApplyTermAsync(fusion with { State = TaxonomyTermStates.Retired, Version = 2 }));

        var editors = await recipes.Editor(facade => facade.GetAsync(published.Id, None));
        Assert.Equal(
            [new AdminRecipeTermServiceModel("fusion", "Fusion", Retired: true), new AdminRecipeTermServiceModel("thai", "Thai", Retired: false)],
            editors.Value!.Taxonomy.Cuisines);

        var visitors = await recipes.Public(facade => facade.GetBySlugAsync("bowl", None));
        Assert.Equal([new RecipeTermServiceModel("thai", "Thai")], visitors.Value!.Taxonomy.Cuisines);

        // Sent back, it is kept: an editor changing the title does not lose it.
        var kept = await recipes.RenameAsync(editors.Value, "bowl");
        Assert.True(kept.Succeeded, Describe(kept));
        Assert.True(Assert.Single(kept.Value!.Taxonomy.Cuisines, term => term.Key == "fusion").Retired);

        // Left out, it goes, and it cannot be put back (PC-131).
        var dropped = await SaveAsync(recipes, kept.Value, new RecipeTaxonomyViewModel(Cuisines: ["thai"]));
        Assert.True(dropped.Succeeded, Describe(dropped));

        var again = await SaveAsync(recipes, dropped.Value!, new RecipeTaxonomyViewModel(Cuisines: ["thai", "fusion"]));
        AssertRefused(again, "taxonomy.cuisines[1]");
    }

    [Fact]
    public async Task A_state_this_service_has_not_been_taught_is_treated_as_not_offered()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var italian = TestTerms.Term(TaxonomyFacets.Cuisine, "italian");
        Assert.True(await recipes.ApplyTermAsync(italian));

        var created = await CreateAsync(recipes, "risotto", new RecipeTaxonomyViewModel(Cuisines: ["italian"]));
        await PublishAsync(recipes, created.Value!);

        // A state a later Catalog adds, which this service has not been taught: kept, never offered and never shown
        // to a visitor. `merged` is no longer one of them — RP.4.5 taught it, and it is acted on below.
        Assert.True(await recipes.ApplyTermAsync(italian with { State = "archived", Version = 2 }));

        var visitors = await recipes.Public(facade => facade.GetBySlugAsync("risotto", None));
        Assert.Empty(visitors.Value!.Taxonomy.Cuisines);

        var another = await CreateAsync(recipes, "pasta", new RecipeTaxonomyViewModel(Cuisines: ["italian"]));
        AssertRefused(another, "taxonomy.cuisines[0]");
    }

    [Fact]
    public async Task A_renamed_term_reads_by_its_new_name_on_every_recipe_without_a_save()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var southern = TestTerms.Term(TaxonomyFacets.Cuisine, "southern", "Southern");
        Assert.True(await recipes.ApplyTermAsync(southern));

        var created = await CreateAsync(recipes, "biscuits", new RecipeTaxonomyViewModel(Cuisines: ["southern"]));
        await PublishAsync(recipes, created.Value!);

        Assert.True(await recipes.ApplyTermAsync(southern with
        {
            Version = 2,
            Names = [new TaxonomyTermNameV1(TaxonomyLocales.Default, "Southern US")],
        }));

        var read = await recipes.Public(facade => facade.GetBySlugAsync("biscuits", None));
        Assert.Equal(new RecipeTermServiceModel("southern", "Southern US"), Assert.Single(read.Value!.Taxonomy.Cuisines));
    }

    [Fact]
    public async Task A_retired_slug_reads_the_terms_the_canonical_one_does()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterTermsAsync();

        var created = await CreateAsync(recipes, "old-name", new RecipeTaxonomyViewModel(Cuisines: ["thai"]));
        var published = await PublishAsync(recipes, created.Value!);
        Assert.True((await recipes.RenameAsync(published, "new-name")).Succeeded);

        var read = await recipes.Public(facade => facade.GetBySlugAsync("old-name", None));

        Assert.Equal("old-name", read.Value!.RedirectedFromSlug);
        Assert.Equal("thai", Assert.Single(read.Value.Taxonomy.Cuisines).Key);
    }

    // ---- The projection: Catalog's event ----------------------------------------------------------------------

    [Fact]
    public async Task A_term_is_projected_from_its_event_and_recorded_in_the_inbox()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var term = TestTerms.Term(TaxonomyFacets.Cuisine, "middle-eastern", "Middle Eastern");

        var delivered = await recipes.DeliverTermAsync(term);

        Assert.Equal(DeliveryKind.Completed, delivered.Kind);
        Assert.Equal(1, await recipes.Host.InboxCountAsync());
        Assert.Equal(
            (term.TermId, TaxonomyFacets.Cuisine, "middle-eastern", TaxonomyTermStates.Active, 1, (string?)"Middle Eastern"),
            Assert.Single(await recipes.TermRowsAsync()));
    }

    [Fact]
    public async Task The_same_delivery_twice_is_completed_once_and_changes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var term = TestTerms.Term(TaxonomyFacets.Season, "fall");
        var messageId = Guid.NewGuid();

        await recipes.DeliverTermAsync(term, envelope => envelope.MessageId = messageId);
        var again = await recipes.DeliverTermAsync(term, envelope => envelope.MessageId = messageId);

        Assert.Equal(DeliveryKind.Completed, again.Kind);
        Assert.Equal(1, await recipes.Host.InboxCountAsync());
        Assert.Single(await recipes.TermRowsAsync());
    }

    [Fact]
    public async Task An_older_version_arriving_late_does_not_undo_a_newer_one()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var original = TestTerms.Term(TaxonomyFacets.Cuisine, "irish", "Irish");
        var retired = original with
        {
            State = TaxonomyTermStates.Retired,
            Version = 3,
            Names = [new TaxonomyTermNameV1(TaxonomyLocales.Default, "Irish (retired)")],
        };

        await recipes.DeliverTermAsync(retired);
        var late = await recipes.DeliverTermAsync(original);

        // Completed, not retried: an older version is handled by ignoring it (ProjectionGuard).
        Assert.Equal(DeliveryKind.Completed, late.Kind);
        Assert.Equal(
            (original.TermId, TaxonomyFacets.Cuisine, "irish", TaxonomyTermStates.Retired, 3, (string?)"Irish (retired)"),
            Assert.Single(await recipes.TermRowsAsync()));
    }

    [Fact]
    public async Task A_newer_version_replaces_the_names_adding_and_removing_locales()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var term = TestTerms.Term(TaxonomyFacets.Course, "dessert", "Dessert") with
        {
            Names = [new("en-US", "Dessert"), new("en-GB", "Pudding")],
        };
        Assert.True(await recipes.ApplyTermAsync(term));

        Assert.True(await recipes.ApplyTermAsync(term with { Version = 2, Names = [new("en-US", "Desserts"), new("fr-FR", "Dessert")] }));

        var names = await recipes.Host.QueryAsync(context => Task.FromResult(context.TaxonomyTermNames
            .Where(name => name.TermId == term.TermId)
            .OrderBy(name => name.Locale)
            .Select(name => name.Locale + "=" + name.Name)
            .ToList()));
        Assert.Equal(["en-US=Desserts", "fr-FR=Dessert"], names);
    }

    [Fact]
    public async Task An_unknown_field_a_newer_producer_added_is_ignored()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var term = TestTerms.Term(TaxonomyFacets.Technique, "smoking");

        var body = JsonSerializer.SerializeToNode(term, MessageEnvelope.JsonOptions)!.AsObject();
        body["hubCopyVersion"] = 4;
        body["names"]!.AsArray()[0]!.AsObject()["plural"] = "smokings";

        var delivered = await recipes.Host.DeliverRawAsync(
            MessageType.Of(typeof(TaxonomyTermChangedV1)).EventType,
            RawEnvelope(recipes).ToProperties(),
            BinaryData.FromBytes(Encoding.UTF8.GetBytes(body.ToJsonString())));

        Assert.Equal(DeliveryKind.Completed, delivered.Kind);
        Assert.Equal("smoking", Assert.Single(await recipes.TermRowsAsync()).Key);
    }

    [Fact]
    public async Task A_term_id_that_is_not_one_goes_to_the_dead_letter_queue()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var delivered = await recipes.DeliverTermAsync(TestTerms.Term(TaxonomyFacets.Cuisine, "italian", id: Guid.Empty));

        Assert.Equal(DeliveryKind.DeadLettered, delivered.Kind);
        Assert.Empty(await recipes.TermRowsAsync());
    }

    [Fact]
    public async Task A_body_that_is_not_the_event_goes_to_the_dead_letter_queue()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var delivered = await recipes.Host.DeliverRawAsync(
            MessageType.Of(typeof(TaxonomyTermChangedV1)).EventType,
            RawEnvelope(recipes).ToProperties(),
            BinaryData.FromBytes(Encoding.UTF8.GetBytes("not json at all")));

        Assert.Equal(DeliveryKind.DeadLettered, delivered.Kind);
    }

    [Theory]
    [InlineData("", "italian", "active", 1, "Italian")]
    [InlineData("cuisine", "", "active", 1, "Italian")]
    [InlineData("cuisine", "italian", "", 1, "Italian")]
    [InlineData("cuisine", "italian", "active", 0, "Italian")]
    [InlineData("cuisine", "italian", "active", 1, "")]
    public async Task A_term_that_cannot_be_kept_goes_to_the_dead_letter_queue_and_nothing_is_projected(
        string facet, string key, string state, int version, string name)
    {
        await using var recipes = await RecipesHost.CreateAsync();

        // A producer defect: the same body is wrong however often it arrives, so it is not retried. It is
        // dead-lettered with its reason, where the monitoring sees it, rather than completed and forgotten, and
        // nothing of it is written.
        var delivered = await recipes.DeliverTermAsync(
            new TaxonomyTermChangedV1(Guid.CreateVersion7(), facet, key, state, version, [new TaxonomyTermNameV1(TaxonomyLocales.Default, name)]));

        Assert.Equal(DeliveryKind.DeadLettered, delivered.Kind);
        Assert.Equal(0, await recipes.Host.InboxCountAsync());
        Assert.Empty(await recipes.TermRowsAsync());
    }

    [Fact]
    public async Task A_name_too_long_for_its_column_or_a_locale_named_twice_is_not_projected()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        Assert.False(await recipes.ApplyTermAsync(TestTerms.Term(TaxonomyFacets.Cuisine, "verbose", new string('x', 81))));
        Assert.False(await recipes.ApplyTermAsync(TestTerms.Term(TaxonomyFacets.Cuisine, "twice") with
        {
            Names = [new("en-US", "Twice"), new("en-US", "Twice again")],
        }));

        Assert.Empty(await recipes.TermRowsAsync());
    }

    // ---- The projection: the backfill -------------------------------------------------------------------------

    [Fact]
    public async Task The_backfill_fills_the_projection_from_catalog_and_a_second_one_changes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        foreach (var term in TestTerms.Starter)
        {
            recipes.Catalog.Holds(term);
        }

        Assert.Equal(TestTerms.Starter.Count, await recipes.BackfillAsync());
        Assert.Equal(TestTerms.Starter.Count, (await recipes.TermRowsAsync()).Count);

        Assert.Equal(0, await recipes.BackfillAsync());
        Assert.Equal(2, recipes.Catalog.Calls);

        // And what it filled is what a save is checked against.
        var created = await CreateAsync(recipes, "filled", new RecipeTaxonomyViewModel(Cuisines: ["italian"]));
        Assert.True(created.Succeeded, Describe(created));
    }

    [Fact]
    public async Task The_backfill_makes_good_an_event_the_broker_lost_and_brings_an_old_row_up_to_date()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var italian = TestTerms.Term(TaxonomyFacets.Cuisine, "italian");
        var lost = TestTerms.Term(TaxonomyFacets.Cuisine, "korean");

        Assert.True(await recipes.ApplyTermAsync(italian));

        // Catalog has since retired Italian and created Korean; neither event reached Recipes.
        recipes.Catalog.Holds(italian with { State = TaxonomyTermStates.Retired, Version = 2 });
        recipes.Catalog.Holds(lost);

        Assert.Equal(2, await recipes.BackfillAsync());

        var rows = await recipes.TermRowsAsync();
        Assert.Equal(TaxonomyTermStates.Retired, rows.Single(row => row.Key == "italian").State);
        Assert.Equal(2, rows.Single(row => row.Key == "italian").Version);
        Assert.Contains(rows, row => row.Key == "korean");
    }

    [Fact]
    public async Task The_backfill_does_not_undo_a_newer_event_and_a_delivery_after_it_changes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var thai = TestTerms.Term(TaxonomyFacets.Cuisine, "thai");
        var renamed = thai with { Version = 2, Names = [new TaxonomyTermNameV1(TaxonomyLocales.Default, "Thai cooking")] };

        // The event for version 2 arrived first; Catalog's read was answered from version 1 a moment earlier.
        Assert.True(await recipes.ApplyTermAsync(renamed));
        recipes.Catalog.Holds(thai);

        Assert.Equal(0, await recipes.BackfillAsync());
        Assert.Equal("Thai cooking", Assert.Single(await recipes.TermRowsAsync()).Name);

        // The other way round: the backfill wrote version 2, and the event for it is then delivered.
        var delivered = await recipes.DeliverTermAsync(renamed);
        Assert.Equal(DeliveryKind.Completed, delivered.Kind);
        Assert.Equal(2, Assert.Single(await recipes.TermRowsAsync()).Version);
    }

    [Fact]
    public async Task A_backfill_that_cannot_reach_catalog_throws_and_changes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        recipes.Catalog.Holds(TestTerms.Term(TaxonomyFacets.Cuisine, "italian"));
        recipes.Catalog.Failure = new HttpRequestException("Catalog is not answering.");

        await Assert.ThrowsAsync<HttpRequestException>(recipes.BackfillAsync);

        Assert.Empty(await recipes.TermRowsAsync());
    }

    [Fact]
    public async Task The_backfill_skips_a_term_it_cannot_keep_and_applies_the_rest()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        recipes.Catalog.Holds(TestTerms.Term(TaxonomyFacets.Cuisine, "italian"));
        recipes.Catalog.Holds(new TaxonomyTermChangedV1(Guid.CreateVersion7(), TaxonomyFacets.Cuisine, "", TaxonomyTermStates.Active, 1, []));

        Assert.Equal(1, await recipes.BackfillAsync());
        Assert.Equal("italian", Assert.Single(await recipes.TermRowsAsync()).Key);
    }

    // ---- Agreement with Catalog ------------------------------------------------------------------------------

    [Fact]
    public void Every_facet_catalog_publishes_has_a_request_field_and_a_read_field_in_the_same_order()
    {
        // A facet Catalog adds is vocabulary this service must be taught: until it is, this fails rather than the
        // facet being silently dropped from every save and every read.
        Assert.Equal(TaxonomyFacets.All, RecipeTaxonomyRules.Facets.Select(facet => facet.Facet));

        string[] fields = [.. RecipeTaxonomyRules.Facets.Select(facet => char.ToUpperInvariant(facet.Field[0]) + facet.Field[1..])];

        Assert.Equal(fields, typeof(RecipeTaxonomyViewModel).GetProperties().Select(property => property.Name));
        Assert.Equal(fields, typeof(RecipeTaxonomyServiceModel).GetProperties().Select(property => property.Name));
        Assert.Equal(fields, typeof(AdminRecipeTaxonomyServiceModel).GetProperties().Select(property => property.Name));
    }

    [Fact]
    public async Task The_gateway_reads_catalogs_answer_as_catalog_writes_it()
    {
        // Catalog's own tests read this payload through the same client (TaxonomyApiTests); this holds the other
        // half — Recipes' mapping of it — to the JSON on the wire rather than to a stand-in.
        var termId = Guid.CreateVersion7();
        var json = $$"""
            { "terms": [ { "termId": "{{termId}}", "facet": "cuisine", "key": "italian", "state": "retired", "version": 3,
                           "names": [ { "locale": "en-US", "name": "Italian" }, { "locale": "it-IT", "name": "Italiana" } ],
                           "somethingCatalogAddedLater": true } ] }
            """;

        using var handler = new AnsweringHandler(json);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://catalog.invalid/") };
        var gateway = new Domain.Gateways.Catalog.CatalogTaxonomyGateway(new CatalogInternalClient(http));

        var term = Assert.Single(await gateway.ListTermsAsync(None));

        Assert.Equal("/" + CatalogInternalRoutes.TaxonomyTerms, handler.Asked!.AbsolutePath);
        Assert.Equal((termId, "cuisine", "italian", "retired", 3), (term.TermId, term.Facet, term.Key, term.State, term.Version));
        Assert.Equal([new TermNameUpdate("en-US", "Italian"), new TermNameUpdate("it-IT", "Italiana")], term.Names);
    }

    [Fact]
    public async Task A_term_with_no_name_in_the_default_locale_is_dead_lettered_rather_than_drawn_as_its_key()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var delivered = await recipes.DeliverTermAsync(TestTerms.Term(TaxonomyFacets.Cuisine, "italian") with
        {
            Names = [new TaxonomyTermNameV1("fr-FR", "Italienne")],
        });

        Assert.Equal(DeliveryKind.DeadLettered, delivered.Kind);
        Assert.Empty(await recipes.TermRowsAsync());
    }

    // ---- Helpers -----------------------------------------------------------------------------------------------

    /// <summary>Answers every request with one JSON body, and remembers what it was asked.</summary>
    private sealed class AnsweringHandler(string json) : HttpMessageHandler
    {
        public Uri? Asked { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            });
        }
    }

    // ---- A merged term (AD-04, RP.4.5) ----------------------------------------------------------------------

    [Fact]
    public async Task A_merge_points_every_recipe_that_carried_the_term_at_its_survivor()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var survivor = TestTerms.Term(TaxonomyFacets.Cuisine, "italian", "Italian");
        var duplicate = TestTerms.Term(TaxonomyFacets.Cuisine, "italiano", "Italiano");
        Assert.True(await recipes.ApplyTermAsync(survivor));
        Assert.True(await recipes.ApplyTermAsync(duplicate));

        var created = await CreateAsync(recipes, "risotto", new RecipeTaxonomyViewModel(Cuisines: ["italiano"]));
        Assert.True(created.Succeeded, Describe(created));
        await PublishAsync(recipes, created.Value!);

        Assert.True(await recipes.ApplyTermAsync(duplicate with
        {
            State = TaxonomyTermStates.Merged,
            MergedIntoId = survivor.TermId,
            Version = 2,
        }));

        // The recipe is Italian now, on its own page, with no save and no republication of its own.
        var read = await recipes.Public(facade => facade.GetBySlugAsync("risotto", None));
        Assert.Equal("italian", Assert.Single(read.Value!.Taxonomy.Cuisines).Key);

        // And the editors' read says the same, with nothing retired left on it.
        var editors = await recipes.Editor(facade => facade.GetAsync(created.Value!.Id, None));
        var term = Assert.Single(editors.Value!.Taxonomy.Cuisines);
        Assert.Equal("italian", term.Key);
        Assert.False(term.Retired);
    }

    [Fact]
    public async Task A_recipe_that_carried_both_terms_keeps_one_of_them()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var survivor = TestTerms.Term(TaxonomyFacets.Cuisine, "italian", "Italian");
        var duplicate = TestTerms.Term(TaxonomyFacets.Cuisine, "italiano", "Italiano");
        Assert.True(await recipes.ApplyTermAsync(survivor));
        Assert.True(await recipes.ApplyTermAsync(duplicate));

        var created = await CreateAsync(recipes, "risotto", new RecipeTaxonomyViewModel(Cuisines: ["italian", "italiano"]));
        Assert.True(created.Succeeded, Describe(created));

        Assert.True(await recipes.ApplyTermAsync(duplicate with
        {
            State = TaxonomyTermStates.Merged,
            MergedIntoId = survivor.TermId,
            Version = 2,
        }));

        var read = await recipes.Editor(facade => facade.GetAsync(created.Value!.Id, None));
        Assert.Equal("italian", Assert.Single(read.Value!.Taxonomy.Cuisines).Key);
    }

    [Fact]
    public async Task A_merged_term_can_no_longer_be_put_on_a_recipe()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var survivor = TestTerms.Term(TaxonomyFacets.Cuisine, "italian", "Italian");
        var duplicate = TestTerms.Term(TaxonomyFacets.Cuisine, "italiano", "Italiano");
        Assert.True(await recipes.ApplyTermAsync(survivor));
        Assert.True(await recipes.ApplyTermAsync(duplicate));
        Assert.True(await recipes.ApplyTermAsync(duplicate with
        {
            State = TaxonomyTermStates.Merged,
            MergedIntoId = survivor.TermId,
            Version = 2,
        }));

        var refused = await CreateAsync(recipes, "pasta", new RecipeTaxonomyViewModel(Cuisines: ["italiano"]));
        AssertRefused(refused, "taxonomy.cuisines[0]");
    }

    [Fact]
    public async Task A_merge_delivered_twice_or_out_of_order_moves_the_references_once()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var survivor = TestTerms.Term(TaxonomyFacets.Cuisine, "italian", "Italian");
        var duplicate = TestTerms.Term(TaxonomyFacets.Cuisine, "italiano", "Italiano");
        Assert.True(await recipes.ApplyTermAsync(survivor));
        Assert.True(await recipes.ApplyTermAsync(duplicate));

        var created = await CreateAsync(recipes, "risotto", new RecipeTaxonomyViewModel(Cuisines: ["italiano"]));
        var merged = duplicate with { State = TaxonomyTermStates.Merged, MergedIntoId = survivor.TermId, Version = 2 };

        Assert.True(await recipes.ApplyTermAsync(merged));

        // The same message again, and the version before it arriving late: neither is applied, and neither undoes the
        // rewrite the first one made.
        Assert.False(await recipes.ApplyTermAsync(merged));
        Assert.False(await recipes.ApplyTermAsync(duplicate));

        var read = await recipes.Editor(facade => facade.GetAsync(created.Value!.Id, None));
        Assert.Equal("italian", Assert.Single(read.Value!.Taxonomy.Cuisines).Key);
    }

    [Fact]
    public async Task A_term_merged_into_nothing_or_into_itself_is_dead_lettered_and_nothing_is_projected()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var term = TestTerms.Term(TaxonomyFacets.Cuisine, "italiano", "Italiano");

        var nowhere = await recipes.Host.DeliverAsync(term with { State = TaxonomyTermStates.Merged });
        Assert.Equal(DeliveryKind.DeadLettered, nowhere.Kind);

        var itself = await recipes.Host.DeliverAsync(term with
        {
            State = TaxonomyTermStates.Merged,
            MergedIntoId = term.TermId,
        });
        Assert.Equal(DeliveryKind.DeadLettered, itself.Kind);

        var refused = await CreateAsync(recipes, "pasta", new RecipeTaxonomyViewModel(Cuisines: ["italiano"]));
        AssertRefused(refused, "taxonomy.cuisines[0]");
    }

    [Fact]
    public async Task The_backfill_makes_good_a_merge_the_broker_never_delivered()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var survivor = TestTerms.Term(TaxonomyFacets.Cuisine, "italian", "Italian");
        var duplicate = TestTerms.Term(TaxonomyFacets.Cuisine, "italiano", "Italiano");
        Assert.True(await recipes.ApplyTermAsync(survivor));
        Assert.True(await recipes.ApplyTermAsync(duplicate));

        var created = await CreateAsync(recipes, "risotto", new RecipeTaxonomyViewModel(Cuisines: ["italiano"]));

        // Catalog has merged it and the message was lost; the next start reads every term and applies this one.
        recipes.Catalog.Holds(survivor with { Version = 2 });
        recipes.Catalog.Holds(duplicate with
        {
            State = TaxonomyTermStates.Merged,
            MergedIntoId = survivor.TermId,
            Version = 2,
        });

        Assert.Equal(2, await recipes.BackfillAsync());

        var read = await recipes.Editor(facade => facade.GetAsync(created.Value!.Id, None));
        Assert.Equal("italian", Assert.Single(read.Value!.Taxonomy.Cuisines).Key);
    }

    private static Task<OperationResult<AdminRecipeServiceModel>> CreateAsync(
        RecipesHost recipes, string slug, RecipeTaxonomyViewModel? taxonomy) =>
        recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(TestTerms.Named(slug), slug, Taxonomy: taxonomy), None));

    private static Task<OperationResult<AdminRecipeServiceModel>> SaveAsync(
        RecipesHost recipes, AdminRecipeServiceModel recipe, RecipeTaxonomyViewModel? taxonomy, int? version = null) =>
        recipes.Editor(facade => facade.SaveAsync(
            recipe.Id,
            new SaveRecipeViewModel(
                version ?? recipe.Version,
                recipe.Title,
                Summary: recipe.Summary,
                Times: RecipesHost.TimesOf(recipe),
                Yield: RecipesHost.YieldOf(recipe),
                Difficulty: recipe.Difficulty,
                Taxonomy: taxonomy),
            None));

    private static async Task<AdminRecipeServiceModel> PublishAsync(RecipesHost recipes, AdminRecipeServiceModel recipe)
    {
        var published = await recipes.Editor(facade => facade.PublishAsync(recipe.Id, recipe.Version, None));
        Assert.True(published.Succeeded, published.Error?.Code);
        return published.Value!;
    }

    private static void AssertRefused(OperationResult<AdminRecipeServiceModel> result, params string[] fields)
    {
        Assert.False(result.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, result.Error!.Code);
        Assert.Equal(fields.Order(StringComparer.Ordinal), result.Error.FieldErrors.Keys.Order(StringComparer.Ordinal));
    }

    private static void AssertEmpty(AdminRecipeTaxonomyServiceModel taxonomy)
    {
        Assert.Empty(taxonomy.Cuisines);
        Assert.Empty(taxonomy.Courses);
        Assert.Empty(taxonomy.MealTypes);
        Assert.Empty(taxonomy.Occasions);
        Assert.Empty(taxonomy.Seasons);
        Assert.Empty(taxonomy.MainIngredients);
        Assert.Empty(taxonomy.Techniques);
        Assert.Empty(taxonomy.Equipment);
    }

    private static string Describe(OperationResult<AdminRecipeServiceModel> result) =>
        result.Succeeded
            ? string.Empty
            : result.Error!.Code + " " + string.Join("; ", result.Error.FieldErrors.Select(pair => $"{pair.Key}: {string.Join(" ", pair.Value)}"));

    private static Envelope RawEnvelope(RecipesHost recipes) => new()
    {
        MessageId = Guid.NewGuid(),
        EventType = MessageType.Of(typeof(TaxonomyTermChangedV1)).EventType,
        OccurredAt = recipes.Host.Clock.UtcNow,
        CorrelationId = Guid.NewGuid().ToString("N"),
        Producer = "Catalog",
    };
}
