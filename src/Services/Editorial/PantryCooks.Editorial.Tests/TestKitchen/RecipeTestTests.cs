using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Managers.TestKitchen;
using PantryCooks.Editorial.Domain.Managers.Workflow;
using PantryCooks.Editorial.Tests.Support;

namespace PantryCooks.Editorial.Tests.TestKitchen;

/// <summary>
/// The test kitchen's verdict on a recipe (ED-01, RP.4.2): the mark, the date and the tester's notes, recorded on the
/// editorial desk by the <c>TestKitchen</c> role and published to Recipes, which owns the recipe.
/// </summary>
public class RecipeTestTests
{
    private static CancellationToken None => CancellationToken.None;

    // ---- Recording a verdict -------------------------------------------------------------------------------

    [Fact]
    public async Task The_kitchen_records_a_verdict_and_it_travels_to_recipes_in_the_same_transaction()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("roast-chicken");
        var recordedAt = editorial.Host.Clock.UtcNow;

        var verdict = await editorial.AsTester().RecordedAsync(recipe.RecipeId, notes: "Dry the skin first.");

        Assert.Equal(RecipeTestStates.Tested, verdict.State);
        Assert.Equal(recordedAt, verdict.TestedAt);
        Assert.Equal("Dry the skin first.", verdict.Notes);
        Assert.Equal(editorial.TesterAccountId, verdict.TesterAccountId);
        Assert.Equal(1, verdict.Version);

        // The recipe's own words, copied for this desk's list.
        Assert.Equal("Roast chicken with lemon", verdict.RecipeTitle);
        Assert.Equal("roast-chicken", verdict.RecipeSlug);

        var published = await editorial.EventsAsync();
        var message = Assert.Single(published);
        Assert.Equal("Editorial.RecipeTested.v1", message.EventType);
        Assert.Contains(recipe.RecipeId.ToString("D"), message.Body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Dry the skin first.", message.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_verdict_with_no_notes_is_the_mark_on_its_own()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("plain");

        var verdict = await editorial.AsTester().RecordedAsync(recipe.RecipeId);

        Assert.Equal(RecipeTestStates.Tested, verdict.State);
        Assert.Null(verdict.Notes);
    }

    [Fact]
    public async Task New_notes_on_a_standing_verdict_leave_the_date_the_recipe_became_tested()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("bagels");
        var first = await editorial.AsTester().RecordedAsync(recipe.RecipeId, notes: "Boil for 30 seconds a side.");

        editorial.Host.Clock.Advance(TimeSpan.FromDays(3));
        var rewritten = await editorial.RecordedAsync(recipe.RecipeId, first.Version, "Boil for a minute a side.");

        Assert.Equal(first.TestedAt, rewritten.TestedAt);
        Assert.Equal("Boil for a minute a side.", rewritten.Notes);
        Assert.Equal(2, rewritten.Version);

        // Two verdicts about one recipe, in the order they were made, so Recipes applies the later one.
        var revisions = (await editorial.EventsAsync())
            .Select(row => row.Body.Contains("\"revision\":2", StringComparison.Ordinal))
            .ToList();
        Assert.Equal([false, true], revisions);
    }

    [Fact]
    public async Task A_second_verdict_about_one_recipe_is_one_row_and_not_two()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("one-row");
        var first = await editorial.AsTester().RecordedAsync(recipe.RecipeId);

        await editorial.RecordedAsync(recipe.RecipeId, first.Version, "A second look.");

        var page = await editorial.Kitchen(kitchen => kitchen.ListAsync(null, null, null, None));
        Assert.Single(page.Value!.Tests);
    }

    [Fact]
    public async Task A_verdict_recorded_from_the_wrong_version_is_refused_and_writes_nothing()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("raced");
        var first = await editorial.AsTester().RecordedAsync(recipe.RecipeId, notes: "The first reading.");

        // A second cook who read the verdict before the first one wrote.
        var stale = await editorial.AsTester(editorial.OtherTesterAccountId).Kitchen(kitchen => kitchen.RecordAsync(
            recipe.RecipeId, new RecordRecipeTestViewModel(0, "Mine instead."), None));

        Assert.Equal(RecipeTestErrorCodes.Stale, stale.Error?.Code);
        Assert.Equal("version", Assert.Single(stale.Error!.FieldErrors).Key);

        var row = await editorial.TestRowAsync(recipe.RecipeId);
        Assert.Equal("The first reading.", row.Notes);
        Assert.Equal(first.Version, row.Version);
        Assert.Equal(editorial.TesterAccountId, row.Tester);
    }

    [Fact]
    public async Task Notes_longer_than_the_desk_holds_are_refused_before_recipes_is_asked()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("too-long");
        var asked = editorial.Recipes.Asked;

        var refused = await editorial.AsTester().Kitchen(kitchen => kitchen.RecordAsync(
            recipe.RecipeId,
            new RecordRecipeTestViewModel(0, new string('x', RecipeTestLengths.Notes + 1)),
            None));

        Assert.Equal(RecipeTestErrorCodes.Invalid, refused.Error?.Code);
        Assert.True(refused.Error!.FieldErrors.ContainsKey("notes"));

        // What the desk can refuse on its own, it refuses without spending a hop on another service.
        Assert.Equal(asked, editorial.Recipes.Asked);
    }

    // ---- Which recipes are tested --------------------------------------------------------------------------

    [Theory]
    [InlineData("community")]
    [InlineData("pantrypress")]
    [InlineData("creatorpantry")]
    [InlineData("ai-adapted")]
    public async Task Only_an_editorial_recipe_is_tested(string source)
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("not-ours", source: source);

        var refused = await editorial.AsTester().Kitchen(kitchen => kitchen.RecordAsync(
            recipe.RecipeId, new RecordRecipeTestViewModel(0, null), None));

        Assert.Equal(RecipeTestErrorCodes.NotTestable, refused.Error?.Code);
        Assert.Empty(await editorial.EventsAsync());
    }

    [Fact]
    public async Task A_recipe_recipes_answers_for_nobody_is_not_found()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var missing = await editorial.AsTester().Kitchen(kitchen => kitchen.RecordAsync(
            Guid.CreateVersion7(), new RecordRecipeTestViewModel(0, null), None));

        Assert.Equal(RecipeTestErrorCodes.RecipeNotFound, missing.Error?.Code);
    }

    [Fact]
    public async Task Recipes_being_unreachable_is_said_and_nothing_is_written()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("unreachable");
        editorial.Recipes.Fails = new HttpRequestException("Recipes is down.");

        var refused = await editorial.AsTester().Kitchen(kitchen => kitchen.RecordAsync(
            recipe.RecipeId, new RecordRecipeTestViewModel(0, "Never written."), None));

        // Not a 500 and not a quiet success: the one thing a tester can usefully do is wait and ask again.
        Assert.Equal(RecipeTestErrorCodes.RecipesUnavailable, refused.Error?.Code);
        Assert.Empty(await editorial.EventsAsync());
    }

    // ---- Finding the recipe --------------------------------------------------------------------------------

    [Fact]
    public async Task A_tester_finds_a_recipe_by_the_slug_on_its_page_and_sees_the_verdict_it_carries()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("focaccia", title: "Rosemary focaccia");

        var found = await editorial.AsTester().Kitchen(kitchen => kitchen.FindRecipeAsync("focaccia", None));

        Assert.True(found.Succeeded, found.Error?.Code);
        Assert.Equal(recipe.RecipeId, found.Value!.RecipeId);
        Assert.Equal("Rosemary focaccia", found.Value.Title);
        Assert.Equal("published", found.Value.Status);
        Assert.Null(found.Value.Test);

        await editorial.RecordedAsync(recipe.RecipeId, notes: "A wetter dough than you think.");

        var again = await editorial.Kitchen(kitchen => kitchen.FindRecipeAsync("focaccia", None));
        Assert.Equal("A wetter dough than you think.", again.Value!.Test!.Notes);
    }

    [Fact]
    public async Task A_slug_the_recipe_has_left_still_finds_it()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        editorial.Recipes.Holding("brioche-loaf", retiredSlugs: "brioche");

        var found = await editorial.AsTester().Kitchen(kitchen => kitchen.FindRecipeAsync("brioche", None));

        Assert.True(found.Succeeded, found.Error?.Code);

        // The answer carries the slug it is read at now, not the one that was asked for.
        Assert.Equal("brioche-loaf", found.Value!.Slug);
    }

    // ---- Withdrawing a verdict -----------------------------------------------------------------------------

    [Fact]
    public async Task Withdrawing_takes_the_date_and_the_notes_off_and_keeps_the_row()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("withdrawn");
        var verdict = await editorial.AsTester().RecordedAsync(recipe.RecipeId, notes: "We were wrong about this.");

        var withdrawn = await editorial.Kitchen(kitchen => kitchen.WithdrawAsync(recipe.RecipeId, verdict.Version, None));

        Assert.True(withdrawn.Succeeded, withdrawn.Error?.Code);
        Assert.Equal(RecipeTestStates.Withdrawn, withdrawn.Value!.State);
        Assert.Null(withdrawn.Value.TestedAt);
        Assert.Null(withdrawn.Value.Notes);

        // The row stays, so the next verdict is newer than this one: a deleted row would restart the revision and
        // Recipes would read a fresh test as older than the withdrawal it replaces.
        var row = await editorial.TestRowAsync(recipe.RecipeId);
        Assert.Equal(2, row.Version);

        var messages = await editorial.EventsAsync();
        Assert.Equal(2, messages.Count);
        Assert.Contains("\"testedAt\":null", messages[1].Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_desk_sees_a_mark_the_recipe_carries_with_no_verdict_of_its_own_behind_it()
    {
        // RP.1.7's interim route, and the development library, left marks with no verdict behind them. A desk that
        // showed such a recipe as untested would be telling a tester the opposite of what every reader sees.
        await using var editorial = await EditorialHost.CreateAsync();
        var marked = editorial.Host.Clock.UtcNow.AddDays(-30);
        editorial.Recipes.Holding("already-marked", testedAt: marked);

        var found = await editorial.AsTester().Kitchen(kitchen => kitchen.FindRecipeAsync("already-marked", None));

        Assert.True(found.Succeeded, found.Error?.Code);
        Assert.Null(found.Value!.Test);
        Assert.Equal(marked, found.Value.MarkedAt);
    }

    [Fact]
    public async Task Recording_the_same_notes_again_is_a_write_of_this_desks_own()
    {
        // Editorial records what the kitchen did; Recipes records what changed about the recipe. So a verdict written
        // again with the same words is a row here and nothing there — the two services are answering two questions,
        // and this one is "who said what, and when".
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("again");
        var first = await editorial.AsTester().RecordedAsync(recipe.RecipeId, notes: "The same words.");

        var again = await editorial.RecordedAsync(recipe.RecipeId, first.Version, "The same words.");

        Assert.Equal(2, again.Version);
        Assert.Equal(2, (await editorial.Host.AdminAuditAsync()).Count);
        Assert.Equal(2, (await editorial.EventsAsync()).Count);
    }

    [Fact]
    public async Task Recipes_answering_with_something_the_desk_cannot_read_is_said_the_same_way()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("nonsense");
        editorial.Recipes.Fails = new System.Text.Json.JsonException("Not a recipe.");

        var refused = await editorial.AsTester().Kitchen(kitchen => kitchen.RecordAsync(
            recipe.RecipeId, new RecordRecipeTestViewModel(0, null), None));

        // Not a 500: nothing is written, and asking again is the one thing that helps.
        Assert.Equal(RecipeTestErrorCodes.RecipesUnavailable, refused.Error?.Code);
        Assert.Empty(await editorial.EventsAsync());
    }

    [Fact]
    public async Task Withdrawing_a_verdict_already_withdrawn_writes_nothing_and_publishes_nothing()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("twice");
        var verdict = await editorial.AsTester().RecordedAsync(recipe.RecipeId);
        var first = await editorial.Kitchen(kitchen => kitchen.WithdrawAsync(recipe.RecipeId, verdict.Version, None));
        Assert.True(first.Succeeded, first.Error?.Code);
        var withdrawn = first.Value!;

        var again = await editorial.Kitchen(kitchen => kitchen.WithdrawAsync(recipe.RecipeId, withdrawn.Version, None));

        Assert.True(again.Succeeded, again.Error?.Code);
        Assert.Equal(withdrawn.Version, again.Value!.Version);
        Assert.Equal(2, (await editorial.EventsAsync()).Count);
    }

    [Fact]
    public async Task Withdrawing_what_is_already_withdrawn_answers_it_whatever_version_the_caller_read()
    {
        // Answered before the version is looked at, as a publish and the old mark were (PC-138's rule): a retry whose
        // first answer was lost gets the verdict, not "read it again".
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("retried");
        var verdict = await editorial.AsTester().RecordedAsync(recipe.RecipeId);
        await editorial.Kitchen(kitchen => kitchen.WithdrawAsync(recipe.RecipeId, verdict.Version, None));

        var again = await editorial.Kitchen(kitchen => kitchen.WithdrawAsync(recipe.RecipeId, 99, None));

        Assert.True(again.Succeeded, again.Error?.Code);
        Assert.Equal(RecipeTestStates.Withdrawn, again.Value!.State);
    }

    [Fact]
    public async Task Withdrawing_what_the_kitchen_never_recorded_is_not_found()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("never");

        var missing = await editorial.AsTester().Kitchen(kitchen => kitchen.WithdrawAsync(recipe.RecipeId, 1, None));

        Assert.Equal(RecipeTestErrorCodes.NotFound, missing.Error?.Code);
    }

    [Fact]
    public async Task Taking_a_verdict_back_asks_recipes_nothing()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("no-hop");
        var verdict = await editorial.AsTester().RecordedAsync(recipe.RecipeId);
        var asked = editorial.Recipes.Asked;

        await editorial.Kitchen(kitchen => kitchen.WithdrawAsync(recipe.RecipeId, verdict.Version, None));

        // A kitchen that has changed its mind must not be held up because another service is down.
        Assert.Equal(asked, editorial.Recipes.Asked);
    }

    // ---- Who may do what -----------------------------------------------------------------------------------

    [Theory]
    [InlineData(PlatformRoleNames.Writer)]
    [InlineData(PlatformRoleNames.Editor)]
    [InlineData(PlatformRoleNames.Publisher)]
    public async Task Only_the_test_kitchen_records_a_verdict_and_the_rest_of_the_desk_reads_it(string role)
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("whose");
        var verdict = await editorial.AsTester().RecordedAsync(recipe.RecipeId, notes: "The kitchen's words.");

        editorial.As(Guid.CreateVersion7(), role);

        var refused = await editorial.Kitchen(kitchen => kitchen.RecordAsync(
            recipe.RecipeId, new RecordRecipeTestViewModel(verdict.Version, "Not mine to write."), None));
        var withdrawal = await editorial.Kitchen(kitchen => kitchen.WithdrawAsync(recipe.RecipeId, verdict.Version, None));

        Assert.Equal(EditorialErrorCodes.NotTheirs, refused.Error?.Code);
        Assert.Equal(EditorialErrorCodes.NotTheirs, withdrawal.Error?.Code);

        // Reading is the whole desk's: an editor placing a recipe in an article wants to know whether the kitchen
        // has cooked it. The server says they may not write, so no page reasons about roles.
        var read = await editorial.Kitchen(kitchen => kitchen.GetAsync(recipe.RecipeId, None));
        Assert.True(read.Succeeded, read.Error?.Code);
        Assert.Equal("The kitchen's words.", read.Value!.Notes);
        Assert.False(read.Value.Editable);
    }

    [Fact]
    public async Task A_test_kitchen_cook_is_told_they_may_write()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("editable");
        await editorial.AsTester().RecordedAsync(recipe.RecipeId);

        var read = await editorial.Kitchen(kitchen => kitchen.GetAsync(recipe.RecipeId, None));

        Assert.True(read.Value!.Editable);
    }

    // ---- The desk's own list -------------------------------------------------------------------------------

    [Fact]
    public async Task The_list_is_newest_first_and_narrows_to_one_state()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var kept = editorial.Recipes.Holding("kept");
        var dropped = editorial.Recipes.Holding("dropped");

        var first = await editorial.AsTester().RecordedAsync(kept.RecipeId);
        editorial.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        var second = await editorial.RecordedAsync(dropped.RecipeId);
        editorial.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        await editorial.Kitchen(kitchen => kitchen.WithdrawAsync(dropped.RecipeId, second.Version, None));

        var all = await editorial.Kitchen(kitchen => kitchen.ListAsync(null, null, null, None));
        Assert.Equal([dropped.RecipeId, kept.RecipeId], all.Value!.Tests.Select(test => test.RecipeId));

        var tested = await editorial.Kitchen(kitchen => kitchen.ListAsync(RecipeTestStates.Tested, null, null, None));
        Assert.Equal([kept.RecipeId], tested.Value!.Tests.Select(test => test.RecipeId));
        Assert.Equal(first.TestedAt, Assert.Single(tested.Value.Tests).TestedAt);

        var withdrawn = await editorial.Kitchen(kitchen => kitchen.ListAsync(RecipeTestStates.Withdrawn, null, null, None));
        Assert.Equal([dropped.RecipeId], withdrawn.Value!.Tests.Select(test => test.RecipeId));
    }

    [Fact]
    public async Task A_state_the_kitchen_does_not_hold_is_refused()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var refused = await editorial.AsTester().Kitchen(kitchen => kitchen.ListAsync("published", null, null, None));

        Assert.Equal(EditorialErrorCodes.DeskInvalid, refused.Error?.Code);
    }

    [Fact]
    public async Task The_list_pages_and_its_cursor_is_its_own()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        editorial.AsTester();

        for (var index = 0; index < 3; index++)
        {
            var recipe = editorial.Recipes.Holding($"page-{index}");
            editorial.Host.Clock.Advance(TimeSpan.FromSeconds(1));
            await editorial.RecordedAsync(recipe.RecipeId);
        }

        var first = await editorial.Kitchen(kitchen => kitchen.ListAsync(null, null, 2, None));
        Assert.Equal(2, first.Value!.Tests.Count);
        Assert.NotNull(first.Value.NextCursor);

        var second = await editorial.Kitchen(kitchen => kitchen.ListAsync(null, first.Value.NextCursor, 2, None));
        Assert.Single(second.Value!.Tests);
        Assert.Null(second.Value.NextCursor);

        var nonsense = await editorial.Kitchen(kitchen => kitchen.ListAsync(null, "not-a-cursor", null, None));
        Assert.Equal(EditorialErrorCodes.CursorInvalid, nonsense.Error?.Code);
    }

    // ---- The record of what the kitchen did ------------------------------------------------------------------

    [Fact]
    public async Task Both_the_verdict_and_its_withdrawal_are_audited_as_the_tester()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("audited");
        var verdict = await editorial.AsTester().RecordedAsync(recipe.RecipeId, notes: "The kitchen's words.");

        editorial.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        await editorial.Kitchen(kitchen => kitchen.WithdrawAsync(recipe.RecipeId, verdict.Version, None));

        var rows = await editorial.Host.AdminAuditAsync();

        Assert.Equal(
            [AdminAuditActions.RecipeTestRecorded, AdminAuditActions.RecipeTestWithdrawn],
            rows.Select(row => row.Action));
        Assert.All(rows, row => Assert.Equal(editorial.TesterAccountId, row.ActorAccountId));
        Assert.All(rows, row => Assert.Equal(PlatformRoleNames.TestKitchen, row.ActorRole));
        Assert.All(rows, row => Assert.Equal(recipe.RecipeId, row.SubjectId));

        // Not the kitchen's words: an account's erasure clears an actor, never a sentence (PC-367's rule), and the
        // notes belong to the verdict, where a cook reads them.
        Assert.All(rows, row => Assert.Null(row.Reason));
    }

    [Fact]
    public async Task A_refused_verdict_records_nothing()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("refused");
        await editorial.AsTester().RecordedAsync(recipe.RecipeId);
        var before = await CountAsync(editorial);

        await editorial.Kitchen(kitchen => kitchen.RecordAsync(
            recipe.RecipeId, new RecordRecipeTestViewModel(99, null), None));
        await editorial.Kitchen(kitchen => kitchen.WithdrawAsync(recipe.RecipeId, 99, None));

        Assert.Equal(before, await CountAsync(editorial));
    }

    // ---- The tester's deletion -----------------------------------------------------------------------------

    [Fact]
    public async Task A_deleted_testers_verdicts_keep_what_the_kitchen_found_and_lose_the_name()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("whose-hand");
        await editorial.AsTester().RecordedAsync(recipe.RecipeId, notes: "The kitchen's words.");

        var delivered = await editorial.DeliverDeletionAsync(editorial.TesterAccountId);
        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        var row = await editorial.TestRowAsync(recipe.RecipeId);

        // The verdict is a fact about the recipe; whose hand wrote it is the person's (PC-137's rule). A verdict
        // deleted with its tester would take a badge off a published recipe because somebody closed their account.
        Assert.Null(row.Tester);
        Assert.NotNull(row.TestedAt);
        Assert.Equal("The kitchen's words.", row.Notes);
    }

    [Fact]
    public async Task A_deletion_publishes_nothing_about_the_recipe()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var recipe = editorial.Recipes.Holding("quietly");
        await editorial.AsTester().RecordedAsync(recipe.RecipeId);

        await editorial.DeliverDeletionAsync(editorial.TesterAccountId);

        // One verdict, and no second message: the recipe's mark did not change, only who is named beside it.
        Assert.Single(await editorial.EventsAsync(), row => row.EventType == "Editorial.RecipeTested.v1");
    }

    private static async Task<int> CountAsync(EditorialHost editorial) =>
        (await editorial.Host.AdminAuditAsync()).Count;
}
