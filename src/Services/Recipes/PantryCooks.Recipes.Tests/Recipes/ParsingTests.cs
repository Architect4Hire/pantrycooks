using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Domain;
using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Gateways.Catalog;
using PantryCooks.Recipes.Domain.Managers.Ingredients;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;
using static PantryCooks.Recipes.Tests.Support.TestIngredients;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// The ingredient line parser on the save path (RP.1.8, RC-02): every line a save writes is parsed against Recipes'
/// projection of Catalog's ingredients; a line the parser is unsure of waits in the review queue for a person, whose
/// reading replaces the parser's until the text changes; a visitor sees a line's structure only once it is trusted;
/// and the projection is kept by Catalog's event and the backfill (PC-141..PC-146).
/// </summary>
public class ParsingTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    // ---- Parsing on save ----------------------------------------------------------------------------------

    [Fact]
    public async Task Every_line_is_parsed_when_it_is_saved_and_the_author_s_text_is_kept_beside_the_parse()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();

        var recipe = await recipes.WithLinesAsync("soup", "2 Tbsp extra virgin olive oil", "1 large onion, finely chopped", "1 Tbsp lemon juice");
        var lines = recipe.IngredientGroups[0].Lines;

        Assert.Equal(["2 Tbsp extra virgin olive oil", "1 large onion, finely chopped", "1 Tbsp lemon juice"], lines.Select(line => line.Text));

        var oil = lines[0].Parse;
        Assert.Equal(ParseStatuses.Parsed, oil.Status);
        Assert.Equal(100, oil.Confidence);
        Assert.Empty(oil.Reasons);
        Assert.Equal(ParseReasons.ParserVersion, oil.ParserVersion);
        Assert.Equal(new RecipeIngredientRefServiceModel("olive-oil", "olive oil"), oil.Structure!.Ingredient);
        Assert.Equal(new RecipeQuantityServiceModel(QuantityKinds.Amount, new RecipeRationalServiceModel(2, 1), null, null, "2"), oil.Structure.Quantity);
        Assert.Equal(("tbsp", "Tbsp"), (oil.Structure.Unit, oil.Structure.UnitText));

        var onion = lines[1].Parse;
        Assert.Equal(ParseStatuses.Parsed, onion.Status);
        Assert.Equal([ParseReasons.ModifiersDropped], onion.Reasons);
        Assert.Equal(("large onion", "finely chopped"), (onion.Structure!.Item, onion.Structure.Preparation));
        Assert.Equal("onion", onion.Structure.Ingredient!.Key);

        // An ingredient the catalogue does not have stays unknown, with its figures read for the person.
        var lemon = lines[2].Parse;
        Assert.Equal(ParseStatuses.NeedsReview, lemon.Status);
        Assert.Equal([ParseReasons.NoIngredient], lemon.Reasons);
        Assert.Null(lemon.Structure!.Ingredient);
        Assert.Equal("1", lemon.Structure.Quantity!.Display);

        // The rows hold the text as typed and the parse beside it.
        var row = await recipes.LineRowAsync(lines[1].Id);
        Assert.Equal("1 large onion, finely chopped", row.Text);
        Assert.Equal((QuantityKinds.Amount, 1L, 1L), (row.QuantityKind, row.QuantityLowNumerator, row.QuantityLowDenominator));
        Assert.Equal(ParseReasons.ModifiersDropped, row.ParseReasons);
        Assert.Equal(recipes.Host.Clock.UtcNow, row.ParsedAt);
    }

    [Fact]
    public async Task A_visitor_sees_a_line_s_structure_only_once_it_is_trusted_and_its_text_always()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();

        var recipe = await recipes.WithLinesAsync("public", "2 cloves garlic, minced", "1 Tbsp lemon juice", "Salt, to taste");
        var published = await recipes.Editor(facade => facade.PublishAsync(recipe.Id, recipe.Version, None));
        Assert.True(published.Succeeded);

        var read = await recipes.Public(facade => facade.GetBySlugAsync("public", None));
        var lines = read.Value!.IngredientGroups[0].Lines;

        Assert.Equal(["2 cloves garlic, minced", "1 Tbsp lemon juice", "Salt, to taste"], lines.Select(line => line.Text));

        var garlic = lines[0].Structure!;
        Assert.Equal("garlic", garlic.Ingredient!.Key);
        Assert.Equal((null, "cloves"), (garlic.Unit, garlic.UnitText));
        Assert.Equal("minced", garlic.Preparation);

        // Waiting for a person: the text alone, which is all a page needs.
        Assert.Null(lines[1].Structure);

        Assert.Equal(QuantityKinds.ToTaste, lines[2].Structure!.Quantity!.Kind);
        Assert.Equal("to taste", lines[2].Structure!.Quantity!.Display);
    }

    [Fact]
    public async Task A_save_parses_a_line_again_so_the_catalogue_s_new_words_reach_it()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();

        var recipe = await recipes.WithLinesAsync("lemony", "1 Tbsp lemon juice");
        Assert.Equal(ParseStatuses.NeedsReview, recipe.IngredientGroups[0].Lines[0].Parse.Status);

        Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(Ingredient("lemon-juice", "lemon juice")));

        var line = recipe.IngredientGroups[0].Lines[0];
        var saved = await recipes.SaveLinesAsync(recipe, (line.Id, line.Text));

        Assert.True(saved.Succeeded, saved.Error?.Code);
        var parse = saved.Value!.IngredientGroups[0].Lines[0].Parse;
        Assert.Equal(ParseStatuses.Parsed, parse.Status);
        Assert.Equal("lemon-juice", parse.Structure!.Ingredient!.Key);
    }

    [Fact]
    public async Task A_save_that_omits_the_ingredient_groups_leaves_every_parse_as_it_is()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();

        var recipe = await recipes.WithLinesAsync("untouched", "1 Tbsp lemon juice");
        var before = await recipes.LineRowAsync(recipe.IngredientGroups[0].Lines[0].Id);

        await recipes.ApplyIngredientAsync(Ingredient("lemon-juice", "lemon juice"));
        recipes.Host.Clock.Advance(TimeSpan.FromMinutes(5));

        // PC-116: no ingredientGroups, so no line is read, written or parsed.
        var saved = await recipes.SaveGroupsAsync(recipe);
        Assert.True(saved.Succeeded);

        var after = await recipes.LineRowAsync(recipe.IngredientGroups[0].Lines[0].Id);
        Assert.Equal((before.ParseStatus, before.ParsedAt, before.IngredientId), (after.ParseStatus, after.ParsedAt, after.IngredientId));
    }

    // ---- A person's confirmation --------------------------------------------------------------------------

    [Fact]
    public async Task A_person_s_reading_replaces_the_parser_s_and_leaves_the_queue_and_the_text_alone()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();

        var recipe = await recipes.WithLinesAsync("confirm", "1 Tbsp olive or canola oil");
        var line = recipe.IngredientGroups[0].Lines[0];
        Assert.Equal(ParseStatuses.NeedsReview, line.Parse.Status);

        var confirmed = await ConfirmAsync(recipes, recipe, line.Id, new ConfirmIngredientLineViewModel(
            recipe.Version,
            new RecipeQuantityViewModel(QuantityKinds.Amount, new RecipeRationalViewModel(1, 1)),
            "tbsp",
            "Tbsp",
            "olive-oil",
            "olive or canola oil",
            null,
            false));

        Assert.True(confirmed.Succeeded, confirmed.Error?.Code);
        var parse = confirmed.Value!.IngredientGroups[0].Lines[0].Parse;
        Assert.Equal(ParseStatuses.Confirmed, parse.Status);
        Assert.Equal(100, parse.Confidence);
        Assert.Empty(parse.Reasons);
        Assert.Null(parse.ParserVersion);
        Assert.Equal("olive-oil", parse.Structure!.Ingredient!.Key);
        Assert.Equal("1 Tbsp olive or canola oil", confirmed.Value.IngredientGroups[0].Lines[0].Text);
        Assert.Equal(recipe.Version + 1, confirmed.Value.Version);

        var queue = await recipes.Editor(facade => facade.ReviewQueueAsync(null, null, None));
        Assert.Empty(queue.Value!.Items);
    }

    [Fact]
    public async Task A_confirmation_survives_a_save_that_keeps_the_text_and_goes_when_the_text_changes()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();

        var recipe = await recipes.WithLinesAsync("survives", "1 Tbsp olive or canola oil");
        var line = recipe.IngredientGroups[0].Lines[0];
        var confirmed = (await ConfirmAsync(recipes, recipe, line.Id, new ConfirmIngredientLineViewModel(
            recipe.Version, Ingredient: "olive-oil"))).Value!;

        // The same text, moved and resaved: the person's reading stays.
        var kept = await recipes.SaveLinesAsync(confirmed, (null, "Salt"), (line.Id, line.Text));
        Assert.True(kept.Succeeded);
        var keptLine = kept.Value!.IngredientGroups[0].Lines.Single(each => each.Id == line.Id);
        Assert.Equal(ParseStatuses.Confirmed, keptLine.Parse.Status);
        Assert.Equal("olive-oil", keptLine.Parse.Structure!.Ingredient!.Key);

        // A changed text is a new line to the parser: the confirmation was of words that are no longer there.
        var changed = await recipes.SaveLinesAsync(kept.Value, (line.Id, "2 Tbsp olive oil"));
        var changedParse = changed.Value!.IngredientGroups[0].Lines[0].Parse;
        Assert.Equal(ParseStatuses.Parsed, changedParse.Status);
        Assert.Equal(ParseReasons.ParserVersion, changedParse.ParserVersion);
        Assert.Equal("2", changedParse.Structure!.Quantity!.Display);
    }

    [Fact]
    public async Task A_person_may_say_a_line_names_no_ingredient_and_that_is_a_confirmation_too()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var recipe = await recipes.WithLinesAsync("skewers", "8 6-inch wooden skewers");
        var line = recipe.IngredientGroups[0].Lines[0];

        var confirmed = await ConfirmAsync(recipes, recipe, line.Id, new ConfirmIngredientLineViewModel(
            recipe.Version, new RecipeQuantityViewModel(QuantityKinds.Amount, new RecipeRationalViewModel(8, 1)), Item: "6-inch wooden skewers"));

        var parse = confirmed.Value!.IngredientGroups[0].Lines[0].Parse;
        Assert.Equal(ParseStatuses.Confirmed, parse.Status);
        Assert.Null(parse.Structure!.Ingredient);
        Assert.Null(parse.Structure.Unit);
        Assert.False(parse.Structure.Optional);
    }

    [Fact]
    public async Task Every_problem_with_a_confirmation_is_answered_under_its_own_path_and_nothing_is_written()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();
        await recipes.ApplyIngredientAsync(Ingredient("lard", "lard", state: IngredientStates.Retired));

        var recipe = await recipes.WithLinesAsync("problems", "1 Tbsp lemon juice");
        var line = recipe.IngredientGroups[0].Lines[0];

        var refused = await ConfirmAsync(recipes, recipe, line.Id, new ConfirmIngredientLineViewModel(
            recipe.Version,
            new RecipeQuantityViewModel(QuantityKinds.Range, Low: new RecipeRationalViewModel(3, 1), High: new RecipeRationalViewModel(2, 1)),
            "teacup",
            new string('u', 51),
            "lard",
            new string('i', 201),
            new string('p', 201)));

        Assert.False(refused.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, refused.Error!.Code);
        Assert.Equal(
            ["ingredient", "item", "preparation", "quantity.high", "unit", "unitText"],
            refused.Error.FieldErrors!.Keys.Order(StringComparer.Ordinal));

        Assert.Equal(ParseStatuses.NeedsReview, (await recipes.LineRowAsync(line.Id)).ParseStatus);
    }

    [Theory]
    [InlineData(null, 1L, "quantity.kind")]
    [InlineData(QuantityKinds.Amount, 0L, "quantity.value")]
    [InlineData(QuantityKinds.Amount, 1_000_000_001L, "quantity.value")]
    [InlineData("lots", 1L, "quantity.kind")]
    public async Task A_quantity_that_is_not_one_is_refused_under_its_path(string? kind, long numerator, string path)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.WithLinesAsync("quantity", "1 Tbsp lemon juice");

        var refused = await ConfirmAsync(recipes, recipe, recipe.IngredientGroups[0].Lines[0].Id, new ConfirmIngredientLineViewModel(
            recipe.Version, new RecipeQuantityViewModel(kind, new RecipeRationalViewModel(numerator, 1))));

        Assert.Equal(RecipeErrorCodes.RecipeInvalid, refused.Error!.Code);
        Assert.Equal([path], refused.Error.FieldErrors!.Keys);
    }

    [Fact]
    public async Task An_ingredient_the_projection_has_not_heard_of_is_refused_rather_than_kept_unchecked()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.WithLinesAsync("unknown", "1 Tbsp lemon juice");

        var refused = await ConfirmAsync(recipes, recipe, recipe.IngredientGroups[0].Lines[0].Id, new ConfirmIngredientLineViewModel(
            recipe.Version, Ingredient: "lemon-juice"));

        Assert.Equal(["ingredient"], refused.Error!.FieldErrors!.Keys);
    }

    [Fact]
    public async Task A_confirmation_from_an_old_version_is_stale_and_one_for_another_recipe_s_line_is_not_found()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.WithLinesAsync("mine", "1 Tbsp lemon juice");
        var other = await recipes.WithLinesAsync("theirs", "1 Tbsp lime juice");

        var stale = await ConfirmAsync(recipes, recipe, recipe.IngredientGroups[0].Lines[0].Id, new ConfirmIngredientLineViewModel(recipe.Version - 1));
        Assert.Equal(RecipeErrorCodes.Stale, stale.Error!.Code);

        var foreign = await ConfirmAsync(recipes, recipe, other.IngredientGroups[0].Lines[0].Id, new ConfirmIngredientLineViewModel(recipe.Version));
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, foreign.Error!.Code);

        var missing = await recipes.Editor(facade => facade.ConfirmLineAsync(
            Guid.CreateVersion7(), recipe.IngredientGroups[0].Lines[0].Id, new ConfirmIngredientLineViewModel(1), None));
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, missing.Error!.Code);

        Assert.Equal(ParseStatuses.NeedsReview, (await recipes.LineRowAsync(other.IngredientGroups[0].Lines[0].Id)).ParseStatus);
    }

    [Fact]
    public async Task A_private_copy_s_line_is_no_one_s_to_confirm_from_the_editors_routes()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.WithLinesAsync("private", "1 Tbsp lemon juice");
        await recipes.ForceSourceAsync(recipe.Id, RecipeSources.Imported);

        var refused = await ConfirmAsync(recipes, recipe, recipe.IngredientGroups[0].Lines[0].Id, new ConfirmIngredientLineViewModel(recipe.Version));

        Assert.Equal(RecipeErrorCodes.RecipeNotFound, refused.Error!.Code);
    }

    // ---- The review queue ----------------------------------------------------------------------------------

    [Fact]
    public async Task The_queue_holds_every_line_waiting_for_a_person_oldest_first_a_page_at_a_time()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();

        var first = await recipes.WithLinesAsync("first", "1 Tbsp lemon juice", "Salt", "1 Tbsp lime juice");
        recipes.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        var second = await recipes.WithLinesAsync("second", "1 C fish fillets");

        var page = await recipes.Editor(facade => facade.ReviewQueueAsync(null, 2, None));
        Assert.True(page.Succeeded);

        // One save parsed both of the first recipe's: they share a time, and come before the later recipe's.
        Assert.Equal(["1 Tbsp lemon juice", "1 Tbsp lime juice"], page.Value!.Items.Select(item => item.Text).Order(StringComparer.Ordinal));
        Assert.All(page.Value.Items, item => Assert.Equal((first.Id, "first", first.Version), (item.RecipeId, item.RecipeSlug, item.RecipeVersion)));
        Assert.Equal([ParseReasons.NoIngredient], page.Value.Items[0].Parse.Reasons);
        Assert.NotNull(page.Value.NextCursor);

        var next = await recipes.Editor(facade => facade.ReviewQueueAsync(page.Value.NextCursor, 2, None));
        Assert.Equal(second.IngredientGroups[0].Lines[0].Id, Assert.Single(next.Value!.Items).LineId);
        Assert.Null(next.Value.NextCursor);
    }

    [Fact]
    public async Task A_private_copy_s_lines_are_never_in_the_staff_queue()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.WithLinesAsync("imported", "1 Tbsp lemon juice");
        await recipes.ForceSourceAsync(recipe.Id, RecipeSources.AiAdapted);

        var queue = await recipes.Editor(facade => facade.ReviewQueueAsync(null, null, None));

        Assert.Empty(queue.Value!.Items);
    }

    [Theory]
    [InlineData("not-a-cursor", null, "cursor")]
    [InlineData(null, 0, "limit")]
    [InlineData(null, 201, "limit")]
    public async Task A_queue_request_that_is_not_one_is_refused(string? cursor, int? limit, string field)
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var refused = await recipes.Editor(facade => facade.ReviewQueueAsync(cursor, limit, None));

        Assert.Equal([field], refused.Error!.FieldErrors!.Keys);
    }

    // ---- The ingredient projection -------------------------------------------------------------------------

    [Fact]
    public async Task An_ingredient_arrives_by_event_and_a_late_older_one_changes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var id = Guid.CreateVersion7();

        var delivered = await recipes.DeliverIngredientAsync(Ingredient("shallot", "shallot", "shallots", id: id, version: 2));
        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        var late = await recipes.DeliverIngredientAsync(Ingredient("shallot", "old shallot", id: id, version: 1));
        Assert.Equal(DeliveryKind.Completed, late.Kind);

        var row = Assert.Single(await recipes.IngredientRowsAsync());
        Assert.Equal((id, "shallot", 2), (row.Id, row.Key, row.Version));
        Assert.Equal(["shallot", "shallots"], row.Forms);
    }

    [Fact]
    public async Task A_change_replaces_an_ingredient_s_words_so_a_word_it_gave_up_matches_it_no_more()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var id = Guid.CreateVersion7();
        await recipes.ApplyIngredientAsync(Ingredient("green-onion", "green onion", synonyms: ["scallion"], id: id));
        await recipes.ApplyIngredientAsync(Ingredient("green-onion", "green onion", id: id, version: 2));

        var recipe = await recipes.WithLinesAsync("scallion", "2 scallion");

        Assert.Null(recipe.IngredientGroups[0].Lines[0].Parse.Structure!.Ingredient);
    }

    [Fact]
    public async Task A_merged_ingredient_is_shown_as_the_one_it_was_merged_into()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var spring = Guid.CreateVersion7();
        var green = Guid.CreateVersion7();
        await recipes.ApplyIngredientAsync(Ingredient("spring-onion", "spring onion", id: spring));
        await recipes.ApplyIngredientAsync(Ingredient("green-onion", "green onion", id: green));

        var recipe = await recipes.WithLinesAsync("merge", "2 spring onion");
        Assert.Equal("spring-onion", recipe.IngredientGroups[0].Lines[0].Parse.Structure!.Ingredient!.Key);

        // Catalog merges spring onion into green onion: the source has no words, the survivor gains them.
        await recipes.ApplyIngredientAsync(Ingredient("spring-onion", "spring onion", id: spring, version: 2,
            state: IngredientStates.Merged, mergedInto: green));
        await recipes.ApplyIngredientAsync(Ingredient("green-onion", "green onion", synonyms: ["spring onion"], id: green, version: 2));

        var read = await recipes.Editor(facade => facade.GetAsync(recipe.Id, None));
        Assert.Equal(new RecipeIngredientRefServiceModel("green-onion", "green onion"), read.Value!.IngredientGroups[0].Lines[0].Parse.Structure!.Ingredient);

        // And the line still stores the id it was parsed with, until a save parses it again.
        Assert.Equal(spring, (await recipes.LineRowAsync(recipe.IngredientGroups[0].Lines[0].Id)).IngredientId);
    }

    [Theory]
    [InlineData("", "active", 1, "a key or state")]
    [InlineData("onion", "active", 0, "no version")]
    [InlineData("onion", "", 1, "a key or state")]
    public async Task An_ingredient_that_cannot_be_projected_is_dead_lettered_with_its_reason(string key, string state, int version, string reason)
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var delivered = await recipes.DeliverIngredientAsync(new IngredientChangedV1(
            Guid.CreateVersion7(), key, state, null, version, [new IngredientNameV1(Locale, "onion", null)], []));

        Assert.Equal(DeliveryKind.DeadLettered, delivered.Kind);
        Assert.Contains(reason, delivered.Description, StringComparison.Ordinal);
        Assert.Empty(await recipes.IngredientRowsAsync());
    }

    [Fact]
    public async Task An_ingredient_whose_word_is_given_twice_is_dead_lettered()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var word = new IngredientWordV1(Locale, "onion", IngredientWordKinds.Name);

        var delivered = await recipes.DeliverIngredientAsync(new IngredientChangedV1(
            Guid.CreateVersion7(), "onion", IngredientStates.Active, null, 1, [new IngredientNameV1(Locale, "onion", null)], [word, word]));

        Assert.Equal(DeliveryKind.DeadLettered, delivered.Kind);
    }

    [Fact]
    public async Task The_backfill_follows_Catalog_s_pages_to_the_end_and_meets_a_delivery_without_undoing_it()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var onionId = Guid.CreateVersion7();

        foreach (var ingredient in new[]
        {
            Ingredient("apple", "apple", "apples"),
            Ingredient("butter", "butter"),
            Ingredient("carrot", "carrot", "carrots"),
            Ingredient("onion", "onion", "onions", id: onionId, version: 1),
            Ingredient("salt", "salt"),
        })
        {
            recipes.CatalogIngredients.Holds(ingredient);
        }

        // A newer onion has already been delivered: the backfill's older copy must not undo it.
        await recipes.ApplyIngredientAsync(Ingredient("onion", "onion", "onions", ["yellow onion"], id: onionId, version: 3));

        var changed = await recipes.BackfillIngredientsAsync();

        Assert.Equal(4, changed);
        Assert.Equal([null, "butter", "onion"], recipes.CatalogIngredients.PagesAskedFor);
        var rows = await recipes.IngredientRowsAsync();
        Assert.Equal(["apple", "butter", "carrot", "onion", "salt"], rows.Select(row => row.Key));
        Assert.Equal(3, rows.Single(row => row.Key == "onion").Version);

        // Run again, nothing is newer.
        Assert.Equal(0, await recipes.BackfillIngredientsAsync());
    }

    [Fact]
    public async Task A_backfill_that_cannot_reach_Catalog_throws_for_its_caller_to_retry_and_writes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        recipes.CatalogIngredients.Holds(Ingredient("salt", "salt"));
        recipes.CatalogIngredients.Failure = new HttpRequestException("Catalog is down.");

        await Assert.ThrowsAsync<HttpRequestException>(recipes.BackfillIngredientsAsync);
        Assert.Empty(await recipes.IngredientRowsAsync());
    }

    [Fact]
    public async Task Two_deliveries_of_one_ingredient_at_once_cannot_let_the_older_one_win()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var id = Guid.CreateVersion7();
        await recipes.ApplyIngredientAsync(Ingredient("chive", "chive", synonyms: ["old word"], id: id, version: 3));

        // Version 4 is read and staged; version 5 is read, staged and saved meanwhile; then version 4's save runs.
        var refused = await Record.ExceptionAsync(() => recipes.Host.InScopeAsync(async older =>
        {
            var olderContext = older.GetRequiredService<RecipesDbContext>();
            Assert.True((await older.GetRequiredService<IIngredientProjectionRepository>().StageAsync(
                IngredientUpdates.From(Ingredient("chive", "chive", synonyms: ["old word"], id: id, version: 4)), None)).Applied);

            await recipes.Host.InScopeAsync(async newer =>
            {
                Assert.True((await newer.GetRequiredService<IIngredientProjectionRepository>().StageAsync(
                    IngredientUpdates.From(Ingredient("chive", "chive", id: id, version: 5)), None)).Applied);
                await newer.GetRequiredService<RecipesDbContext>().SaveChangesAsync(None);
            });

            await olderContext.SaveChangesAsync(None);
        }));

        // The older write fails rather than overwrites: its message is delivered again, and the guard then skips it.
        Assert.IsType<DbUpdateConcurrencyException>(refused);
        var row = Assert.Single(await recipes.IngredientRowsAsync());
        Assert.Equal(5, row.Version);
        Assert.Equal(["chive"], row.Forms);

        Assert.Equal(IngredientApplication.AlreadyCurrent, await recipes.ApplyIngredientAsync(
            Ingredient("chive", "chive", synonyms: ["old word"], id: id, version: 4)));
    }

    // ---- The sweep -------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_sweep_parses_a_line_no_save_has_parsed_and_settles_a_waiting_one_with_a_new_word()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();

        var recipe = await recipes.WithLinesAsync("sweep", "2 cloves garlic", "1 Tbsp lemon juice");
        var (garlic, lemon) = (recipe.IngredientGroups[0].Lines[0].Id, recipe.IngredientGroups[0].Lines[1].Id);

        // As a line written before RP.1.8 is: no parse at all.
        await recipes.ForceLineAsync(garlic, line => (line.ParseStatus, line.IngredientId, line.ParserVersion) = (null, null, null));
        await recipes.ApplyIngredientAsync(Ingredient("lemon-juice", "lemon juice"));

        Assert.Equal(2, await recipes.SweepLinesAsync());

        var garlicRow = await recipes.LineRowAsync(garlic);
        var lemonRow = await recipes.LineRowAsync(lemon);
        Assert.Equal((ParseStatuses.Parsed, "2 cloves garlic"), (garlicRow.ParseStatus, garlicRow.Text));
        Assert.Equal(ParseStatuses.Parsed, lemonRow.ParseStatus);

        // Nothing is left to change, and the recipe's version never moved: a parse is derived, not an edit.
        Assert.Equal(0, await recipes.SweepLinesAsync());
        Assert.Equal(recipe.Version, (await recipes.Editor(facade => facade.GetAsync(recipe.Id, None))).Value!.Version);
    }

    [Fact]
    public async Task The_sweep_parses_again_what_an_older_grammar_parsed_and_never_touches_a_confirmation()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();

        var recipe = await recipes.WithLinesAsync("versions", "2 cloves garlic", "1 Tbsp lemon juice");
        var (garlic, lemon) = (recipe.IngredientGroups[0].Lines[0].Id, recipe.IngredientGroups[0].Lines[1].Id);

        await recipes.ForceLineAsync(garlic, line => (line.ParserVersion, line.IngredientId) = ("2026.11.0", null));
        var confirmed = await ConfirmAsync(recipes, recipe, lemon, new ConfirmIngredientLineViewModel(recipe.Version, Item: "lemon juice"));
        Assert.True(confirmed.Succeeded);
        await recipes.ApplyIngredientAsync(Ingredient("lemon-juice", "lemon juice"));

        Assert.Equal(1, await recipes.SweepLinesAsync());

        var garlicRow = await recipes.LineRowAsync(garlic);
        Assert.Equal(ParseReasons.ParserVersion, garlicRow.ParserVersion);
        Assert.NotNull(garlicRow.IngredientId);

        var lemonRow = await recipes.LineRowAsync(lemon);
        Assert.Equal(ParseStatuses.Confirmed, lemonRow.ParseStatus);
        Assert.Null(lemonRow.IngredientId);
    }

    [Fact]
    public async Task The_sweep_never_writes_over_a_line_whose_text_a_save_changed_after_it_was_read()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();
        var recipe = await recipes.WithLinesAsync("raced", "1 Tbsp lemon juice");
        var line = recipe.IngredientGroups[0].Lines[0];
        var stale = IngredientLineParser.Complete(IngredientLineGrammar.Read("1 Tbsp lemon juice"), new Dictionary<string, IReadOnlyList<WordHit>>());

        await recipes.SaveLinesAsync(recipe, (line.Id, "2 cloves garlic"));

        var written = await recipes.Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeRepository>()
            .WriteSweptParseAsync(line.Id, "1 Tbsp lemon juice", stale, recipes.Host.Clock.UtcNow, None));

        Assert.False(written);
        Assert.NotNull((await recipes.LineRowAsync(line.Id)).IngredientId);
    }

    [Fact]
    public async Task A_save_that_parses_a_waiting_line_the_same_way_leaves_its_place_in_the_queue()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.WithLinesAsync("place", "1 Tbsp lemon juice");
        var line = recipe.IngredientGroups[0].Lines[0];
        var before = (await recipes.LineRowAsync(line.Id)).ParsedAt;

        recipes.Host.Clock.Advance(TimeSpan.FromHours(1));
        var saved = await recipes.SaveLinesAsync(recipe, (line.Id, line.Text));
        Assert.True(saved.Succeeded);
        Assert.Equal(0, await recipes.SweepLinesAsync());

        Assert.Equal(before, (await recipes.LineRowAsync(line.Id)).ParsedAt);
    }

    // ---- The measured batch --------------------------------------------------------------------------------

    [Fact]
    public async Task A_yield_keeps_its_measured_batch_beside_its_wording_and_its_servings()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                Title: "Cookies",
                Yield: new RecipeYieldViewModel(
                    "About two dozen",
                    12,
                    new RecipeYieldBatchViewModel(
                        new RecipeQuantityViewModel(QuantityKinds.Range, Low: new RecipeRationalViewModel(22, 1), High: new RecipeRationalViewModel(26, 1)),
                        UnitText: "cookies"))),
            None));

        Assert.True(created.Succeeded, created.Error?.Code);
        var batch = created.Value!.Yield!.Batch!;
        Assert.Equal("22–26", batch.Quantity.Display);
        Assert.Equal((null, "cookies"), (batch.Unit, batch.UnitText));
        Assert.Equal(("About two dozen", 12), (created.Value.Yield.Text, created.Value.Yield.Servings));

        // A save that sends no batch clears it, as every fact is cleared (PC-126).
        var saved = await recipes.Editor(facade => facade.SaveAsync(
            created.Value.Id,
            new SaveRecipeViewModel(created.Value.Version, created.Value.Title, Yield: new RecipeYieldViewModel("About two dozen", 12)),
            None));
        Assert.Null(saved.Value!.Yield!.Batch);
    }

    [Fact]
    public async Task A_batch_in_a_vocabulary_unit_is_kept_with_its_key()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                Title: "Stock",
                Yield: new RecipeYieldViewModel(Batch: new RecipeYieldBatchViewModel(
                    new RecipeQuantityViewModel(QuantityKinds.Amount, new RecipeRationalViewModel(6, 4)), "quart", "quarts"))),
            None));

        Assert.True(created.Succeeded, created.Error?.Code);
        var batch = created.Value!.Yield!.Batch!;
        Assert.Equal(new RecipeRationalServiceModel(3, 2), batch.Quantity.Value);
        Assert.Equal("1 1/2", batch.Quantity.Display);
        Assert.Equal(("quart", "quarts"), (batch.Unit, batch.UnitText));
    }

    [Fact]
    public async Task A_batch_that_is_not_one_is_refused_with_every_problem_and_nothing_is_written()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var refused = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                Title: "Broken",
                Yield: new RecipeYieldViewModel(Batch: new RecipeYieldBatchViewModel(
                    new RecipeQuantityViewModel(QuantityKinds.ToTaste), "loaf", new string('l', 51)))),
            None));

        Assert.Equal(RecipeErrorCodes.RecipeInvalid, refused.Error!.Code);
        Assert.Equal(
            ["yield.batch.quantity.kind", "yield.batch.unit", "yield.batch.unitText"],
            refused.Error.FieldErrors!.Keys.Order(StringComparer.Ordinal));

        var noAmount = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(Title: "No amount", Yield: new RecipeYieldViewModel(Batch: new RecipeYieldBatchViewModel(UnitText: "loaves"))),
            None));
        Assert.Equal(["yield.batch.quantity"], noAmount.Error!.FieldErrors!.Keys);

        Assert.Equal(0, await recipes.RecipeCountAsync());
    }

    private static Task<BuildingBlocks.Results.OperationResult<AdminRecipeServiceModel>> ConfirmAsync(
        RecipesHost recipes, AdminRecipeServiceModel recipe, Guid lineId, ConfirmIngredientLineViewModel input) =>
        recipes.Editor(facade => facade.ConfirmLineAsync(recipe.Id, lineId, input, None));
}
