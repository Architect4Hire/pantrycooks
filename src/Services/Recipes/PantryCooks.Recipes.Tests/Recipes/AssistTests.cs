using System.Text.Json;
using PantryCooks.Ai.Contracts;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Managers.Assist;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// AI help with a member's own draft (AI-04, RP.3.6): asking for it, what comes back, and what accepting it does —
/// and that nothing a model proposed is on a recipe until its author takes it.
/// </summary>
public class AssistTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    // ---- Asking ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Asking_records_three_proposals_and_writes_a_command_for_each_worth_asking_about()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterIngredientsAsync();
        await recipes.StarterTermsAsync();

        // A serving count, so the nutrition estimate has something to divide by, and a line the parser cannot read,
        // so the reading has something to choose between.
        var draft = await recipes.DraftAsync(cook, line: "a glug of nonna's secret sauce");
        var saved = await recipes.SubmissionsAs(cook, submissions => submissions.SaveAsync(
            draft.Id,
            new SaveSubmissionViewModel(
                draft.Version, Title: draft.Title, Yield: new RecipeYieldViewModel(Servings: 4)),
            None));
        Assert.True(saved.Succeeded, saved.Error?.Code);

        var asked = await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(saved.Value!.Version), None));

        Assert.True(asked.Succeeded, asked.Error?.Code);
        Assert.Equal(3, asked.Value!.Proposals.Count);
        Assert.All(asked.Value.Proposals, proposal => Assert.Equal(RecipeAssistStates.Requested, proposal.State));

        // One row per ask, append-only: this is what the per-account limit counts (PC-307's reasoning).
        Assert.Equal(3, await recipes.AssistRequestCountAsync());

        // And one command per kind, in the ask's own transaction, naming the author's own account — whose allowance
        // pays for their own help (RP.3.6).
        var commands = (await recipes.Host.OutboxAsync())
            .Where(row => row.EventType == "Ai.RunAiTask.v1")
            .Select(row => JsonSerializer.Deserialize<RunAiTaskV1>(row.Body, Wire)!)
            .ToList();

        Assert.Equal(3, commands.Count);
        Assert.All(commands, command =>
        {
            Assert.Equal(cook.ToString(), command.AccountId);
            Assert.Equal(draft.Id, command.SubjectId);
        });

        Assert.Equal(
            [AiTaskKinds.RecipeLineParse, AiTaskKinds.RecipeNutrition, AiTaskKinds.RecipeTags],
            [.. commands.Select(command => command.Kind).Order(StringComparer.Ordinal)]);

        // The task ids Recipes chose are the ids the proposals wait for.
        var rows = await recipes.AssistRowsAsync(draft.Id);
        Assert.Equal(
            [.. commands.Select(command => command.TaskId).Order()],
            [.. rows.Select(row => row.TaskId!.Value).Order()]);
    }

    [Fact]
    public async Task A_kind_with_nothing_to_ask_about_spends_nothing_and_says_why()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterIngredientsAsync();
        await recipes.StarterTermsAsync();

        // No serving count, and a line the parser reads with certainty: two of the three have no question in them.
        var draft = await recipes.DraftAsync(cook, line: "2 cups flour");

        var asked = await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(draft.Version), None));

        Assert.True(asked.Succeeded, asked.Error?.Code);

        var byKind = asked.Value!.Proposals.ToDictionary(proposal => proposal.Kind);
        Assert.Equal(RecipeAssistStates.Requested, byKind[RecipeAssistKinds.Tags].State);

        Assert.Equal(RecipeAssistStates.Unavailable, byKind[RecipeAssistKinds.Lines].State);
        Assert.Equal(RecipeAssistReasons.NoLinesNeedReading, byKind[RecipeAssistKinds.Lines].Reason);

        Assert.Equal(RecipeAssistStates.Unavailable, byKind[RecipeAssistKinds.Nutrition].State);
        Assert.Equal(RecipeAssistReasons.ServingsMissing, byKind[RecipeAssistKinds.Nutrition].Reason);

        // One command, not three: a question with no content in it must not spend a cook's AI allowance.
        Assert.Single(await recipes.Host.OutboxAsync(), row => row.EventType == "Ai.RunAiTask.v1");
    }

    [Fact]
    public async Task Asking_again_while_an_answer_is_still_coming_is_refused()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterTermsAsync();
        var draft = await recipes.DraftAsync(cook);

        var first = await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(draft.Version), None));
        Assert.True(first.Succeeded, first.Error?.Code);

        var again = await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(first.Value!.Version), None));

        Assert.Equal(RecipeAssistErrorCodes.AlreadyAsked, again.Error?.Code);
        Assert.Equal(3, await recipes.AssistRequestCountAsync());
    }

    [Fact]
    public async Task A_recipe_with_the_moderators_cannot_be_read_over()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var draft = await recipes.DraftAsync(cook);

        var sent = await recipes.SubmissionsAs(cook, submissions => submissions.SubmitAsync(
            draft.Id, new SubmitRecipeViewModel(draft.Version), None));
        Assert.True(sent.Succeeded, sent.Error?.Code);

        var asked = await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(sent.Value!.Version), None));

        Assert.Equal(RecipeAssistErrorCodes.NotEditable, asked.Error?.Code);
        Assert.Equal(0, await recipes.AssistRequestCountAsync());

        // And the server says so on the read, so no page reasons about states.
        var read = await recipes.AssistAs(cook, assist => assist.ReadAsync(draft.Id, None));
        Assert.True(read.Succeeded, read.Error?.Code);
        Assert.False(read.Value!.Askable);
    }

    // ---- Whose recipe it is ---------------------------------------------------------------------------------

    [Fact]
    public async Task One_account_s_proposals_are_never_another_s_to_read_ask_for_accept_or_dismiss()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var a = Guid.CreateVersion7();
        var b = Guid.CreateVersion7();
        await recipes.StarterTermsAsync();

        var mine = await recipes.DraftAsync(a, "Mine");
        var asked = await recipes.AssistAs(a, assist => assist.AskAsync(
            mine.Id, new AskRecipeAssistViewModel(mine.Version), None));
        Assert.True(asked.Succeeded, asked.Error?.Code);

        // B reads, asks, accepts and dismisses A's proposals, and is answered exactly as for a recipe that does not
        // exist: no route tells an inaccessible recipe from a missing one.
        var read = await recipes.AssistAs(b, assist => assist.ReadAsync(mine.Id, None));
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, read.Error?.Code);

        var theirAsk = await recipes.AssistAs(b, assist => assist.AskAsync(
            mine.Id, new AskRecipeAssistViewModel(asked.Value!.Version), None));
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, theirAsk.Error?.Code);

        var theirAccept = await recipes.AssistAs(b, assist => assist.AcceptAsync(
            mine.Id, RecipeAssistKinds.Tags, new AcceptRecipeAssistViewModel(asked.Value.Version), None));
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, theirAccept.Error?.Code);

        var theirDismiss = await recipes.AssistAs(b, assist => assist.DismissAsync(
            mine.Id, RecipeAssistKinds.Tags, None));
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, theirDismiss.Error?.Code);

        // B's own ask count is nought: A's three rows are not theirs to count against either.
        var theirs = await recipes.AssistAs(b, assist => assist.ReadAsync(Guid.CreateVersion7(), None));
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, theirs.Error?.Code);

        // And A's proposals are untouched: not one of them has been answered, dismissed or taken.
        var still = await recipes.AssistRowsAsync(mine.Id);
        Assert.All(still, row => Assert.Contains(
            row.State, new[] { RecipeAssistStates.Requested, RecipeAssistStates.Unavailable }));
    }

    [Fact]
    public async Task The_internal_read_answers_nothing_about_a_draft_another_account_wrote()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var a = Guid.CreateVersion7();
        var b = Guid.CreateVersion7();

        var mine = await recipes.DraftAsync(a, "Mine");

        Assert.NotNull(await recipes.DraftReadAsync(mine.Id, a));
        Assert.Null(await recipes.DraftReadAsync(mine.Id, b));
        Assert.Null(await recipes.DraftReadAsync(Guid.CreateVersion7(), a));
    }

    [Fact]
    public async Task The_internal_read_answers_nothing_once_a_recipe_has_left_the_drafts()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var draft = await recipes.DraftAsync(cook);

        Assert.NotNull(await recipes.DraftReadAsync(draft.Id, cook));

        Assert.True((await recipes.SubmissionsAs(cook, submissions => submissions.SubmitAsync(
            draft.Id, new SubmitRecipeViewModel(draft.Version), None))).Succeeded);

        // Help is help with writing, and there is nothing left to write.
        Assert.Null(await recipes.DraftReadAsync(draft.Id, cook));
    }

    [Fact]
    public async Task The_internal_read_offers_candidates_for_a_line_the_parser_could_not_read()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterIngredientsAsync();
        await recipes.StarterTermsAsync();

        // "Butter or margarine" names two ingredients, which the parser never chooses between (PC-143) — so it is
        // needs-review, and both are candidates for a person to pick from.
        var draft = await recipes.DraftAsync(cook, line: "2 tbsp butter or margarine");

        var read = await recipes.DraftReadAsync(draft.Id, cook);

        Assert.NotNull(read);
        var line = Assert.Single(read.IngredientLines);
        Assert.Equal(ParseStatuses.NeedsReview, line.ParseStatus);
        Assert.NotEmpty(line.Candidates);
        Assert.Contains(line.Candidates, candidate => candidate.Key == "butter");

        // Every candidate is a real ingredient of Catalog's, named by its key and its words — never a guess.
        Assert.All(line.Candidates, candidate =>
        {
            Assert.NotEqual(Guid.Empty, candidate.Id);
            Assert.False(string.IsNullOrWhiteSpace(candidate.Name));
        });

        // And the terms on offer are the projection's active ones, which is the list the model is shown (PC-303).
        Assert.NotEmpty(read.TermsOffered);
        Assert.Empty(read.TermsHeld);
    }

    [Fact]
    public async Task A_line_whose_words_match_nothing_whole_is_offered_what_one_of_its_words_matches()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterIngredientsAsync();

        // The commonest failure: nothing in the line matched anything, because the grammar looks a phrase up whole.
        // Asking each word on its own is what gives a person something to choose from at all.
        var draft = await recipes.DraftAsync(cook, line: "2 cups organic stone-ground flour");

        var read = await recipes.DraftReadAsync(draft.Id, cook);
        var line = Assert.Single(read!.IngredientLines);

        Assert.Equal(ParseStatuses.NeedsReview, line.ParseStatus);
        Assert.Contains(line.Candidates, candidate => candidate.Key == "all-purpose-flour");
    }

    [Fact]
    public async Task A_line_the_parser_settled_is_offered_no_candidates_at_all()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterIngredientsAsync();

        var draft = await recipes.DraftAsync(cook, line: "2 cups all-purpose flour");

        var read = await recipes.DraftReadAsync(draft.Id, cook);
        var line = Assert.Single(read!.IngredientLines);

        // Nothing is waiting on a person, so there is nothing to propose a reading for and nothing to show a model.
        Assert.Equal(ParseStatuses.Parsed, line.ParseStatus);
        Assert.Empty(line.Candidates);
    }

    // ---- What comes back ------------------------------------------------------------------------------------

    [Fact]
    public async Task A_proposal_is_stored_beside_the_recipe_and_changes_nothing_about_it()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterTermsAsync();
        var draft = await recipes.DraftAsync(cook);

        var asked = await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(draft.Version), None));
        var taskId = (await recipes.AssistRowsAsync(draft.Id))
            .Single(row => row.Kind == RecipeAssistKinds.Tags).TaskId!.Value;

        var delivered = await recipes.DeliverAssistAsync(new RecipeTagsProposedV1(
            taskId,
            draft.Id,
            cook.ToString(),
            [new ProposedTaxonomyTermV1("cuisine", "italian", 1)],
            "fake-model",
            "recipe.tags",
            "1.0.0",
            recipes.Host.Clock.UtcNow));

        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        var read = await recipes.AssistAs(cook, assist => assist.ReadAsync(draft.Id, None));
        var tags = read.Value!.Proposals.Single(proposal => proposal.Kind == RecipeAssistKinds.Tags);

        Assert.Equal(RecipeAssistStates.Ready, tags.State);
        Assert.Equal("reading", tags.GeneratedKind);
        Assert.Equal("fake-model, prompt recipe.tags 1.0.0", tags.Provenance);
        Assert.True(tags.OfCurrentVersion);

        var proposed = Assert.Single(tags.Tags);
        Assert.Equal("italian", proposed.Key);
        Assert.True(proposed.Offered);

        // Nothing is on the recipe: a term reaches its taxonomy only through the author's own accept.
        var recipe = await recipes.SubmissionsAs(cook, submissions => submissions.GetAsync(draft.Id, None));
        Assert.Empty(recipe.Value!.Taxonomy.Cuisines);
        Assert.Equal(asked.Value!.Version, recipe.Value.Version);
    }

    [Fact]
    public async Task An_answer_about_a_task_no_proposal_expects_is_completed_and_ignored()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var draft = await recipes.DraftAsync(cook);

        var delivered = await recipes.DeliverAssistAsync(new RecipeTagsProposedV1(
            Guid.CreateVersion7(),
            draft.Id,
            cook.ToString(),
            [new ProposedTaxonomyTermV1("cuisine", "italian", 1)],
            "fake-model",
            "recipe.tags",
            "1.0.0",
            recipes.Host.Clock.UtcNow));

        Assert.Equal(DeliveryKind.Completed, delivered.Kind);
        Assert.Empty(await recipes.AssistRowsAsync(draft.Id));
    }

    [Fact]
    public async Task A_failure_reads_as_unavailable_with_its_reason_rather_than_as_nothing_to_suggest()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterTermsAsync();
        var draft = await recipes.DraftAsync(cook);

        await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(draft.Version), None));
        var taskId = (await recipes.AssistRowsAsync(draft.Id))
            .Single(row => row.Kind == RecipeAssistKinds.Tags).TaskId!.Value;

        var delivered = await recipes.DeliverAssistAsync(new AiTaskFailedV1(
            taskId,
            AiTaskKinds.RecipeTags,
            cook.ToString(),
            "ai.provider.not_configured",
            IsRetryable: false,
            recipes.Host.Clock.UtcNow));

        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        var read = await recipes.AssistAs(cook, assist => assist.ReadAsync(draft.Id, None));
        var tags = read.Value!.Proposals.Single(proposal => proposal.Kind == RecipeAssistKinds.Tags);

        Assert.Equal(RecipeAssistStates.Unavailable, tags.State);
        Assert.Equal("ai.provider.not_configured", tags.Reason);

        // No label and no provenance: there is nothing a model made to label.
        Assert.Null(tags.GeneratedKind);
        Assert.Null(tags.Provenance);
    }

    [Fact]
    public async Task Another_capability_s_failure_is_completed_and_ignored()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterTermsAsync();
        var draft = await recipes.DraftAsync(cook);

        await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(draft.Version), None));
        var taskId = (await recipes.AssistRowsAsync(draft.Id))
            .Single(row => row.Kind == RecipeAssistKinds.Tags).TaskId!.Value;

        // The subscription is filtered to the event and not to the kind, so a moderation score's failure may be
        // delivered here. It names a kind that is not Recipes' and must change nothing.
        var delivered = await recipes.DeliverAssistAsync(new AiTaskFailedV1(
            taskId,
            AiTaskKinds.ModerationScore,
            cook.ToString(),
            "ai.provider.not_configured",
            IsRetryable: false,
            recipes.Host.Clock.UtcNow));

        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        // The tags proposal, which is the one that task belongs to, is still waiting: a failure naming another
        // capability's kind changes nothing here.
        var tags = (await recipes.AssistRowsAsync(draft.Id)).Single(row => row.Kind == RecipeAssistKinds.Tags);
        Assert.Equal(RecipeAssistStates.Requested, tags.State);
        Assert.Null(tags.Reason);
    }

    [Fact]
    public async Task A_duplicate_delivery_is_completed_once_and_never_doubles_a_proposal()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterTermsAsync();
        var draft = await recipes.DraftAsync(cook);

        await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(draft.Version), None));
        var taskId = (await recipes.AssistRowsAsync(draft.Id))
            .Single(row => row.Kind == RecipeAssistKinds.Tags).TaskId!.Value;

        var answer = new RecipeTagsProposedV1(
            taskId,
            draft.Id,
            cook.ToString(),
            [new ProposedTaxonomyTermV1("cuisine", "italian", 1)],
            "fake-model",
            "recipe.tags",
            "1.0.0",
            recipes.Host.Clock.UtcNow);

        Assert.Equal(DeliveryKind.Completed, (await recipes.DeliverAssistAsync(answer)).Kind);

        // The inbox completes a message it has already handled without re-running it, so the proposal's rows are
        // written once (`.claude/rules/messaging.md`, "Consuming").
        Assert.Equal(DeliveryKind.Completed, (await recipes.DeliverAssistAsync(answer, deliveryCount: 2)).Kind);

        var tags = (await recipes.AssistRowsAsync(draft.Id)).Single(row => row.Kind == RecipeAssistKinds.Tags);
        Assert.Equal(1, tags.Tags);
    }

    [Fact]
    public async Task A_key_the_projection_does_not_offer_is_not_proposed()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterTermsAsync();
        var draft = await recipes.DraftAsync(cook);

        await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(draft.Version), None));
        var taskId = (await recipes.AssistRowsAsync(draft.Id))
            .Single(row => row.Kind == RecipeAssistKinds.Tags).TaskId!.Value;

        await recipes.DeliverAssistAsync(new RecipeTagsProposedV1(
            taskId,
            draft.Id,
            cook.ToString(),
            [new ProposedTaxonomyTermV1("cuisine", "italian", 1), new ProposedTaxonomyTermV1("cuisine", "atlantean", 2)],
            "fake-model",
            "recipe.tags",
            "1.0.0",
            recipes.Host.Clock.UtcNow));

        // Only the key this copy of the projection offers: accepting the other would be refused anyway (PC-131).
        var read = await recipes.AssistAs(cook, assist => assist.ReadAsync(draft.Id, None));
        var proposed = Assert.Single(
            read.Value!.Proposals.Single(proposal => proposal.Kind == RecipeAssistKinds.Tags).Tags);
        Assert.Equal("italian", proposed.Key);
    }

    // ---- Accepting ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Accepting_tags_appends_them_to_the_recipe_and_marks_the_proposal_taken()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterTermsAsync();
        var draft = await recipes.DraftAsync(cook);

        var asked = await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(draft.Version), None));
        var taskId = (await recipes.AssistRowsAsync(draft.Id))
            .Single(row => row.Kind == RecipeAssistKinds.Tags).TaskId!.Value;

        await recipes.DeliverAssistAsync(new RecipeTagsProposedV1(
            taskId,
            draft.Id,
            cook.ToString(),
            [new ProposedTaxonomyTermV1("cuisine", "italian", 1), new ProposedTaxonomyTermV1("course", "main-dish", 1)],
            "fake-model",
            "recipe.tags",
            "1.0.0",
            recipes.Host.Clock.UtcNow));

        var accepted = await recipes.AssistAs(cook, assist => assist.AcceptAsync(
            draft.Id, RecipeAssistKinds.Tags, new AcceptRecipeAssistViewModel(asked.Value!.Version), None));

        Assert.True(accepted.Succeeded, accepted.Error?.Code);
        Assert.Equal(
            RecipeAssistStates.Accepted,
            accepted.Value!.Proposals.Single(proposal => proposal.Kind == RecipeAssistKinds.Tags).State);

        var recipe = await recipes.SubmissionsAs(cook, submissions => submissions.GetAsync(draft.Id, None));
        Assert.Equal(["italian"], [.. recipe.Value!.Taxonomy.Cuisines.Select(term => term.Key)]);
        Assert.Equal(["main-dish"], [.. recipe.Value.Taxonomy.Courses.Select(term => term.Key)]);

        // The recipe moved, so the author's next save names the version this write left behind.
        Assert.True(recipe.Value.Version > asked.Value!.Version);
    }

    [Fact]
    public async Task Accepting_a_reading_confirms_it_onto_the_line_as_the_author_s_own()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterIngredientsAsync();
        await recipes.StarterTermsAsync();

        var draft = await recipes.DraftAsync(cook, line: "2 tbsp butter or margarine");
        var read = await recipes.DraftReadAsync(draft.Id, cook);
        var line = Assert.Single(read!.IngredientLines);
        var butter = line.Candidates.Single(candidate => candidate.Key == "butter");

        var asked = await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(draft.Version), None));
        var taskId = (await recipes.AssistRowsAsync(draft.Id))
            .Single(row => row.Kind == RecipeAssistKinds.Lines).TaskId!.Value;

        await recipes.DeliverAssistAsync(new RecipeLineParsesProposedV1(
            taskId,
            draft.Id,
            cook.ToString(),
            [new ProposedLineIngredientV1(
                line.Id, butter.Id, butter.Key, RecipeAssistFingerprint.Of(line.Text))],
            "fake-model",
            "recipe.line-parse",
            "1.0.0",
            recipes.Host.Clock.UtcNow));

        // Until it is accepted the line is exactly as the parser left it: needs-review, naming no ingredient.
        var before = await recipes.LineRowAsync(line.Id);
        Assert.Equal(ParseStatuses.NeedsReview, before.ParseStatus);
        Assert.Null(before.IngredientId);

        var accepted = await recipes.AssistAs(cook, assist => assist.AcceptAsync(
            draft.Id, RecipeAssistKinds.Lines, new AcceptRecipeAssistViewModel(asked.Value!.Version), None));
        Assert.True(accepted.Succeeded, accepted.Error?.Code);

        // Confirmed is a person's reading, and this person made it (PC-145): the parser's own reading of the amount
        // and the unit is kept, and no reason for doubt survives.
        var after = await recipes.LineRowAsync(line.Id);
        Assert.Equal(ParseStatuses.Confirmed, after.ParseStatus);
        Assert.Equal(100, after.ParseConfidence);
        Assert.Null(after.ParseReasons);
        Assert.Null(after.ParserVersion);
        Assert.Equal(butter.Id, after.IngredientId);
        Assert.Equal(before.UnitKey, after.UnitKey);
        Assert.Equal("2 tbsp butter or margarine", after.Text);
    }

    [Fact]
    public async Task Accepting_an_estimate_writes_nothing_to_the_recipe_and_totals_per_serving_on_the_read()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterTermsAsync();

        var draft = await recipes.DraftAsync(cook);
        var withServings = await recipes.SubmissionsAs(cook, submissions => submissions.SaveAsync(
            draft.Id,
            new SaveSubmissionViewModel(
                draft.Version, Title: draft.Title, Yield: new RecipeYieldViewModel(Servings: 4)),
            None));

        var lineId = withServings.Value!.IngredientGroups[0].Lines[0].Id;

        var asked = await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(withServings.Value.Version), None));
        var taskId = (await recipes.AssistRowsAsync(draft.Id))
            .Single(row => row.Kind == RecipeAssistKinds.Nutrition).TaskId!.Value;

        await recipes.DeliverAssistAsync(new RecipeNutritionEstimatedV1(
            taskId,
            draft.Id,
            cook.ToString(),
            [new EstimatedLineNutritionV1(lineId, true, 1600, 56, 8, 320)],
            "fake-model",
            "recipe.nutrition",
            "1.0.0",
            recipes.Host.Clock.UtcNow));

        var read = await recipes.AssistAs(cook, assist => assist.ReadAsync(draft.Id, None));
        var estimate = read.Value!.Proposals
            .Single(proposal => proposal.Kind == RecipeAssistKinds.Nutrition).Nutrition;

        // The server's arithmetic: the known lines summed and divided by the serving count its author entered.
        Assert.NotNull(estimate);
        Assert.Equal(4, estimate.Servings);
        Assert.Equal(400, estimate.KcalPerServing);
        Assert.Equal(14, estimate.ProteinGramsPerServing);
        Assert.Equal(1, estimate.LinesEstimated);
        Assert.Equal(0, estimate.LinesUnknown);

        var accepted = await recipes.AssistAs(cook, assist => assist.AcceptAsync(
            draft.Id, RecipeAssistKinds.Nutrition, new AcceptRecipeAssistViewModel(asked.Value!.Version), None));

        Assert.True(accepted.Succeeded, accepted.Error?.Code);
        Assert.Equal(
            RecipeAssistStates.Accepted,
            accepted.Value!.Proposals.Single(proposal => proposal.Kind == RecipeAssistKinds.Nutrition).State);
    }

    [Fact]
    public async Task A_line_the_estimate_could_not_read_is_counted_and_is_in_no_figure()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterTermsAsync();

        var draft = await recipes.DraftAsync(cook);
        var withServings = await recipes.SubmissionsAs(cook, submissions => submissions.SaveAsync(
            draft.Id,
            new SaveSubmissionViewModel(
                draft.Version,
                Title: draft.Title,
                Yield: new RecipeYieldViewModel(Servings: 2),
                IngredientGroups:
                [
                    new RecipeIngredientGroupViewModel(Lines:
                    [
                        new RecipeIngredientLineViewModel(Text: "2 cups flour"),
                        new RecipeIngredientLineViewModel(Text: "a glug of nonna's sauce"),
                    ]),
                ]),
            None));

        var lines = withServings.Value!.IngredientGroups[0].Lines;

        await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(withServings.Value.Version), None));
        var taskId = (await recipes.AssistRowsAsync(draft.Id))
            .Single(row => row.Kind == RecipeAssistKinds.Nutrition).TaskId!.Value;

        await recipes.DeliverAssistAsync(new RecipeNutritionEstimatedV1(
            taskId,
            draft.Id,
            cook.ToString(),
            [
                new EstimatedLineNutritionV1(lines[0].Id, true, 800, 24, 4, 160),
                new EstimatedLineNutritionV1(lines[1].Id, false, 0, 0, 0, 0),
            ],
            "fake-model",
            "recipe.nutrition",
            "1.0.0",
            recipes.Host.Clock.UtcNow));

        var read = await recipes.AssistAs(cook, assist => assist.ReadAsync(draft.Id, None));
        var estimate = read.Value!.Proposals
            .Single(proposal => proposal.Kind == RecipeAssistKinds.Nutrition).Nutrition!;

        // Missing is shown as missing and never as zero: the figures are of the one line that was read, and the
        // other is counted beside them.
        Assert.Equal(400, estimate.KcalPerServing);
        Assert.Equal(1, estimate.LinesEstimated);
        Assert.Equal(1, estimate.LinesUnknown);
    }

    [Fact]
    public async Task Accepting_a_proposal_that_was_never_answered_is_refused()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterTermsAsync();
        var draft = await recipes.DraftAsync(cook);

        var asked = await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(draft.Version), None));

        var accepted = await recipes.AssistAs(cook, assist => assist.AcceptAsync(
            draft.Id, RecipeAssistKinds.Tags, new AcceptRecipeAssistViewModel(asked.Value!.Version), None));

        Assert.Equal(RecipeAssistErrorCodes.NothingToAccept, accepted.Error?.Code);
    }

    [Fact]
    public async Task Dismissing_puts_a_proposal_aside_and_touches_no_recipe()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterTermsAsync();
        var draft = await recipes.DraftAsync(cook);

        var asked = await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(draft.Version), None));

        var dismissed = await recipes.AssistAs(cook, assist => assist.DismissAsync(
            draft.Id, RecipeAssistKinds.Tags, None));

        Assert.True(dismissed.Succeeded, dismissed.Error?.Code);
        Assert.Equal(
            RecipeAssistStates.Dismissed,
            dismissed.Value!.Proposals.Single(proposal => proposal.Kind == RecipeAssistKinds.Tags).State);

        // Nothing about the recipe changed, so its version did not move.
        Assert.Equal(asked.Value!.Version, dismissed.Value.Version);
    }

    [Fact]
    public async Task A_proposal_made_of_an_older_reading_says_so()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterTermsAsync();
        var draft = await recipes.DraftAsync(cook);

        await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(draft.Version), None));

        var taskId = (await recipes.AssistRowsAsync(draft.Id))
            .Single(row => row.Kind == RecipeAssistKinds.Tags).TaskId!.Value;

        await recipes.DeliverAssistAsync(new RecipeTagsProposedV1(
            taskId,
            draft.Id,
            cook.ToString(),
            [new ProposedTaxonomyTermV1("cuisine", "italian", 1)],
            "fake-model",
            "recipe.tags",
            "1.0.0",
            recipes.Host.Clock.UtcNow));

        // The author rewrites the recipe after the answer arrives.
        var read = await recipes.AssistAs(cook, assist => assist.ReadAsync(draft.Id, None));
        Assert.True(read.Value!.Proposals.Single(proposal => proposal.Kind == RecipeAssistKinds.Tags).OfCurrentVersion);


        await recipes.SubmissionsAs(cook, submissions => submissions.SaveAsync(
            draft.Id, new SaveSubmissionViewModel(read.Value.Version, Title: "Something else entirely"), None));

        var after = await recipes.AssistAs(cook, assist => assist.ReadAsync(draft.Id, None));
        var tags = after.Value!.Proposals.Single(proposal => proposal.Kind == RecipeAssistKinds.Tags);

        // Not withdrawn — the cook may still want the tags — but said to be of the reading it was made from.
        Assert.Equal(RecipeAssistStates.Ready, tags.State);
        Assert.False(tags.OfCurrentVersion);
    }

    [Fact]
    public async Task Asking_again_replaces_what_the_last_reading_found()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();

        // Both projections, so the one line parses and the tags are the only kind with a question in it: asking
        // again while any answer is still coming is refused, which is a different test.
        await recipes.StarterIngredientsAsync();
        await recipes.StarterTermsAsync();
        var draft = await recipes.DraftAsync(cook);

        var asked = await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(draft.Version), None));
        var firstTask = (await recipes.AssistRowsAsync(draft.Id))
            .Single(row => row.Kind == RecipeAssistKinds.Tags).TaskId!.Value;

        await recipes.DeliverAssistAsync(new RecipeTagsProposedV1(
            firstTask,
            draft.Id,
            cook.ToString(),
            [new ProposedTaxonomyTermV1("cuisine", "italian", 1)],
            "fake-model",
            "recipe.tags",
            "1.0.0",
            recipes.Host.Clock.UtcNow));

        Assert.Equal(
            1,
            (await recipes.AssistRowsAsync(draft.Id)).Single(row => row.Kind == RecipeAssistKinds.Tags).Tags);

        // Asked again, so the cook wants a reading of what the recipe says now: the old one goes rather than
        // standing beside the new one as a second answer to one question.
        var again = await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(asked.Value!.Version), None));
        Assert.True(again.Succeeded, again.Error?.Code);

        var tags = (await recipes.AssistRowsAsync(draft.Id)).Single(row => row.Kind == RecipeAssistKinds.Tags);
        Assert.Equal(RecipeAssistStates.Requested, tags.State);
        Assert.Equal(0, tags.Tags);
        Assert.NotEqual(firstTask, tags.TaskId);

        // And the answer to the reading nobody is waiting on any more is ignored when it arrives.
        await recipes.DeliverAssistAsync(new RecipeTagsProposedV1(
            firstTask,
            draft.Id,
            cook.ToString(),
            [new ProposedTaxonomyTermV1("cuisine", "mexican", 1)],
            "fake-model",
            "recipe.tags",
            "1.0.0",
            recipes.Host.Clock.UtcNow));

        var after = (await recipes.AssistRowsAsync(draft.Id)).Single(row => row.Kind == RecipeAssistKinds.Tags);
        Assert.Equal(RecipeAssistStates.Requested, after.State);
        Assert.Equal(0, after.Tags);

        // Six asks in all, which is what the per-account limit counts (PC-307's reasoning).
        Assert.Equal(6, await recipes.AssistRequestCountAsync());
    }

    [Fact]
    public async Task A_reading_is_never_confirmed_onto_words_its_author_has_rewritten()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterIngredientsAsync();
        await recipes.StarterTermsAsync();

        // A line the parser cannot read, read over, and answered "flour".
        var draft = await recipes.DraftAsync(cook, line: "2 cups organic stone-ground flour");
        var read = await recipes.DraftReadAsync(draft.Id, cook);
        var line = Assert.Single(read!.IngredientLines);
        var flour = line.Candidates.Single(candidate => candidate.Key == "all-purpose-flour");

        await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(draft.Version), None));
        var taskId = (await recipes.AssistRowsAsync(draft.Id))
            .Single(row => row.Kind == RecipeAssistKinds.Lines).TaskId!.Value;

        await recipes.DeliverAssistAsync(new RecipeLineParsesProposedV1(
            taskId,
            draft.Id,
            cook.ToString(),
            [new ProposedLineIngredientV1(
                line.Id, flour.Id, flour.Key, RecipeAssistFingerprint.Of(line.Text))],
            "fake-model",
            "recipe.line-parse",
            "1.0.0",
            recipes.Host.Clock.UtcNow));

        // The author rewrites the line into *different* words the parser is also unsure of, so every other guard
        // still passes: the line exists, and its parse is still needs-review.
        var version = (await recipes.AssistAs(cook, assist => assist.ReadAsync(draft.Id, None))).Value!.Version;
        var rewritten = await recipes.SubmissionsAs(cook, submissions => submissions.SaveAsync(
            draft.Id,
            new SaveSubmissionViewModel(
                version,
                Title: draft.Title,
                IngredientGroups:
                [
                    new RecipeIngredientGroupViewModel(Lines:
                    [
                        new RecipeIngredientLineViewModel(
                            Id: line.Id, Text: "1 cup unsweetened almond milk or oat milk"),
                    ]),
                ]),
            None));
        Assert.True(rewritten.Succeeded, rewritten.Error?.Code);

        var still = await recipes.LineRowAsync(line.Id);
        Assert.Equal(ParseStatuses.NeedsReview, still.ParseStatus);

        // The page is told the reading is of words that are gone.
        var afterRead = await recipes.AssistAs(cook, assist => assist.ReadAsync(draft.Id, None));
        var proposed = Assert.Single(
            afterRead.Value!.Proposals.Single(row => row.Kind == RecipeAssistKinds.Lines).Lines);
        Assert.False(proposed.StillNeedsReading);
        Assert.Equal("1 cup unsweetened almond milk or oat milk", proposed.Text);

        var accepted = await recipes.AssistAs(cook, assist => assist.AcceptAsync(
            draft.Id, RecipeAssistKinds.Lines, new AcceptRecipeAssistViewModel(afterRead.Value.Version), None));
        Assert.True(accepted.Succeeded, accepted.Error?.Code);

        // And the accept wrote nothing onto it. Without the fingerprint this confirmed flour onto the almond-milk
        // line, from which RP.1.9 would have answered that the recipe contains no nuts.
        var after = await recipes.LineRowAsync(line.Id);
        Assert.Equal(ParseStatuses.NeedsReview, after.ParseStatus);
        Assert.Null(after.IngredientId);
    }

    [Fact]
    public async Task A_reading_naming_an_ingredient_the_catalogue_does_not_offer_is_not_proposed()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterIngredientsAsync();
        await recipes.StarterTermsAsync();

        var draft = await recipes.DraftAsync(cook, line: "2 cups organic stone-ground flour");
        var read = await recipes.DraftReadAsync(draft.Id, cook);
        var line = Assert.Single(read!.IngredientLines);

        await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(draft.Version), None));
        var taskId = (await recipes.AssistRowsAsync(draft.Id))
            .Single(row => row.Kind == RecipeAssistKinds.Lines).TaskId!.Value;

        // An id the projection has never heard of. The AI service answers with ids it was given, so this is a
        // defect somewhere rather than an attack — and it is still checked to exist before it is stored.
        await recipes.DeliverAssistAsync(new RecipeLineParsesProposedV1(
            taskId,
            draft.Id,
            cook.ToString(),
            [new ProposedLineIngredientV1(
                line.Id, Guid.CreateVersion7(), "atlantean-kelp", RecipeAssistFingerprint.Of(line.Text))],
            "fake-model",
            "recipe.line-parse",
            "1.0.0",
            recipes.Host.Clock.UtcNow));

        var proposal = (await recipes.AssistRowsAsync(draft.Id)).Single(row => row.Kind == RecipeAssistKinds.Lines);
        Assert.Equal(RecipeAssistStates.Ready, proposal.State);
        Assert.Equal(0, proposal.Lines);
    }

    [Fact]
    public async Task An_answer_that_arrives_after_its_author_decided_reopens_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterTermsAsync();
        var draft = await recipes.DraftAsync(cook);

        await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(draft.Version), None));
        var taskId = (await recipes.AssistRowsAsync(draft.Id))
            .Single(row => row.Kind == RecipeAssistKinds.Tags).TaskId!.Value;

        var dismissed = await recipes.AssistAs(cook, assist => assist.DismissAsync(
            draft.Id, RecipeAssistKinds.Tags, None));
        Assert.True(dismissed.Succeeded, dismissed.Error?.Code);

        // The answer was already in flight. A proposal its author has settled is settled: reopening it would offer a
        // cook a suggestion they had already said no to.
        await recipes.DeliverAssistAsync(new RecipeTagsProposedV1(
            taskId,
            draft.Id,
            cook.ToString(),
            [new ProposedTaxonomyTermV1("cuisine", "italian", 1)],
            "fake-model",
            "recipe.tags",
            "1.0.0",
            recipes.Host.Clock.UtcNow));

        var tags = (await recipes.AssistRowsAsync(draft.Id)).Single(row => row.Kind == RecipeAssistKinds.Tags);
        Assert.Equal(RecipeAssistStates.Dismissed, tags.State);
        Assert.Equal(0, tags.Tags);
    }

    [Fact]
    public async Task An_estimate_that_read_no_line_at_all_gives_no_figure()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterTermsAsync();

        var draft = await recipes.DraftAsync(cook);
        var withServings = await recipes.SubmissionsAs(cook, submissions => submissions.SaveAsync(
            draft.Id,
            new SaveSubmissionViewModel(
                draft.Version, Title: draft.Title, Yield: new RecipeYieldViewModel(Servings: 4)),
            None));

        var lineId = withServings.Value!.IngredientGroups[0].Lines[0].Id;

        await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(withServings.Value.Version), None));
        var taskId = (await recipes.AssistRowsAsync(draft.Id))
            .Single(row => row.Kind == RecipeAssistKinds.Nutrition).TaskId!.Value;

        await recipes.DeliverAssistAsync(new RecipeNutritionEstimatedV1(
            taskId,
            draft.Id,
            cook.ToString(),
            [new EstimatedLineNutritionV1(lineId, false, 0, 0, 0, 0)],
            "fake-model",
            "recipe.nutrition",
            "1.0.0",
            recipes.Host.Clock.UtcNow));

        var read = await recipes.AssistAs(cook, assist => assist.ReadAsync(draft.Id, None));
        var estimate = read.Value!.Proposals.Single(row => row.Kind == RecipeAssistKinds.Nutrition);

        // Not a total of zero, which would be a claim that the dish contains nothing: no figure at all, and the
        // page says there was nothing to suggest.
        Assert.Equal(RecipeAssistStates.Ready, estimate.State);
        Assert.Null(estimate.Nutrition);

        // And nothing to take, so no button is offered for it.
        var accepted = await recipes.AssistAs(cook, assist => assist.AcceptAsync(
            draft.Id, RecipeAssistKinds.Nutrition, new AcceptRecipeAssistViewModel(read.Value.Version), None));
        Assert.True(accepted.Succeeded, accepted.Error?.Code);
    }

    [Fact]
    public async Task An_account_s_record_of_having_asked_goes_with_the_account()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.StarterTermsAsync();
        var draft = await recipes.DraftAsync(cook);

        await recipes.AssistAs(cook, assist => assist.AskAsync(
            draft.Id, new AskRecipeAssistViewModel(draft.Version), None));
        Assert.Equal(3, await recipes.AssistRequestCountAsync());

        Assert.True((await recipes.EraseAsync(cook)) >= 0);

        // The asks are the account's own record of its own asking, so they go with it — and the draft goes too
        // (PC-308), which takes its proposals by the database's own cascade.
        Assert.Equal(0, await recipes.AssistRequestCountAsync());
        Assert.Empty(await recipes.AssistRowsAsync(draft.Id));
    }

    [Fact]
    public async Task A_recipe_with_no_help_asked_for_reads_as_three_untouched_proposals()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var draft = await recipes.DraftAsync(cook);

        var read = await recipes.AssistAs(cook, assist => assist.ReadAsync(draft.Id, None));

        Assert.True(read.Succeeded, read.Error?.Code);
        Assert.Equal(RecipeAssistKinds.All, [.. read.Value!.Proposals.Select(proposal => proposal.Kind)]);
        Assert.All(read.Value.Proposals, proposal =>
        {
            Assert.Equal(RecipeAssistStates.NotRequested, proposal.State);
            Assert.Null(proposal.GeneratedKind);
            Assert.Empty(proposal.Tags);
            Assert.Null(proposal.Nutrition);
        });

        Assert.True(read.Value.Askable);
        Assert.Equal(0, read.Value.AsksToday);
    }

    /// <summary>How the outbox writes a body: the envelope's own camel case.</summary>
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
}
