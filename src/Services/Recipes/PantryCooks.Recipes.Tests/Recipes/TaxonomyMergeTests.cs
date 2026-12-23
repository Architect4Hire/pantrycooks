using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain;
using PantryCooks.Recipes.Domain.Business;
using PantryCooks.Recipes.Domain.Managers.Assist;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// What a merge in Catalog does here (AD-04, RP.4.5, PC-392): every recipe that named the term that went names the one
/// that stands for it, once and in its place, the public ones say so again, and no save can put the old one back.
/// </summary>
public class TaxonomyMergeTests
{
    private static CancellationToken None => CancellationToken.None;

    private static readonly TaxonomyTermChangedV1 Italian = TestTerms.Term(TaxonomyFacets.Cuisine, "italian");
    private static readonly TaxonomyTermChangedV1 Sicilian = TestTerms.Term(TaxonomyFacets.Cuisine, "sicilian");
    private static readonly TaxonomyTermChangedV1 Thai = TestTerms.Term(TaxonomyFacets.Cuisine, "thai");
    private static readonly TaxonomyTermChangedV1 Dinner = TestTerms.Term(TaxonomyFacets.MealType, "dinner");

    private static TaxonomyTermChangedV1 Into(TaxonomyTermChangedV1 term, TaxonomyTermChangedV1 survivor, int version = 2) =>
        term with { State = TaxonomyTermStates.Merged, Version = version, MergedIntoId = survivor.TermId };

    private static async Task<RecipesHost> KitchenAsync(params TaxonomyTermChangedV1[] terms)
    {
        var recipes = await RecipesHost.CreateAsync();
        foreach (var term in terms.Length == 0 ? [Italian, Sicilian, Thai, Dinner] : terms)
        {
            Assert.True(await recipes.ApplyTermAsync(term));
        }

        return recipes;
    }

    private static async Task<AdminRecipeServiceModel> RecipeAsync(
        RecipesHost recipes, string slug, RecipeTaxonomyViewModel taxonomy, bool publish = false)
    {
        var created = await recipes.Editor(facade => facade.CreateAsync(new CreateRecipeViewModel(slug, slug, Taxonomy: taxonomy), None));
        Assert.True(created.Succeeded, created.Error?.Code);
        if (!publish)
        {
            return created.Value!;
        }

        var published = await recipes.Editor(facade => facade.PublishAsync(created.Value!.Id, created.Value.Version, None));
        Assert.True(published.Succeeded, published.Error?.Code);
        return published.Value!;
    }

    private static async Task<List<RecipeVersionPublishedV1>> EventsAsync(RecipesHost recipes, Guid recipeId) =>
        [.. (await recipes.Host.OutboxAsync())
            .Where(row => row.EventType == "Recipes.RecipeVersionPublished.v1")
            .Select(row => JsonSerializer.Deserialize<RecipeVersionPublishedV1>(row.Body, MessageEnvelope.JsonOptions)!)
            .Where(message => message.RecipeId == recipeId)
            .OrderBy(message => message.Revision)];

    [Fact]
    public async Task Every_recipe_that_named_the_merged_term_names_its_survivor_in_the_same_place()
    {
        await using var recipes = await KitchenAsync();
        var published = await RecipeAsync(recipes, "caponata", new(Cuisines: ["sicilian", "thai"], MealTypes: ["dinner"]), publish: true);
        var draft = await RecipeAsync(recipes, "arancini", new(Cuisines: ["thai", "sicilian"]));
        var other = await RecipeAsync(recipes, "curry", new(Cuisines: ["thai"]), publish: true);

        var delivered = await recipes.DeliverTermAsync(Into(Sicilian, Italian));
        Assert.Equal(DeliveryKind.Completed, delivered.Kind);
        Assert.Equal(2, await recipes.SweepMergesAsync());

        Assert.Equal([(Italian.TermId, 1), (Dinner.TermId, 1), (Thai.TermId, 2)], await RowsAsync(recipes, published.Id));
        Assert.Equal([(Thai.TermId, 1), (Italian.TermId, 2)], await RowsAsync(recipes, draft.Id));

        // The page says the survivor, and the published recipe has said so to whoever keeps a copy of it.
        var page = await recipes.Public(facade => facade.GetBySlugAsync("caponata", None));
        Assert.Equal(["italian", "thai"], page.Value!.Taxonomy.Cuisines.Select(term => term.Key));
        var told = await EventsAsync(recipes, published.Id);
        Assert.Equal(2, told.Count);
        Assert.Contains(Italian.TermId, told[^1].TaxonomyTermIds);
        Assert.DoesNotContain(Sicilian.TermId, told[^1].TaxonomyTermIds);

        // A draft has nobody to tell, and a recipe that never named the term is not touched.
        Assert.Empty(await EventsAsync(recipes, draft.Id));
        Assert.Single(await EventsAsync(recipes, other.Id));

        // Nothing is left to do, and doing it again does nothing.
        Assert.Equal(0, await recipes.SweepMergesAsync());
        Assert.Equal(2, (await EventsAsync(recipes, published.Id)).Count);
    }

    [Fact]
    public async Task A_recipe_that_named_both_has_the_survivor_once_in_the_earlier_place_with_the_rest_closed_up()
    {
        await using var recipes = await KitchenAsync();
        var mergedFirst = await RecipeAsync(recipes, "merged-first", new(Cuisines: ["sicilian", "thai", "italian"]));
        var survivorFirst = await RecipeAsync(recipes, "survivor-first", new(Cuisines: ["italian", "sicilian", "thai"]));

        await recipes.ApplyTermAsync(Into(Sicilian, Italian));
        Assert.Equal(2, await recipes.SweepMergesAsync());

        Assert.Equal([(Italian.TermId, 1), (Thai.TermId, 2)], await RowsAsync(recipes, mergedFirst.Id));
        Assert.Equal([(Italian.TermId, 1), (Thai.TermId, 2)], await RowsAsync(recipes, survivorFirst.Id));
    }

    [Fact]
    public async Task The_sweep_does_not_change_the_version_an_open_form_was_read_at_and_that_form_still_saves()
    {
        await using var recipes = await KitchenAsync();
        var opened = await RecipeAsync(recipes, "caponata", new(Cuisines: ["sicilian", "thai"]));

        await recipes.ApplyTermAsync(Into(Sicilian, Italian));
        await recipes.SweepMergesAsync();

        // The form still says "sicilian", because that is what it was opened with.
        var saved = await recipes.RenameAsync(opened, "caponata");

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Equal(["italian", "thai"], saved.Value!.Taxonomy.Cuisines.Select(term => term.Key));
    }

    [Fact]
    public async Task A_save_that_names_a_merged_term_writes_its_survivor_so_the_old_one_never_comes_back()
    {
        await using var recipes = await KitchenAsync(Italian, Into(Sicilian, Italian), Thai);

        var one = await RecipeAsync(recipes, "one", new(Cuisines: ["thai", "sicilian"]));
        var both = await RecipeAsync(recipes, "both", new(Cuisines: ["sicilian", "italian", "thai"]));

        Assert.Equal([(Thai.TermId, 1), (Italian.TermId, 2)], await RowsAsync(recipes, one.Id));
        Assert.Equal([(Italian.TermId, 1), (Thai.TermId, 2)], await RowsAsync(recipes, both.Id));
        Assert.Equal(0, await recipes.SweepMergesAsync());
    }

    [Fact]
    public async Task A_merge_whose_survivor_has_not_arrived_waits_for_it()
    {
        await using var recipes = await KitchenAsync(Sicilian, Thai);
        var recipe = await RecipeAsync(recipes, "caponata", new(Cuisines: ["sicilian"]));

        // The two events come in the other order, as an unordered subscription may bring them.
        await recipes.ApplyTermAsync(Into(Sicilian, Italian));
        Assert.Equal(0, await recipes.SweepMergesAsync());
        Assert.Equal([(Sicilian.TermId, 1)], await RowsAsync(recipes, recipe.Id));
        var early = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("early", "early", Taxonomy: new(Cuisines: ["sicilian"])), None));
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, early.Error?.Code);

        await recipes.ApplyTermAsync(Italian);
        Assert.Equal(1, await recipes.SweepMergesAsync());
        Assert.Equal([(Italian.TermId, 1)], await RowsAsync(recipes, recipe.Id));
    }

    [Fact]
    public async Task Two_merges_in_flight_end_at_the_last_survivor()
    {
        await using var recipes = await KitchenAsync();
        var early = await RecipeAsync(recipes, "caponata", new(Cuisines: ["sicilian"]));

        // Sicilian into Italian, then Italian into Thai — with the second event about Sicilian still to come.
        await recipes.ApplyTermAsync(Into(Sicilian, Italian));
        await recipes.ApplyTermAsync(Into(Italian, Thai));
        var saved = await RecipeAsync(recipes, "late", new(Cuisines: ["sicilian"]));
        Assert.Equal([(Thai.TermId, 1)], await RowsAsync(recipes, saved.Id));

        while (await recipes.SweepMergesAsync() > 0)
        {
        }

        Assert.Equal([(Thai.TermId, 1)], await RowsAsync(recipes, early.Id));
    }

    [Fact]
    public async Task A_merge_reaches_every_recipe_however_many_pages_there_are()
    {
        await using var recipes = await KitchenAsync();
        var first = await RecipeAsync(recipes, "first", new(Cuisines: ["sicilian"]));
        var more = TaxonomyProjectionBusiness.MergePageSize + 5;

        // Rows are enough: a sweep reads a recipe's terms and its state, and making these through the editor's route
        // would test that route a hundred times.
        await recipes.Host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<RecipesDbContext>();
            var like = await context.Recipes.AsNoTracking().SingleAsync(recipe => recipe.Id == first.Id);
            for (var at = 0; at < more; at++)
            {
                var recipe = JsonSerializer.Deserialize<Recipe>(JsonSerializer.Serialize(like))!;
                recipe.Id = Guid.CreateVersion7();
                recipe.Slug = $"like-first-{at}";
                context.Recipes.Add(recipe);
                context.RecipeTaxonomyTerms.Add(new RecipeTaxonomyTerm { RecipeId = recipe.Id, TermId = Sicilian.TermId, Position = 1 });
            }

            await context.SaveChangesAsync();
        });

        await recipes.ApplyTermAsync(Into(Sicilian, Italian));

        Assert.Equal(more + 1, await recipes.SweepMergesAsync());
        Assert.False(await recipes.Host.QueryAsync(context => context.RecipeTaxonomyTerms.AnyAsync(link => link.TermId == Sicilian.TermId)));
    }

    [Fact]
    public async Task A_proposal_nobody_has_answered_stops_naming_a_term_that_is_gone()
    {
        await using var recipes = await KitchenAsync();
        var one = await RecipeAsync(recipes, "one", new());
        var both = await RecipeAsync(recipes, "both", new());

        await recipes.Host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<RecipesDbContext>();
            foreach (var (recipe, terms) in new[] { (one.Id, new[] { Sicilian }), (both.Id, [Italian, Sicilian]) })
            {
                context.RecipeAssistProposals.Add(new RecipeAssistProposal
                {
                    RecipeId = recipe,
                    Kind = RecipeAssistKinds.Tags,
                    TaskId = Guid.CreateVersion7(),
                    State = "ready",
                });
                context.RecipeAssistTagProposals.AddRange(terms.Select((term, index) => new RecipeAssistTagProposal
                {
                    RecipeId = recipe,
                    Kind = RecipeAssistKinds.Tags,
                    TermId = term.TermId,
                    Position = index + 1,
                }));
            }

            await context.SaveChangesAsync();
        });

        await recipes.ApplyTermAsync(Into(Sicilian, Italian));
        Assert.Equal(2, await recipes.SweepMergesAsync());

        var proposed = await recipes.Host.QueryAsync(context => context.RecipeAssistTagProposals.AsNoTracking().ToListAsync());
        Assert.Equal(2, proposed.Count);
        Assert.All(proposed, tag => Assert.Equal((Italian.TermId, 1), (tag.TermId, tag.Position)));

        // And it is still a proposal: the sweep gave no recipe a term nobody accepted.
        Assert.Empty(await RowsAsync(recipes, one.Id));
    }

    [Fact]
    public async Task The_backfill_brings_a_merge_the_broker_lost()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await RecipeAsync(recipes, "caponata", new(Cuisines: ["sicilian"]));
        recipes.Catalog.Holds(Into(Sicilian, Italian));

        Assert.Equal(1, await recipes.BackfillAsync());
        Assert.Equal(1, await recipes.SweepMergesAsync());

        Assert.Equal([(Italian.TermId, 1)], await RowsAsync(recipes, recipe.Id));
    }

    [Fact]
    public async Task A_term_merged_into_itself_or_into_nothing_is_a_defect_and_goes_to_the_dead_letter_queue()
    {
        await using var recipes = await KitchenAsync();

        Assert.Equal(DeliveryKind.DeadLettered, (await recipes.DeliverTermAsync(Into(Sicilian, Sicilian))).Kind);
        Assert.Equal(DeliveryKind.DeadLettered, (await recipes.DeliverTermAsync(Into(Sicilian, Italian) with { MergedIntoId = null })).Kind);
        Assert.Equal(0, await recipes.SweepMergesAsync());
    }

    [Fact]
    public async Task A_survivor_named_on_a_term_that_is_not_merged_is_not_read()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await RecipeAsync(recipes, "caponata", new(Cuisines: ["sicilian"]));

        await recipes.ApplyTermAsync(Sicilian with { Version = 2, MergedIntoId = Italian.TermId });

        Assert.Equal(0, await recipes.SweepMergesAsync());
        Assert.Equal([(Sicilian.TermId, 1)], await RowsAsync(recipes, recipe.Id));
    }

    /// <summary>A recipe's terms by place, then by facet, so two of different facets in one place read in one order.</summary>
    private static async Task<List<(Guid TermId, int Position)>> RowsAsync(RecipesHost recipes, Guid recipeId)
    {
        Guid[] order = [Italian.TermId, Sicilian.TermId, Thai.TermId, Dinner.TermId];
        return [.. (await recipes.RecipeTermRowsAsync(recipeId)).OrderBy(row => row.Position).ThenBy(row => Array.IndexOf(order, row.TermId))];
    }
}
