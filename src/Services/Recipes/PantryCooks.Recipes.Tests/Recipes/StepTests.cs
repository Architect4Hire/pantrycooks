using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// A recipe's ingredient lines and its ordered steps, with their photographs, their timers and the references
/// between them (RC-04, RP.1.4): that the order and the numbering are the server's, that a step's picture is held
/// to the photo pipeline exactly as the recipe's own is, and that a reference to a line that goes is dropped and
/// reported rather than left dangling.
/// </summary>
public class StepTests
{
    [Fact]
    public async Task A_recipe_is_created_with_the_lines_and_steps_in_its_groups()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "Lasagne",
                IngredientGroups:
                [
                    new RecipeIngredientGroupViewModel(Name: "For the ragù", Lines:
                    [
                        new RecipeIngredientLineViewModel(Text: "500g beef mince"),
                        new RecipeIngredientLineViewModel(Text: "2 tbsp tomato purée"),
                    ]),
                    new RecipeIngredientGroupViewModel(Name: "To assemble", Lines:
                        [new RecipeIngredientLineViewModel(Text: "250g lasagne sheets")]),
                ],
                StepGroups:
                [
                    new RecipeStepGroupViewModel(Name: "Make the ragù", Steps:
                    [
                        new RecipeStepViewModel(Text: "Brown the mince.", TimerSeconds: 600),
                        new RecipeStepViewModel(Text: "Add the purée and simmer."),
                    ]),
                ]),
            CancellationToken.None));

        Assert.True(created.Succeeded, created.Error?.Code);
        var recipe = created.Value!;

        Assert.Equal(
            ["500g beef mince", "2 tbsp tomato purée"],
            recipe.IngredientGroups[0].Lines.Select(line => line.Text));

        Assert.Equal(["250g lasagne sheets"], recipe.IngredientGroups[1].Lines.Select(line => line.Text));
        Assert.Equal(["Brown the mince.", "Add the purée and simmer."], recipe.StepGroups[0].Steps.Select(step => step.Text));
        Assert.Equal(600, recipe.StepGroups[0].Steps[0].TimerSeconds);
        Assert.Null(recipe.StepGroups[0].Steps[1].TimerSeconds);

        // Contiguous from 1 within each group, and the group each belongs to is the one it was sent in.
        var lines = await recipes.LineRowsAsync(recipe.Id);
        Assert.Equal([1, 2, 1], lines.OrderBy(line => line.GroupId == recipe.IngredientGroups[1].Id).Select(line => line.Position));
        Assert.Equal([1, 2], (await recipes.StepRowsAsync(recipe.Id)).Select(step => step.Position));
    }

    [Fact]
    public async Task A_step_is_numbered_across_the_whole_method_and_not_within_its_group()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Lasagne", "lasagne", stepGroups: ["Make the sauces", "Build it"]);

        var saved = await recipes.SaveGroupsAsync(recipe, stepGroups:
        [
            new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, "Make the sauces", Steps:
            [
                new RecipeStepViewModel(Text: "Brown the mince."),
                new RecipeStepViewModel(Text: "Make the béchamel."),
            ]),
            new RecipeStepGroupViewModel(recipe.StepGroups[1].Id, "Build it", Steps:
            [
                new RecipeStepViewModel(Text: "Layer it up."),
                new RecipeStepViewModel(Text: "Bake it."),
            ]),
        ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);

        // 1 to n across the heading, not 1, 2 then 1, 2 again: a cook following "step 3" and an app reading "step
        // 3" aloud must mean the same step, so the server counts and the page prints (PC-117).
        Assert.Equal([1, 2], saved.Value!.StepGroups[0].Steps.Select(step => step.Number));
        Assert.Equal([3, 4], saved.Value.StepGroups[1].Steps.Select(step => step.Number));

        var read = await recipes.Public(facade => facade.GetBySlugAsync("lasagne", CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);
        Assert.Equal([1, 2, 3, 4], read.Value!.StepGroups.SelectMany(group => group.Steps).Select(step => step.Number));

        // The number is not stored: it is a fact about where the step sits, so each row knows only its position
        // within its own group, and both groups start again at 1.
        Assert.Equal(
            [[1, 2], [1, 2]],
            (await recipes.StepRowsAsync(recipe.Id))
                .GroupBy(step => step.GroupId)
                .Select(group => group.Select(step => step.Position).Order().ToArray()));
    }

    [Fact]
    public async Task A_line_keeps_its_id_through_a_rename_and_a_move_to_another_group()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Lasagne", ingredientGroups: ["Ragù", "To assemble"]);

        var withLines = await recipes.SaveGroupsAsync(recipe, ingredientGroups:
        [
            new RecipeIngredientGroupViewModel(recipe.IngredientGroups[0].Id, "Ragù", Lines:
            [
                new RecipeIngredientLineViewModel(Text: "500g beef mince"),
                new RecipeIngredientLineViewModel(Text: "1 onion"),
            ]),
            new RecipeIngredientGroupViewModel(recipe.IngredientGroups[1].Id, "To assemble"),
        ]);

        Assert.True(withLines.Succeeded, withLines.Error?.Code);
        var before = withLines.Value!.IngredientGroups[0].Lines;

        // The second line moves to the other group and the first is renamed: both keep their ids, which is what a
        // step's reference and a shopping list's provenance will be written against.
        var moved = await recipes.SaveGroupsAsync(withLines.Value, ingredientGroups:
        [
            new RecipeIngredientGroupViewModel(recipe.IngredientGroups[0].Id, "For the ragù", Lines:
                [new RecipeIngredientLineViewModel(before[0].Id, "600g beef mince")]),
            new RecipeIngredientGroupViewModel(recipe.IngredientGroups[1].Id, "To assemble", Lines:
                [new RecipeIngredientLineViewModel(before[1].Id, "1 onion")]),
        ]);

        Assert.True(moved.Succeeded, moved.Error?.Code);

        Assert.Equal(before[0].Id, Assert.Single(moved.Value!.IngredientGroups[0].Lines).Id);
        Assert.Equal("600g beef mince", moved.Value.IngredientGroups[0].Lines[0].Text);
        Assert.Equal(before[1].Id, Assert.Single(moved.Value.IngredientGroups[1].Lines).Id);

        var rows = await recipes.LineRowsAsync(recipe.Id);
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.Equal(1, row.Position));
        Assert.Equal(recipe.IngredientGroups[1].Id, rows.Single(row => row.Id == before[1].Id).GroupId);
    }

    [Fact]
    public async Task A_line_moves_into_a_group_the_same_save_creates()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Lasagne");
        var withLines = await WithLinesAsync(recipes, recipe, "500g beef mince", "250g lasagne sheets");
        var lines = withLines.IngredientGroups[0].Lines;

        // The group the line moves into has no id yet: it is inserted by this same save, and the line's foreign key
        // names it. One transaction, so the rows go in in dependency order; the line keeps its own id either way.
        var saved = await recipes.SaveGroupsAsync(withLines, ingredientGroups:
        [
            new RecipeIngredientGroupViewModel(withLines.IngredientGroups[0].Id, "For the ragù", Lines:
                [new RecipeIngredientLineViewModel(lines[0].Id, lines[0].Text)]),
            new RecipeIngredientGroupViewModel(Name: "To assemble", Lines:
                [new RecipeIngredientLineViewModel(lines[1].Id, lines[1].Text)]),
        ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);

        var created = saved.Value!.IngredientGroups[1];
        Assert.Equal("To assemble", created.Name);
        Assert.Equal(lines[1].Id, Assert.Single(created.Lines).Id);
        Assert.Equal(created.Id, (await recipes.LineRowsAsync(recipe.Id)).Single(row => row.Id == lines[1].Id).GroupId);
    }

    [Fact]
    public async Task A_reorder_within_a_group_keeps_every_line_and_step_and_rewrites_the_positions()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake", "traybake");

        var withLines = await WithLinesAsync(recipes, recipe, "6 chicken thighs", "2 peppers", "1 lemon");
        var lines = withLines.IngredientGroups[0].Lines;

        var withSteps = await recipes.SaveGroupsAsync(withLines, stepGroups:
        [
            new RecipeStepGroupViewModel(withLines.StepGroups[0].Id, Steps:
            [
                new RecipeStepViewModel(Text: "Trim the thighs."),
                new RecipeStepViewModel(Text: "Slice the peppers."),
                new RecipeStepViewModel(Text: "Roast it all."),
            ]),
        ]);

        Assert.True(withSteps.Succeeded, withSteps.Error?.Code);
        var steps = withSteps.Value!.StepGroups[0].Steps;

        // The same rows in a different order, in both kinds at once: every id survives and the positions are
        // rewritten, which is the whole of what the non-unique position index gives up (PC-112).
        var saved = await recipes.SaveGroupsAsync(
            withSteps.Value,
            ingredientGroups:
            [
                new RecipeIngredientGroupViewModel(withLines.IngredientGroups[0].Id, Lines:
                [
                    new RecipeIngredientLineViewModel(lines[2].Id, lines[2].Text),
                    new RecipeIngredientLineViewModel(lines[0].Id, lines[0].Text),
                    new RecipeIngredientLineViewModel(lines[1].Id, lines[1].Text),
                ]),
            ],
            stepGroups:
            [
                new RecipeStepGroupViewModel(withLines.StepGroups[0].Id, Steps:
                [
                    new RecipeStepViewModel(steps[1].Id, steps[1].Text),
                    new RecipeStepViewModel(steps[0].Id, steps[0].Text),
                    new RecipeStepViewModel(steps[2].Id, steps[2].Text),
                ]),
            ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);

        Assert.Equal(
            [lines[2].Id, lines[0].Id, lines[1].Id],
            saved.Value!.IngredientGroups[0].Lines.Select(line => line.Id));

        Assert.Equal(
            [steps[1].Id, steps[0].Id, steps[2].Id],
            saved.Value.StepGroups[0].Steps.Select(step => step.Id));

        // Numbered by where they now sit, not by when they were written.
        Assert.Equal([1, 2, 3], saved.Value.StepGroups[0].Steps.Select(step => step.Number));
        Assert.Equal([1, 2, 3], (await recipes.LineRowsAsync(recipe.Id)).Select(row => row.Position));
        Assert.Equal([1, 2, 3], (await recipes.StepRowsAsync(recipe.Id)).Select(row => row.Position));
    }

    [Fact]
    public async Task A_step_moves_between_groups_and_keeps_its_id_and_its_references()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Lasagne", stepGroups: ["Make it", "Bake it"]);
        var withLines = await WithLinesAsync(recipes, recipe, "500g beef mince");
        var line = withLines.IngredientGroups[0].Lines[0].Id;

        var withStep = await recipes.SaveGroupsAsync(withLines, stepGroups:
        [
            new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, "Make it", Steps:
                [new RecipeStepViewModel(Text: "Brown the mince.", IngredientLineIds: [line])]),
            new RecipeStepGroupViewModel(recipe.StepGroups[1].Id, "Bake it"),
        ]);

        Assert.True(withStep.Succeeded, withStep.Error?.Code);
        var stepId = withStep.Value!.StepGroups[0].Steps[0].Id;

        var moved = await recipes.SaveGroupsAsync(withStep.Value, stepGroups:
        [
            new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, "Make it"),
            new RecipeStepGroupViewModel(recipe.StepGroups[1].Id, "Bake it", Steps:
                [new RecipeStepViewModel(stepId, "Brown the mince.", IngredientLineIds: [line])]),
        ]);

        Assert.True(moved.Succeeded, moved.Error?.Code);
        Assert.Empty(moved.Value!.StepGroups[0].Steps);

        var step = Assert.Single(moved.Value.StepGroups[1].Steps);
        Assert.Equal(stepId, step.Id);
        Assert.Equal([line], step.IngredientLineIds);

        // It is still step 1, because it is the only step: the number is where it sits, not what it is (PC-117).
        Assert.Equal(1, step.Number);
        Assert.Equal(recipe.StepGroups[1].Id, Assert.Single(await recipes.StepRowsAsync(recipe.Id)).GroupId);
        Assert.Equal([line], (await recipes.ReferenceRowsAsync()).Select(row => row.LineId));
    }

    [Fact]
    public async Task A_line_the_save_does_not_name_is_removed_and_the_rest_close_up()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");

        var withLines = await WithLinesAsync(recipes, recipe, "500g chicken thighs", "2 peppers", "1 lemon");
        var lines = withLines.IngredientGroups[0].Lines;

        var saved = await recipes.SaveGroupsAsync(withLines, ingredientGroups:
        [
            new RecipeIngredientGroupViewModel(withLines.IngredientGroups[0].Id, Lines:
            [
                new RecipeIngredientLineViewModel(lines[0].Id, lines[0].Text),
                new RecipeIngredientLineViewModel(lines[2].Id, lines[2].Text),
            ]),
        ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Equal([lines[0].Id, lines[2].Id], saved.Value!.IngredientGroups[0].Lines.Select(line => line.Id));
        Assert.Equal([1, 2], (await recipes.LineRowsAsync(recipe.Id)).Select(row => row.Position));
    }

    [Fact]
    public async Task A_step_references_the_lines_it_uses_in_the_order_they_were_named()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake", "traybake");

        var withLines = await WithLinesAsync(recipes, recipe, "500g chicken thighs", "2 peppers", "1 lemon");
        var lines = withLines.IngredientGroups[0].Lines;

        var saved = await recipes.SaveGroupsAsync(withLines, stepGroups:
        [
            new RecipeStepGroupViewModel(withLines.StepGroups[0].Id, Steps:
            [
                new RecipeStepViewModel(
                    Text: "Toss the chicken with the lemon.",
                    IngredientLineIds: [lines[2].Id, lines[0].Id]),
            ]),
        ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Empty(saved.Value!.Warnings);

        var step = Assert.Single(saved.Value.StepGroups[0].Steps);
        Assert.Equal([lines[2].Id, lines[0].Id], step.IngredientLineIds);

        // The public read carries them too, so a page can highlight the lines a step uses without working it out.
        var read = await recipes.Public(facade => facade.GetBySlugAsync("traybake", CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);
        Assert.Equal([lines[2].Id, lines[0].Id], Assert.Single(read.Value!.StepGroups[0].Steps).IngredientLineIds);
    }

    [Fact]
    public async Task A_reference_to_a_line_the_save_removes_is_dropped_with_a_warning()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");

        var withLines = await WithLinesAsync(recipes, recipe, "500g chicken thighs", "1 lemon");
        var lines = withLines.IngredientGroups[0].Lines;
        var withStep = await WithStepAsync(recipes, withLines, "Toss them together.", [lines[0].Id, lines[1].Id]);

        // The lemon goes, and the step that used it is sent unchanged — references and all, as an editors' screen
        // that has not noticed would send it. RP.1.4's restriction: dropped with a warning, never left dangling.
        var saved = await recipes.SaveGroupsAsync(
            withStep,
            ingredientGroups:
            [
                new RecipeIngredientGroupViewModel(withStep.IngredientGroups[0].Id, Lines:
                    [new RecipeIngredientLineViewModel(lines[0].Id, lines[0].Text)]),
            ],
            stepGroups:
            [
                new RecipeStepGroupViewModel(withStep.StepGroups[0].Id, Steps:
                [
                    new RecipeStepViewModel(
                        withStep.StepGroups[0].Steps[0].Id,
                        "Toss them together.",
                        IngredientLineIds: [lines[0].Id, lines[1].Id]),
                ]),
            ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);

        var warning = Assert.Single(saved.Value!.Warnings);
        Assert.Equal("stepGroups[0].steps[0].ingredientLineIds", warning.Path);
        Assert.Contains("dropped", warning.Message, StringComparison.Ordinal);

        // The step kept the reference it could and lost the one it could not, and no row survives either way.
        Assert.Equal([lines[0].Id], Assert.Single(saved.Value.StepGroups[0].Steps).IngredientLineIds);
        Assert.Equal([lines[0].Id], (await recipes.ReferenceRowsAsync()).Select(row => row.LineId));
    }

    [Fact]
    public async Task Removing_a_line_without_touching_the_steps_still_drops_the_reference_and_says_so()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");

        var withLines = await WithLinesAsync(recipes, recipe, "500g chicken thighs", "1 lemon");
        var lines = withLines.IngredientGroups[0].Lines;
        var withStep = await WithStepAsync(recipes, withLines, "Toss them together.", [lines[0].Id, lines[1].Id]);

        // Only the ingredients are sent. The steps are left exactly as they are (PC-116) — but the reference rows
        // of a line that is going cannot be, so they go and the editor is told under the field they changed.
        var saved = await recipes.SaveGroupsAsync(withStep, ingredientGroups:
        [
            new RecipeIngredientGroupViewModel(withStep.IngredientGroups[0].Id, Lines:
                [new RecipeIngredientLineViewModel(lines[0].Id, lines[0].Text)]),
        ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);

        var warning = Assert.Single(saved.Value!.Warnings);
        Assert.Equal("ingredientGroups", warning.Path);

        Assert.Equal(withStep.StepGroups[0].Steps[0].Id, Assert.Single(saved.Value.StepGroups[0].Steps).Id);
        Assert.Equal([lines[0].Id], Assert.Single(saved.Value.StepGroups[0].Steps).IngredientLineIds);
        Assert.Equal([lines[0].Id], (await recipes.ReferenceRowsAsync()).Select(row => row.LineId));
    }

    [Fact]
    public async Task Clearing_the_grouping_takes_every_line_and_every_reference_with_it()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");

        var withLines = await WithLinesAsync(recipes, recipe, "500g chicken thighs", "1 lemon");
        var lines = withLines.IngredientGroups[0].Lines;
        var withStep = await WithStepAsync(recipes, withLines, "Toss them together.", [lines[0].Id, lines[1].Id]);

        var saved = await recipes.SaveGroupsAsync(withStep, ingredientGroups: []);

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Empty(Assert.Single(saved.Value!.IngredientGroups).Lines);
        Assert.Equal(0, await recipes.LineCountAsync());
        Assert.Empty(await recipes.ReferenceRowsAsync());

        // The step itself is untouched — nobody asked for it to go — and it now uses nothing.
        Assert.Empty(Assert.Single(saved.Value.StepGroups[0].Steps).IngredientLineIds);
    }

    [Fact]
    public async Task Deleting_a_group_deletes_its_lines_and_every_reference_to_them()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Lasagne", ingredientGroups: ["Ragù", "To assemble"]);

        var withLines = await recipes.SaveGroupsAsync(recipe, ingredientGroups:
        [
            new RecipeIngredientGroupViewModel(recipe.IngredientGroups[0].Id, "Ragù", Lines:
                [new RecipeIngredientLineViewModel(Text: "500g beef mince")]),
            new RecipeIngredientGroupViewModel(recipe.IngredientGroups[1].Id, "To assemble", Lines:
                [new RecipeIngredientLineViewModel(Text: "250g lasagne sheets")]),
        ]);

        Assert.True(withLines.Succeeded, withLines.Error?.Code);
        var sheets = withLines.Value!.IngredientGroups[1].Lines[0].Id;
        var withStep = await WithStepAsync(recipes, withLines.Value, "Layer the sheets.", [sheets]);

        var saved = await recipes.SaveGroupsAsync(withStep, ingredientGroups:
        [
            new RecipeIngredientGroupViewModel(withStep.IngredientGroups[0].Id, "Ragù", Lines:
                [new RecipeIngredientLineViewModel(withStep.IngredientGroups[0].Lines[0].Id, "500g beef mince")]),
        ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Single(saved.Value!.Warnings);
        Assert.Equal(1, await recipes.LineCountAsync());
        Assert.Empty(await recipes.ReferenceRowsAsync());
    }

    [Fact]
    public async Task A_reference_to_a_line_of_another_recipe_is_refused_under_its_step()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var theirs = await WithLinesAsync(
            recipes, await recipes.PublishedAsync("Lasagne", "lasagne"), "500g beef mince");

        var mine = await recipes.PublishedAsync("Traybake", "traybake");

        var saved = await recipes.SaveGroupsAsync(mine, stepGroups:
        [
            new RecipeStepGroupViewModel(mine.StepGroups[0].Id, Steps:
            [
                new RecipeStepViewModel(
                    Text: "Brown the mince.",
                    IngredientLineIds: [theirs.IngredientGroups[0].Lines[0].Id]),
            ]),
        ]);

        // Not a dropped reference: a line that is not this recipe's was never there to remove. Anything that really
        // deleted one would have moved the recipe's version first, so this is a caller's mistake (PC-114).
        Assert.False(saved.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, saved.Error!.Code);
        Assert.Contains("stepGroups[0].steps[0].ingredientLineIds", saved.Error.FieldErrors.Keys, StringComparer.Ordinal);
        Assert.Equal(0, await recipes.StepCountAsync());
    }

    [Fact]
    public async Task A_step_cannot_reference_a_line_created_in_the_same_request()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");

        // PC-120: a new line has no id until it is written, so there is nothing for the step to name. An id the
        // caller invented is not this recipe's line and is refused as one.
        var invented = Guid.CreateVersion7();

        var saved = await recipes.SaveGroupsAsync(
            recipe,
            ingredientGroups:
            [
                new RecipeIngredientGroupViewModel(recipe.IngredientGroups[0].Id, Lines:
                    [new RecipeIngredientLineViewModel(Text: "1 lemon")]),
            ],
            stepGroups:
            [
                new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, Steps:
                    [new RecipeStepViewModel(Text: "Squeeze the lemon.", IngredientLineIds: [invented])]),
            ]);

        Assert.False(saved.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, saved.Error!.Code);
        Assert.Equal(0, await recipes.LineCountAsync());
    }

    [Fact]
    public async Task One_step_may_not_name_one_line_twice()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var withLines = await WithLinesAsync(recipes, await recipes.PublishedAsync("Traybake"), "1 lemon");
        var line = withLines.IngredientGroups[0].Lines[0].Id;

        var saved = await recipes.SaveGroupsAsync(withLines, stepGroups:
        [
            new RecipeStepGroupViewModel(withLines.StepGroups[0].Id, Steps:
                [new RecipeStepViewModel(Text: "Squeeze it.", IngredientLineIds: [line, line])]),
        ]);

        Assert.False(saved.Succeeded);
        Assert.Contains("stepGroups[0].steps[0].ingredientLineIds", saved.Error!.FieldErrors.Keys, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(RecipeStepLimits.MaxTimerSeconds + 1)]
    public async Task A_timer_outside_its_bounds_is_refused_under_its_own_path(int seconds)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");

        var saved = await recipes.SaveGroupsAsync(recipe, stepGroups:
        [
            new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, Steps:
                [new RecipeStepViewModel(Text: "Rest it.", TimerSeconds: seconds)]),
        ]);

        Assert.False(saved.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, saved.Error!.Code);
        Assert.Contains("stepGroups[0].steps[0].timerSeconds", saved.Error.FieldErrors.Keys, StringComparer.Ordinal);
        Assert.Equal(0, await recipes.StepCountAsync());
    }

    [Theory]
    [InlineData(RecipeStepLimits.MinTimerSeconds)]
    [InlineData(RecipeStepLimits.MaxTimerSeconds)]
    public async Task The_timer_bounds_themselves_are_allowed(int seconds)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");

        var saved = await recipes.SaveGroupsAsync(recipe, stepGroups:
        [
            new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, Steps:
                [new RecipeStepViewModel(Text: "Rest it.", TimerSeconds: seconds)]),
        ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Equal(seconds, Assert.Single(saved.Value!.StepGroups[0].Steps).TimerSeconds);
    }

    [Fact]
    public async Task A_step_shows_a_ready_recipe_photograph_with_the_srcset_a_page_writes()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake", "traybake");
        var assetId = await recipes.ReadyPictureAsync("The tray going into the oven.");

        var saved = await recipes.SaveGroupsAsync(recipe, stepGroups:
        [
            new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, Steps:
                [new RecipeStepViewModel(Text: "Roast it.", PictureAssetId: assetId)]),
        ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);

        var read = await recipes.Public(facade => facade.GetBySlugAsync("traybake", CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);

        var picture = Assert.Single(read.Value!.StepGroups[0].Steps).Picture;
        Assert.NotNull(picture);
        Assert.Equal(assetId, picture.AssetId);
        Assert.Equal("The tray going into the oven.", picture.AltText);

        // The same shape as the recipe's own pictures, from the same projection: nothing special for a step.
        Assert.Equal(["avif", "webp", "jpeg"], picture.Sources.Select(source => source.Format));
        Assert.Contains("w", picture.Sources[0].Srcset, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_steps_picture_is_held_to_the_photo_pipeline_like_the_recipes_own()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");

        var unknown = await recipes.SaveGroupsAsync(recipe, stepGroups:
        [
            new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, Steps:
                [new RecipeStepViewModel(Text: "Roast it.", PictureAssetId: Guid.CreateVersion7())]),
        ]);

        Assert.False(unknown.Succeeded);
        Assert.Equal(RecipeErrorCodes.PictureNotReady, unknown.Error!.Code);
        Assert.Contains("stepGroups[0].steps[0].pictureAssetId", unknown.Error.FieldErrors.Keys, StringComparer.Ordinal);

        var profile = await recipes.ReadyPictureAsync(purpose: MediaPurposes.ProfilePhoto);

        var wrong = await recipes.SaveGroupsAsync(recipe, stepGroups:
        [
            new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, Steps:
                [new RecipeStepViewModel(Text: "Roast it.", PictureAssetId: profile)]),
        ]);

        Assert.False(wrong.Succeeded);
        Assert.Equal(RecipeErrorCodes.PictureNotARecipePhoto, wrong.Error!.Code);
        Assert.Contains("stepGroups[0].steps[0].pictureAssetId", wrong.Error.FieldErrors.Keys, StringComparer.Ordinal);
        Assert.Equal(0, await recipes.StepCountAsync());
    }

    [Fact]
    public async Task An_erased_accounts_photograph_comes_off_the_step_that_showed_it()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");
        var account = Guid.CreateVersion7();
        var assetId = await recipes.ReadyPictureAsync(ownerAccountId: account);

        var saved = await recipes.SaveGroupsAsync(recipe, stepGroups:
        [
            new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, Steps:
                [new RecipeStepViewModel(Text: "Roast it.", PictureAssetId: assetId)]),
        ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);

        Assert.Equal(1, await recipes.EraseAsync(account));

        // The step keeps its words and loses its picture, rather than pointing at bytes Media has deleted (PC-119).
        var step = Assert.Single(await recipes.StepRowsAsync(recipe.Id));
        Assert.Null(step.PictureAssetId);
        Assert.Equal("Roast it.", step.Text);

        // And the recipe moved on, so an editor holding the old version is told to read it again.
        var after = await recipes.Editor(facade => facade.GetAsync(recipe.Id, CancellationToken.None));
        Assert.True(after.Value!.Version > saved.Value!.Version);
    }

    [Fact]
    public async Task A_line_and_a_step_each_need_their_words()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");

        var saved = await recipes.SaveGroupsAsync(
            recipe,
            ingredientGroups:
            [
                new RecipeIngredientGroupViewModel(recipe.IngredientGroups[0].Id, Lines:
                    [new RecipeIngredientLineViewModel(Text: "   ")]),
            ],
            stepGroups:
            [
                new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, Steps:
                    [new RecipeStepViewModel(Text: null)]),
            ]);

        Assert.False(saved.Succeeded);

        // Both at once, each under its own path, as two mis-typed headings already are.
        Assert.Equal(
            ["ingredientGroups[0].lines[0].text", "stepGroups[0].steps[0].text"],
            saved.Error!.FieldErrors.Keys.OrderBy(key => key, StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_null_in_a_line_or_step_list_is_refused_rather_than_taken_for_an_empty_one()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");

        var saved = await recipes.SaveGroupsAsync(
            recipe,
            ingredientGroups:
            [
                new RecipeIngredientGroupViewModel(recipe.IngredientGroups[0].Id, Lines: [null]),
            ],
            stepGroups:
            [
                new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, Steps: [null]),
            ]);

        Assert.False(saved.Succeeded);
        Assert.Equal(
            ["ingredientGroups[0].lines[0]", "stepGroups[0].steps[0]"],
            saved.Error!.FieldErrors.Keys.OrderBy(key => key, StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("ingredientGroups")]
    [InlineData("stepGroups")]
    public async Task Words_longer_than_the_column_that_holds_them_are_refused(string field)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");

        var saved = await recipes.SaveGroupsAsync(
            recipe,
            ingredientGroups: field == "ingredientGroups"
                ?
                [
                    new RecipeIngredientGroupViewModel(recipe.IngredientGroups[0].Id, Lines:
                    [
                        new RecipeIngredientLineViewModel(
                            Text: new string('a', RecipeLengths.IngredientLineText + 1)),
                    ]),
                ]
                : null,
            stepGroups: field == "stepGroups"
                ?
                [
                    new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, Steps:
                        [new RecipeStepViewModel(Text: new string('a', RecipeLengths.StepText + 1))]),
                ]
                : null);

        Assert.False(saved.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, saved.Error!.Code);
        Assert.Contains(
            field == "ingredientGroups" ? "ingredientGroups[0].lines[0].text" : "stepGroups[0].steps[0].text",
            saved.Error.FieldErrors.Keys,
            StringComparer.Ordinal);
    }

    [Fact]
    public async Task More_lines_or_steps_than_a_recipe_may_have_are_refused()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");

        var saved = await recipes.SaveGroupsAsync(
            recipe,
            ingredientGroups:
            [
                new RecipeIngredientGroupViewModel(recipe.IngredientGroups[0].Id, Lines:
                [
                    .. Enumerable.Range(1, RecipeStepLimits.MaxLines + 1)
                        .Select(number => new RecipeIngredientLineViewModel(Text: $"{number} eggs")),
                ]),
            ],
            stepGroups:
            [
                new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, Steps:
                [
                    .. Enumerable.Range(1, RecipeStepLimits.MaxSteps + 1)
                        .Select(number => new RecipeStepViewModel(Text: $"Do thing {number}.")),
                ]),
            ]);

        Assert.False(saved.Succeeded);
        Assert.Equal(
            ["ingredientGroups", "stepGroups"],
            saved.Error!.FieldErrors.Keys.OrderBy(key => key, StringComparer.Ordinal));

        Assert.Equal(0, await recipes.LineCountAsync());
        Assert.Equal(0, await recipes.StepCountAsync());
    }

    [Fact]
    public async Task A_refused_save_writes_no_line_no_step_and_no_reference()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");

        var withLines = await WithLinesAsync(recipes, recipe, "500g chicken thighs", "1 lemon");
        var lines = withLines.IngredientGroups[0].Lines;

        // The first group is fine and the second step is not: nothing of either is kept.
        var saved = await recipes.SaveGroupsAsync(withLines, stepGroups:
        [
            new RecipeStepGroupViewModel(withLines.StepGroups[0].Id, Steps:
            [
                new RecipeStepViewModel(Text: "Toss them.", IngredientLineIds: [lines[0].Id]),
                new RecipeStepViewModel(Text: "Roast them.", TimerSeconds: -1),
            ]),
        ]);

        Assert.False(saved.Succeeded);
        Assert.Equal(0, await recipes.StepCountAsync());
        Assert.Empty(await recipes.ReferenceRowsAsync());

        // Not the version either, so the editor's next save from the version they hold still works.
        var after = await recipes.Editor(facade => facade.GetAsync(recipe.Id, CancellationToken.None));
        Assert.Equal(withLines.Version, after.Value!.Version);
        Assert.Equal(2, after.Value.IngredientGroups[0].Lines.Count);
    }

    [Fact]
    public async Task A_save_from_an_older_version_writes_no_line_and_no_step()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");

        var first = await WithLinesAsync(recipes, recipe, "500g chicken thighs");

        var second = await recipes.SaveGroupsAsync(
            recipe,
            ingredientGroups:
            [
                new RecipeIngredientGroupViewModel(recipe.IngredientGroups[0].Id, Lines:
                    [new RecipeIngredientLineViewModel(Text: "2 peppers")]),
            ],
            version: recipe.Version);

        Assert.False(second.Succeeded);
        Assert.Equal(RecipeErrorCodes.Stale, second.Error!.Code);

        Assert.Equal(
            first.IngredientGroups[0].Lines.Select(line => line.Text),
            (await recipes.LineRowsAsync(recipe.Id)).Select(row => row.Text));
    }

    [Fact]
    public async Task A_read_carries_no_warning_however_the_save_before_it_went()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");

        var withLines = await WithLinesAsync(recipes, recipe, "500g chicken thighs", "1 lemon");
        var lines = withLines.IngredientGroups[0].Lines;
        var withStep = await WithStepAsync(recipes, withLines, "Toss them together.", [lines[1].Id]);

        var saved = await recipes.SaveGroupsAsync(withStep, ingredientGroups:
        [
            new RecipeIngredientGroupViewModel(withStep.IngredientGroups[0].Id, Lines:
                [new RecipeIngredientLineViewModel(lines[0].Id, lines[0].Text)]),
        ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Single(saved.Value!.Warnings);

        // A warning is a fact about one write, not about the recipe: reading it again says nothing (PC-118).
        var read = await recipes.Editor(facade => facade.GetAsync(recipe.Id, CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);
        Assert.Empty(read.Value!.Warnings);
    }

    [Fact]
    public async Task A_recipe_with_one_group_draws_no_heading_and_still_carries_its_lines_and_steps()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake", "traybake", ingredientGroups: ["Everything"]);

        var withLines = await WithLinesAsync(recipes, recipe, "500g chicken thighs");
        await WithStepAsync(recipes, withLines, "Roast it.", [withLines.IngredientGroups[0].Lines[0].Id]);

        var read = await recipes.Public(facade => facade.GetBySlugAsync("traybake", CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);

        var group = Assert.Single(read.Value!.IngredientGroups);
        Assert.Null(group.Heading);
        Assert.Equal("500g chicken thighs", Assert.Single(group.Lines).Text);
        Assert.Equal(1, Assert.Single(read.Value.StepGroups[0].Steps).Number);
    }

    [Fact]
    public async Task A_save_that_omits_both_group_fields_keeps_every_line_step_and_reference()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");

        var withLines = await WithLinesAsync(recipes, recipe, "6 chicken thighs", "2 peppers");
        var lines = withLines.IngredientGroups[0].Lines;
        var withStep = await WithStepAsync(recipes, withLines, "Toss them in the tray.", [lines[0].Id, lines[1].Id]);

        // The whole of PC-116 against a recipe that has something to lose: under RP.1.3's rule this very request
        // deleted the grouping, and with it the two lines, the step and both references.
        var saved = await recipes.Editor(facade => facade.SaveAsync(
            recipe.Id,
            new SaveRecipeViewModel(withStep.Version, "Sheet-Pan Traybake", Summary: withStep.Summary),
            CancellationToken.None));

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Empty(saved.Value!.Warnings);

        Assert.Equal(
            lines.Select(line => (line.Id, line.Text)),
            saved.Value.IngredientGroups[0].Lines.Select(line => (line.Id, line.Text)));

        var step = Assert.Single(saved.Value.StepGroups[0].Steps);
        Assert.Equal(withStep.StepGroups[0].Steps[0].Id, step.Id);
        Assert.Equal([lines[0].Id, lines[1].Id], step.IngredientLineIds);

        Assert.Equal(2, await recipes.LineCountAsync());
        Assert.Equal(1, await recipes.StepCountAsync());
        Assert.Equal(2, (await recipes.ReferenceRowsAsync()).Count);
    }

    [Fact]
    public async Task One_field_may_be_sent_while_the_other_is_left_alone()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");

        var withLines = await WithLinesAsync(recipes, recipe, "6 chicken thighs");
        var withStep = await WithStepAsync(recipes, withLines, "Roast it.", [withLines.IngredientGroups[0].Lines[0].Id]);

        // Only the step groups are sent: the lines and their references are nobody's business in this request.
        var saved = await recipes.SaveGroupsAsync(withStep, stepGroups:
        [
            new RecipeStepGroupViewModel(withStep.StepGroups[0].Id, Steps:
            [
                new RecipeStepViewModel(
                    withStep.StepGroups[0].Steps[0].Id,
                    "Roast it for forty minutes.",
                    TimerSeconds: 2400,
                    IngredientLineIds: [withLines.IngredientGroups[0].Lines[0].Id]),
            ]),
        ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Equal(1, await recipes.LineCountAsync());
        Assert.Equal("6 chicken thighs", Assert.Single(saved.Value!.IngredientGroups[0].Lines).Text);
        Assert.Equal(2400, Assert.Single(saved.Value.StepGroups[0].Steps).TimerSeconds);
        Assert.Single(await recipes.ReferenceRowsAsync());
    }

    [Fact]
    public async Task An_empty_step_group_list_takes_every_step_and_reference_and_leaves_the_lines()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake", stepGroups: ["Prep", "Roast"]);

        var withLines = await WithLinesAsync(recipes, recipe, "6 chicken thighs");
        var line = withLines.IngredientGroups[0].Lines[0].Id;
        var withStep = await WithStepAsync(recipes, withLines, "Roast it.", [line]);

        var saved = await recipes.SaveGroupsAsync(withStep, stepGroups: []);

        Assert.True(saved.Succeeded, saved.Error?.Code);

        // One unnamed empty group left, as PC-109 requires, and nothing in it.
        Assert.Empty(Assert.Single(saved.Value!.StepGroups).Steps);
        Assert.Equal(0, await recipes.StepCountAsync());
        Assert.Empty(await recipes.ReferenceRowsAsync());

        // The ingredients were not mentioned, so they are exactly as they were.
        Assert.Equal(line, Assert.Single(saved.Value.IngredientGroups[0].Lines).Id);
    }

    [Fact]
    public async Task Deleting_a_step_group_takes_its_steps_and_their_references()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake", stepGroups: ["Prep", "Roast"]);

        var withLines = await WithLinesAsync(recipes, recipe, "6 chicken thighs");
        var line = withLines.IngredientGroups[0].Lines[0].Id;

        var withSteps = await recipes.SaveGroupsAsync(withLines, stepGroups:
        [
            new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, "Prep", Steps:
                [new RecipeStepViewModel(Text: "Trim the thighs.")]),
            new RecipeStepGroupViewModel(recipe.StepGroups[1].Id, "Roast", Steps:
                [new RecipeStepViewModel(Text: "Roast them.", IngredientLineIds: [line])]),
        ]);

        Assert.True(withSteps.Succeeded, withSteps.Error?.Code);
        Assert.Equal(2, await recipes.StepCountAsync());

        // The second group goes with its step and that step's reference. The reference's own foreign key to the
        // step does not cascade in the database (PC-118), so this is the one path where the application has to
        // take it off itself — and a 547 would be what a missing line of code looked like.
        var saved = await recipes.SaveGroupsAsync(withSteps.Value!, stepGroups:
        [
            new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, "Prep", Steps:
                [new RecipeStepViewModel(withSteps.Value!.StepGroups[0].Steps[0].Id, "Trim the thighs.")]),
        ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Equal(1, await recipes.StepCountAsync());
        Assert.Empty(await recipes.ReferenceRowsAsync());
        Assert.Equal(1, await recipes.LineCountAsync());
    }

    [Fact]
    public async Task A_line_and_a_step_move_out_of_groups_the_same_save_deletes()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync(
            "Lasagne", ingredientGroups: ["Ragù", "To assemble"], stepGroups: ["Make it", "Bake it"]);

        var withContent = await recipes.SaveGroupsAsync(
            recipe,
            ingredientGroups:
            [
                new RecipeIngredientGroupViewModel(recipe.IngredientGroups[0].Id, "Ragù"),
                new RecipeIngredientGroupViewModel(recipe.IngredientGroups[1].Id, "To assemble", Lines:
                    [new RecipeIngredientLineViewModel(Text: "250g lasagne sheets")]),
            ],
            stepGroups:
            [
                new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, "Make it"),
                new RecipeStepGroupViewModel(recipe.StepGroups[1].Id, "Bake it", Steps:
                    [new RecipeStepViewModel(Text: "Layer the sheets.")]),
            ]);

        Assert.True(withContent.Succeeded, withContent.Error?.Code);
        var line = withContent.Value!.IngredientGroups[1].Lines[0].Id;
        var step = withContent.Value.StepGroups[1].Steps[0].Id;

        // The group each sits in is deleted by the same save that moves it out. The group cascades to its contents
        // in the database, so this only works if the row's move is written before its old group's deletion — which
        // is the whole reason to test it rather than reason about EF's ordering.
        var saved = await recipes.SaveGroupsAsync(
            withContent.Value,
            ingredientGroups:
            [
                new RecipeIngredientGroupViewModel(recipe.IngredientGroups[0].Id, "Ragù", Lines:
                    [new RecipeIngredientLineViewModel(line, "250g lasagne sheets")]),
            ],
            stepGroups:
            [
                new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, "Make it", Steps:
                    [new RecipeStepViewModel(step, "Layer the sheets.")]),
            ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);

        Assert.Equal(line, Assert.Single(Assert.Single(saved.Value!.IngredientGroups).Lines).Id);
        Assert.Equal(step, Assert.Single(Assert.Single(saved.Value.StepGroups).Steps).Id);

        Assert.Equal(recipe.IngredientGroups[0].Id, Assert.Single(await recipes.LineRowsAsync(recipe.Id)).GroupId);
        Assert.Equal(recipe.StepGroups[0].Id, Assert.Single(await recipes.StepRowsAsync(recipe.Id)).GroupId);
    }

    [Fact]
    public async Task A_removed_line_named_twice_in_one_step_is_refused_like_a_kept_one()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");

        var withLines = await WithLinesAsync(recipes, recipe, "6 chicken thighs", "1 lemon");
        var lines = withLines.IngredientGroups[0].Lines;

        // Naming one line twice is the same mistake whether that line survives the save or not, so it gets the
        // same answer. Counting it as two dropped references and succeeding was a defect @test-gap-analyzer found.
        var saved = await recipes.SaveGroupsAsync(
            withLines,
            ingredientGroups:
            [
                new RecipeIngredientGroupViewModel(withLines.IngredientGroups[0].Id, Lines:
                    [new RecipeIngredientLineViewModel(lines[0].Id, lines[0].Text)]),
            ],
            stepGroups:
            [
                new RecipeStepGroupViewModel(withLines.StepGroups[0].Id, Steps:
                [
                    new RecipeStepViewModel(
                        Text: "Squeeze the lemon.",
                        IngredientLineIds: [lines[1].Id, lines[1].Id]),
                ]),
            ]);

        Assert.False(saved.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, saved.Error!.Code);
        Assert.Contains("stepGroups[0].steps[0].ingredientLineIds", saved.Error.FieldErrors.Keys, StringComparer.Ordinal);
        Assert.Equal(2, await recipes.LineCountAsync());
    }

    [Theory]
    [InlineData("line")]
    [InlineData("step")]
    public async Task A_line_or_step_of_another_recipe_cannot_be_moved_onto_this_one(string kind)
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var theirs = await WithLinesAsync(
            recipes, await recipes.PublishedAsync("Lasagne", "lasagne"), "500g beef mince");

        var theirStep = await WithStepAsync(recipes, theirs, "Brown the mince.", []);
        var mine = await recipes.PublishedAsync("Traybake", "traybake");

        var saved = await recipes.SaveGroupsAsync(
            mine,
            ingredientGroups: kind == "line"
                ?
                [
                    new RecipeIngredientGroupViewModel(mine.IngredientGroups[0].Id, Lines:
                        [new RecipeIngredientLineViewModel(theirs.IngredientGroups[0].Lines[0].Id, "500g beef mince")]),
                ]
                : null,
            stepGroups: kind == "step"
                ?
                [
                    new RecipeStepGroupViewModel(mine.StepGroups[0].Id, Steps:
                        [new RecipeStepViewModel(theirStep.StepGroups[0].Steps[0].Id, "Brown the mince.")]),
                ]
                : null);

        // A 400 under the id's own path, not a 500 from a repository that assumed the row was this recipe's.
        Assert.False(saved.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, saved.Error!.Code);
        Assert.Contains(
            kind == "line" ? "ingredientGroups[0].lines[0].id" : "stepGroups[0].steps[0].id",
            saved.Error.FieldErrors.Keys,
            StringComparer.Ordinal);

        // And the other recipe kept what it had.
        var untouched = await recipes.Editor(facade => facade.GetAsync(theirs.Id, CancellationToken.None));
        Assert.Single(untouched.Value!.IngredientGroups[0].Lines);
        Assert.Single(untouched.Value.StepGroups[0].Steps);
    }

    [Theory]
    [InlineData("line")]
    [InlineData("step")]
    public async Task An_id_on_a_create_is_refused_for_a_line_and_for_a_step(string kind)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var invented = Guid.CreateVersion7();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "Lasagne",
                IngredientGroups: kind == "line"
                    ?
                    [
                        new RecipeIngredientGroupViewModel(Lines:
                            [new RecipeIngredientLineViewModel(invented, "500g beef mince")]),
                    ]
                    : null,
                StepGroups: kind == "step"
                    ?
                    [
                        new RecipeStepGroupViewModel(Steps:
                            [new RecipeStepViewModel(invented, "Brown the mince.")]),
                    ]
                    : null),
            CancellationToken.None));

        Assert.False(created.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, created.Error!.Code);
        Assert.Equal(0, await recipes.RecipeCountAsync());
    }

    [Fact]
    public async Task A_create_cannot_reference_a_line_it_creates_either()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        // The save path's PC-120 for the same reason, on the one route where there is no existing line at all.
        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "Lasagne",
                IngredientGroups:
                    [new RecipeIngredientGroupViewModel(Lines: [new RecipeIngredientLineViewModel(Text: "1 lemon")])],
                StepGroups:
                [
                    new RecipeStepGroupViewModel(Steps:
                    [
                        new RecipeStepViewModel(
                            Text: "Squeeze the lemon.",
                            IngredientLineIds: [Guid.CreateVersion7()]),
                    ]),
                ]),
            CancellationToken.None));

        Assert.False(created.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, created.Error!.Code);
        Assert.Equal(0, await recipes.RecipeCountAsync());
        Assert.Equal(0, await recipes.LineCountAsync());
    }

    [Fact]
    public async Task More_lines_in_one_step_than_it_may_use_are_refused()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Everything Soup");

        var withLines = await WithLinesAsync(
            recipes,
            recipe,
            [.. Enumerable.Range(1, RecipeStepLimits.MaxLinesPerStep + 1).Select(number => $"{number} eggs")]);

        var saved = await recipes.SaveGroupsAsync(withLines, stepGroups:
        [
            new RecipeStepGroupViewModel(withLines.StepGroups[0].Id, Steps:
            [
                new RecipeStepViewModel(
                    Text: "Add everything at once.",
                    IngredientLineIds: [.. withLines.IngredientGroups[0].Lines.Select(line => line.Id)]),
            ]),
        ]);

        Assert.False(saved.Succeeded);
        Assert.Contains("stepGroups[0].steps[0].ingredientLineIds", saved.Error!.FieldErrors.Keys, StringComparer.Ordinal);
        Assert.Equal(0, await recipes.StepCountAsync());
    }

    [Fact]
    public async Task An_empty_group_in_the_middle_does_not_interrupt_the_numbering()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync(
            "Lasagne", "lasagne", stepGroups: ["Make it", "Rest it", "Bake it"]);

        var saved = await recipes.SaveGroupsAsync(recipe, stepGroups:
        [
            new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, "Make it", Steps:
                [new RecipeStepViewModel(Text: "Brown the mince.")]),
            new RecipeStepGroupViewModel(recipe.StepGroups[1].Id, "Rest it"),
            new RecipeStepGroupViewModel(recipe.StepGroups[2].Id, "Bake it", Steps:
            [
                new RecipeStepViewModel(Text: "Layer it up."),
                new RecipeStepViewModel(Text: "Bake it."),
            ]),
        ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);

        // The empty group keeps its heading and contributes no number, so the method still reads 1, 2, 3.
        Assert.Empty(saved.Value!.StepGroups[1].Steps);
        Assert.Equal(
            [1, 2, 3],
            saved.Value.StepGroups.SelectMany(group => group.Steps).Select(step => step.Number));

        // And deleting the group a step sits in renumbers the rest without touching them.
        var fewer = await recipes.SaveGroupsAsync(saved.Value, stepGroups:
        [
            new RecipeStepGroupViewModel(recipe.StepGroups[2].Id, "Bake it", Steps:
                [.. saved.Value.StepGroups[2].Steps.Select(step => new RecipeStepViewModel(step.Id, step.Text))]),
        ]);

        Assert.True(fewer.Succeeded, fewer.Error?.Code);
        Assert.Equal(
            saved.Value.StepGroups[2].Steps.Select(step => step.Id),
            fewer.Value!.StepGroups[0].Steps.Select(step => step.Id));

        Assert.Equal([1, 2], fewer.Value.StepGroups[0].Steps.Select(step => step.Number));
    }

    [Fact]
    public async Task Two_steps_losing_the_same_line_are_reported_once_when_neither_was_sent()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Traybake");

        var withLines = await WithLinesAsync(recipes, recipe, "6 chicken thighs", "1 lemon");
        var lines = withLines.IngredientGroups[0].Lines;

        var withSteps = await recipes.SaveGroupsAsync(withLines, stepGroups:
        [
            new RecipeStepGroupViewModel(withLines.StepGroups[0].Id, Steps:
            [
                new RecipeStepViewModel(Text: "Squeeze half the lemon on.", IngredientLineIds: [lines[1].Id]),
                new RecipeStepViewModel(Text: "Squeeze the rest on at the end.", IngredientLineIds: [lines[1].Id]),
            ]),
        ]);

        Assert.True(withSteps.Succeeded, withSteps.Error?.Code);

        var saved = await recipes.SaveGroupsAsync(withSteps.Value!, ingredientGroups:
        [
            new RecipeIngredientGroupViewModel(withLines.IngredientGroups[0].Id, Lines:
                [new RecipeIngredientLineViewModel(lines[0].Id, lines[0].Text)]),
        ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);

        // One warning for the field the editor changed, saying how many references went — not one per step, which
        // would name steps this request never mentioned.
        var warning = Assert.Single(saved.Value!.Warnings);
        Assert.Equal("ingredientGroups", warning.Path);
        Assert.Contains("2 step references", warning.Message, StringComparison.Ordinal);
        Assert.Empty(await recipes.ReferenceRowsAsync());
    }

    /// <summary>The recipe with those lines in its first ingredient group, through the real editors' facade.</summary>
    private static async Task<AdminRecipeServiceModel> WithLinesAsync(
        RecipesHost recipes, AdminRecipeServiceModel recipe, params string[] lines)
    {
        var saved = await recipes.SaveGroupsAsync(recipe, ingredientGroups:
        [
            new RecipeIngredientGroupViewModel(
                recipe.IngredientGroups[0].Id,
                recipe.IngredientGroups[0].Name,
                [.. lines.Select(text => new RecipeIngredientLineViewModel(Text: text))]),
        ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);
        return saved.Value!;
    }

    /// <summary>The recipe with one step in its first step group, using the lines given.</summary>
    private static async Task<AdminRecipeServiceModel> WithStepAsync(
        RecipesHost recipes, AdminRecipeServiceModel recipe, string text, IReadOnlyList<Guid> lineIds)
    {
        var saved = await recipes.SaveGroupsAsync(recipe, stepGroups:
        [
            new RecipeStepGroupViewModel(
                recipe.StepGroups[0].Id,
                recipe.StepGroups[0].Name,
                [new RecipeStepViewModel(Text: text, IngredientLineIds: lineIds)]),
        ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);
        return saved.Value!;
    }
}
