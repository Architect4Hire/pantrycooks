using System.Text.Json;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// Editorial's verdict on a recipe, as Recipes applies it (ED-01, RP.4.2): the one way a recipe becomes tested, the
/// order two verdicts about one recipe are applied in, and the read the test kitchen's desk makes before recording
/// one.
/// </summary>
public class TestKitchenTests
{
    private static CancellationToken None => CancellationToken.None;

    // ---- Applying a verdict --------------------------------------------------------------------------------

    [Fact]
    public async Task A_delivered_verdict_marks_the_recipe_and_republishes_it()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var published = await recipes.PublishedAsync("Focaccia", "focaccia");
        var before = (await PublicationsAsync(recipes, published.Id)).Count;

        var delivered = await recipes.DeliverTestedAsync(published.Id, notes: "A wetter dough than you think.");

        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        var read = await recipes.Public(facade => facade.GetBySlugAsync("focaccia", None));
        Assert.True(read.Value!.TestKitchen.Tested);
        Assert.Equal("A wetter dough than you think.", read.Value.TestKitchen.Notes);

        // Search's index, the hubs and the home feed draw the same badge the page draws, so the publication is
        // restaged with the mark (PC-178).
        var after = await PublicationsAsync(recipes, published.Id);
        Assert.Equal(before + 1, after.Count);
        Assert.True(after[^1].Tested);
    }

    [Fact]
    public async Task A_duplicate_delivery_changes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var published = await recipes.PublishedAsync("Bagels", "bagels");
        var messageId = Guid.CreateVersion7();

        await recipes.DeliverTestedAsync(published.Id, envelope: envelope => envelope.MessageId = messageId);
        var row = await recipes.TestKitchenRowAsync(published.Id);
        var publications = (await PublicationsAsync(recipes, published.Id)).Count;

        var again = await recipes.DeliverTestedAsync(published.Id, envelope: envelope => envelope.MessageId = messageId);

        // The inbox makes a delivery happen once; the revision makes the handler itself idempotent.
        Assert.Equal(DeliveryKind.Completed, again.Kind);
        Assert.Equal(row, await recipes.TestKitchenRowAsync(published.Id));
        Assert.Equal(publications, (await PublicationsAsync(recipes, published.Id)).Count);
    }

    [Fact]
    public async Task A_verdict_no_newer_than_the_one_in_effect_writes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var published = await recipes.PublishedAsync("Rye", "rye");
        await recipes.MarkTestedAsync(published.Id, revision: 3, notes: "Two proves, not one.");

        // The same verdict again, and an older one, each as a fresh message.
        Assert.Equal(TestKitchenApplication.NothingToDo, await recipes.ApplyTestedAsync(published.Id, 3, recipes.Host.Clock.UtcNow));
        Assert.Equal(TestKitchenApplication.NothingToDo, await recipes.ApplyTestedAsync(published.Id, 1, recipes.Host.Clock.UtcNow));

        var row = await recipes.TestKitchenRowAsync(published.Id);
        Assert.Equal((row.TestedAt, "Two proves, not one.", 3L), row);
    }

    [Fact]
    public async Task A_withdrawal_overtaken_by_a_fresh_verdict_does_not_take_the_badge_down()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var published = await recipes.PublishedAsync("Challah", "challah");

        // Out of order, which the broker is free to do: the kitchen withdrew its verdict (2) and then recorded a new
        // one (3), and the newer message arrives first.
        await recipes.MarkTestedAsync(published.Id, revision: 3, notes: "We cooked it again.");
        var publications = (await PublicationsAsync(recipes, published.Id)).Count;
        var late = await recipes.DeliverWithdrawnAsync(published.Id, revision: 2);

        Assert.Equal(DeliveryKind.Completed, late.Kind);

        // Nothing was written at all, so no consumer is told the badge moved either.
        Assert.Equal(publications, (await PublicationsAsync(recipes, published.Id)).Count);

        var read = await recipes.Public(facade => facade.GetBySlugAsync("challah", None));
        Assert.True(read.Value!.TestKitchen.Tested);
        Assert.Equal("We cooked it again.", read.Value.TestKitchen.Notes);
    }

    [Fact]
    public async Task Rewriting_the_notes_of_a_tested_recipe_is_said_for_what_it_is()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var published = await recipes.PublishedAsync("Brioche", "brioche");
        var markedAt = recipes.Host.Clock.UtcNow;
        await recipes.MarkTestedAsync(published.Id, notes: "The first reading.");

        recipes.Host.Clock.Advance(TimeSpan.FromDays(1));
        var applied = await recipes.ApplyTestedAsync(published.Id, 2, markedAt, "A second look.");

        Assert.Equal(TestKitchenApplication.Rewritten, applied);
        Assert.Equal((markedAt, "A second look.", 2L), await recipes.TestKitchenRowAsync(published.Id));
    }

    [Fact]
    public async Task The_kitchens_first_verdict_supersedes_a_mark_this_service_set_itself()
    {
        // The development library marks its samples tested with no verdict behind it (RP.1.17), at revision 0, and
        // the test kitchen's first real verdict about one is revision 1. A seeded mark that had taken revision 1
        // would have swallowed that verdict: Editorial would have answered "tested" with new notes, and the page
        // would have gone on showing the seeder's.
        await using var recipes = await RecipesHost.CreateAsync();
        var published = await recipes.PublishedAsync("Seeded", "seeded");

        Assert.Equal(TestKitchenApplication.Marked, await recipes.SeedTestedAsync(published.Id, "The seeder's words."));
        Assert.Equal((0L), (await recipes.TestKitchenRowAsync(published.Id)).Revision);

        Assert.Equal(
            TestKitchenApplication.Rewritten,
            await recipes.ApplyTestedAsync(published.Id, 1, recipes.Host.Clock.UtcNow, "What the kitchen found."));

        var read = await recipes.Public(facade => facade.GetBySlugAsync("seeded", None));
        Assert.Equal("What the kitchen found.", read.Value!.TestKitchen.Notes);
    }

    [Fact]
    public async Task A_second_delivery_of_one_verdict_under_another_message_id_still_writes_nothing()
    {
        // The inbox makes one delivery happen once; this is the handler's own idempotence, which is what covers a
        // producer that sent the same verdict twice as two messages.
        await using var recipes = await RecipesHost.CreateAsync();
        var published = await recipes.PublishedAsync("Twice", "twice-over");

        await recipes.DeliverTestedAsync(published.Id, notes: "Said once.");
        var row = await recipes.TestKitchenRowAsync(published.Id);
        var publications = (await PublicationsAsync(recipes, published.Id)).Count;

        var again = await recipes.DeliverTestedAsync(published.Id, notes: "Said once.");

        Assert.Equal(DeliveryKind.Completed, again.Kind);
        Assert.Equal(row, await recipes.TestKitchenRowAsync(published.Id));
        Assert.Equal(publications, (await PublicationsAsync(recipes, published.Id)).Count);
    }

    [Fact]
    public async Task A_verdict_with_no_recipe_or_no_revision_is_dead_lettered()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var published = await recipes.PublishedAsync("Pretzels", "pretzels");

        var noRecipe = await recipes.DeliverTestedAsync(Guid.Empty);
        var noRevision = await recipes.DeliverTestedAsync(published.Id, revision: 0);

        // A producer defect no retry cures.
        Assert.Equal(DeliveryKind.DeadLettered, noRecipe.Kind);
        Assert.Equal(DeliveryKind.DeadLettered, noRevision.Kind);
    }

    [Fact]
    public async Task Withdrawing_a_verdict_a_recipe_never_carried_writes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var published = await recipes.PublishedAsync("Untested", "untested");
        var publications = (await PublicationsAsync(recipes, published.Id)).Count;

        // Written and said for what it is: the revision moved, so an older verdict delivered later is still ignored,
        // and nothing a reader sees changed.
        Assert.Equal(TestKitchenApplication.Unchanged, await recipes.ApplyTestedAsync(published.Id, 4));
        Assert.Equal(4L, (await recipes.TestKitchenRowAsync(published.Id)).Revision);

        // The mark was never on, so the page does not change, no consumer is told anything, and nothing is recorded:
        // a revision moving is not something that happened to the recipe.
        Assert.Equal(publications, (await PublicationsAsync(recipes, published.Id)).Count);
        Assert.DoesNotContain(
            await recipes.Host.AdminAuditAsync(),
            row => row.Action.StartsWith("recipes.recipe.test-kitchen", StringComparison.Ordinal));
    }

    // ---- The desk's read of a recipe -----------------------------------------------------------------------

    [Fact]
    public async Task The_desk_reads_a_recipe_by_its_slug_in_any_state()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var draft = await recipes.WithLinesAsync("a-draft", "1 apple");

        // A draft answers: the kitchen cooks a recipe before it is published as well as after.
        var subject = await recipes.TestSubjectAsync("a-draft");

        Assert.NotNull(subject);
        Assert.Equal(draft.Id, subject.RecipeId);
        Assert.Null(subject.TestedAt);
        Assert.Equal(draft.Title, subject.Title);
        Assert.Equal("a-draft", subject.Slug);
        Assert.Equal(RecipeSources.Editorial, subject.Source);
        Assert.Equal(RecipeStatuses.Draft, subject.Status);
    }

    [Fact]
    public async Task A_slug_the_recipe_has_left_still_finds_it_and_answers_the_one_it_is_read_at_now()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var created = await recipes.WithLinesAsync("brioche", "1 egg");
        await recipes.RenameAsync(created, "brioche-loaf");

        var subject = await recipes.TestSubjectAsync("brioche");

        Assert.NotNull(subject);
        Assert.Equal("brioche-loaf", subject.Slug);
    }

    [Theory]
    [InlineData(RecipeSources.Community)]
    [InlineData(RecipeSources.PantryPress)]
    public async Task The_desk_reads_a_recipe_the_kitchen_does_not_test_and_is_told_its_source(string source)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var created = await recipes.WithLinesAsync("not-ours", "1 apple");
        await recipes.ForceSourceAsync(created.Id, source);

        // Recipes answers facts and does not judge them: the desk refuses the verdict, with words a tester can act
        // on, because it knows what the source means.
        var subject = await recipes.TestSubjectAsync("not-ours");

        Assert.NotNull(subject);
        Assert.Equal(source, subject.Source);
    }

    [Theory]
    [InlineData(RecipeSources.Imported)]
    [InlineData(RecipeSources.AiAdapted)]
    public async Task An_accounts_private_copy_is_not_the_desks_to_read(string source)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var created = await recipes.WithLinesAsync("a-private-copy", "1 apple");
        await recipes.ForceSourceAsync(created.Id, source);

        // One account's own, which no platform role reads (PC-136), and the answer is the one a recipe that does not
        // exist gets, so the desk cannot learn it is there.
        Assert.Null(await recipes.TestSubjectAsync("a-private-copy"));
        Assert.Null(await recipes.TestSubjectAsync(created.Id));
    }

    [Fact]
    public async Task The_desks_read_carries_a_mark_the_recipe_already_has()
    {
        // A mark with no verdict behind it — RP.1.7's interim route's, or the development library's — is said, so the
        // desk never shows a recipe as untested that every reader sees a badge on.
        await using var recipes = await RecipesHost.CreateAsync();
        var published = await recipes.PublishedAsync("Already marked", "already-marked");
        var markedAt = recipes.Host.Clock.UtcNow;
        await recipes.SeedTestedAsync(published.Id);

        var subject = await recipes.TestSubjectAsync("already-marked");

        Assert.Equal(markedAt, subject!.TestedAt);
    }

    [Fact]
    public async Task A_slug_nobody_has_is_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        Assert.Null(await recipes.TestSubjectAsync("nobody-has-this"));
        Assert.Null(await recipes.TestSubjectAsync(" "));
        Assert.Null(await recipes.TestSubjectAsync(Guid.CreateVersion7()));
    }

    private static async Task<List<RecipeVersionPublishedV1>> PublicationsAsync(RecipesHost recipes, Guid recipeId) =>
        [.. (await recipes.Host.OutboxAsync())
            .Where(row => row.EventType == "Recipes.RecipeVersionPublished.v1")
            .Select(row => JsonSerializer.Deserialize<RecipeVersionPublishedV1>(row.Body, MessageEnvelope.JsonOptions)!)
            .Where(message => message.RecipeId == recipeId)
            .OrderBy(message => message.Revision)];
}
