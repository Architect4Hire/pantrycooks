using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Community.Contracts;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// What a moderator's decision does to a recipe (RP.3.2, AD-02). A submitted recipe reaches <c>published</c> or
/// <c>hidden</c> on Community's <c>ModerationDecided</c> and nowhere else, and the transition is audited and
/// published (<c>.claude/rules/recipes.md</c>, "Sources and states").
/// </summary>
public class ModerationTests
{
    [Fact]
    public async Task An_approval_publishes_a_submitted_recipe_and_tells_every_consumer()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.WithLinesAsync("courgette-soup", "2 courgettes");
        await recipes.ForceSourceAsync(recipe.Id, RecipeSources.Community, RecipeStatuses.Submitted);

        // A consumer acts as the service, not as a user: the decision was a moderator's, in Community, and reaches
        // Recipes as a message (.claude/rules/auth.md, "Gateway-to-service trust").
        recipes.Caller.Service(RecipesService.Name);

        var applied = await recipes.ApplyModerationAsync(recipe.Id, recipe.Version, ModerationDecisions.Approved);

        Assert.Equal(ModerationApplication.Published, applied);

        var row = await recipes.ProvenanceRowAsync(recipe.Id);
        Assert.Equal(RecipeSources.Community, row.Source);

        var read = await recipes.Public(facade => facade.GetBySlugAsync("courgette-soup", CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);

        // What a published recipe now shows, so Search indexes it (PC-178).
        Assert.Contains(
            await recipes.Host.OutboxAsync(),
            message => message.EventType == "Recipes.RecipeVersionPublished.v1");

        // And the trail: who decided what, recorded as the service, because the decision arrived as a message.
        var recorded = Assert.Single(
            await recipes.Host.AdminAuditAsync(),
            entry => entry.Action == AdminAuditActions.RecipeModerationPublished);
        Assert.Equal(recipe.Id, recorded.SubjectId);
        Assert.Equal("courgette-soup", recorded.SubjectKey);
        Assert.Equal(RecipeStatuses.Submitted, recorded.FromState);
        Assert.Equal(RecipeStatuses.Published, recorded.ToState);
        Assert.Equal("service:recipes", recorded.ActorRole);
        Assert.Null(recorded.ActorAccountId);
    }

    [Fact]
    public async Task The_recipes_row_and_the_moderators_own_row_share_a_correlation_id()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.WithLinesAsync("joined-up", "1 onion");
        await recipes.ForceSourceAsync(recipe.Id, RecipeSources.Community, RecipeStatuses.Submitted);
        recipes.Caller.Service(RecipesService.Name);

        // Recipes records its own transition as the service, because the decision reached it as a message: the
        // moderator and their role are named in Community's row (PC-265). The two slices are matched by the
        // correlation id the decision's request began, which the message carries and the handler records.
        const string correlation = "f00dc0ffee0000000000000000000001";
        var delivered = await recipes.DeliverModerationAsync(
            recipe.Id, recipe.Version, ModerationDecisions.Approved, envelope => envelope.CorrelationId = correlation);

        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        var recorded = Assert.Single(
            await recipes.Host.AdminAuditAsync(),
            entry => entry.Action == AdminAuditActions.RecipeModerationPublished);

        Assert.Equal(correlation, recorded.CorrelationId);
        Assert.Equal("service:recipes", recorded.ActorRole);
        Assert.Null(recorded.ActorAccountId);
    }

    [Fact]
    public async Task A_refusal_of_a_submission_hides_it_and_publishes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.WithLinesAsync("someone-elses", "1 onion");
        await recipes.ForceSourceAsync(recipe.Id, RecipeSources.Community, RecipeStatuses.Submitted);

        var applied = await recipes.ApplyModerationAsync(recipe.Id, recipe.Version, ModerationDecisions.Rejected);

        Assert.Equal(ModerationApplication.Hidden, applied);

        var read = await recipes.Public(facade => facade.GetBySlugAsync("someone-elses", CancellationToken.None));
        Assert.False(read.Succeeded);

        // It was never public, so there is nothing for a consumer to take out of its copy.
        Assert.DoesNotContain(
            await recipes.Host.OutboxAsync(), message => message.EventType == "Recipes.RecipeHidden.v1");

        Assert.Single(
            await recipes.Host.AdminAuditAsync(), entry => entry.Action == AdminAuditActions.RecipeModerationHidden);
    }

    [Fact]
    public async Task A_takedown_of_a_published_recipe_hides_it_and_says_so()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("A good soup", "good-soup");
        await recipes.ForceSourceAsync(recipe.Id, RecipeSources.Community);
        var row = await recipes.ProvenanceRowAsync(recipe.Id);

        var applied = await recipes.ApplyModerationAsync(recipe.Id, row.Version, ModerationDecisions.Rejected);

        Assert.Equal(ModerationApplication.Hidden, applied);

        // 404 publicly (.claude/rules/community.md, "Moderation").
        Assert.False((await recipes.Public(facade => facade.GetBySlugAsync("good-soup", CancellationToken.None))).Succeeded);

        // And the one message that says a recipe a consumer holds must stop being shown.
        var hidden = Assert.Single(
            await recipes.Host.OutboxAsync(), message => message.EventType == "Recipes.RecipeHidden.v1");
        Assert.Equal("recipes-events", hidden.Destination);
        Assert.Contains("\"slug\":\"good-soup\"", hidden.Body, StringComparison.Ordinal);
        Assert.Contains("\"state\":\"hidden\"", hidden.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_hidden_recipes_revision_is_newer_than_its_last_publication()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("A good soup", "good-soup-2");
        var row = await recipes.ProvenanceRowAsync(recipe.Id);

        await recipes.ApplyModerationAsync(recipe.Id, row.Version, ModerationDecisions.Rejected);

        var messages = await recipes.Host.OutboxAsync();
        var published = messages.Last(message => message.EventType == "Recipes.RecipeVersionPublished.v1");
        var hidden = messages.Single(message => message.EventType == "Recipes.RecipeHidden.v1");

        // One sequence about one recipe, so a publication still in flight when it was hidden is the older message.
        Assert.True(RevisionOf(hidden) > RevisionOf(published));
    }

    [Fact]
    public async Task Changes_asked_for_send_a_submission_back_to_its_author()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.WithLinesAsync("halfway", "1 onion");
        await recipes.ForceSourceAsync(recipe.Id, RecipeSources.Community, RecipeStatuses.Submitted);

        var applied = await recipes.ApplyModerationAsync(
            recipe.Id, recipe.Version, ModerationDecisions.ChangesRequested);

        Assert.Equal(ModerationApplication.Returned, applied);
        Assert.False((await recipes.Public(facade => facade.GetBySlugAsync("halfway", CancellationToken.None))).Succeeded);

        var read = await recipes.Editor(editor => editor.GetAsync(recipe.Id, CancellationToken.None));
        Assert.Equal(RecipeStatuses.Draft, read.Value!.Status);

        Assert.Single(
            await recipes.Host.AdminAuditAsync(), entry => entry.Action == AdminAuditActions.RecipeModerationReturned);
    }

    [Fact]
    public async Task A_decision_about_a_version_the_recipe_has_moved_on_from_writes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.WithLinesAsync("moved-on", "1 onion");
        await recipes.ForceSourceAsync(recipe.Id, RecipeSources.Community, RecipeStatuses.Submitted);
        var row = await recipes.ProvenanceRowAsync(recipe.Id);

        var applied = await recipes.ApplyModerationAsync(recipe.Id, row.Version + 1, ModerationDecisions.Approved);

        Assert.Equal(ModerationApplication.NothingToDo, applied);
        Assert.False((await recipes.Public(facade => facade.GetBySlugAsync("moved-on", CancellationToken.None))).Succeeded);
        Assert.DoesNotContain(await recipes.Host.AdminAuditAsync(), entry => entry.Action.Contains("moderation-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_approval_delivered_twice_publishes_once()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.WithLinesAsync("twice", "1 onion");
        await recipes.ForceSourceAsync(recipe.Id, RecipeSources.Community, RecipeStatuses.Submitted);

        var first = await recipes.DeliverModerationAsync(recipe.Id, recipe.Version, ModerationDecisions.Approved);
        Assert.Equal(DeliveryKind.Completed, first.Kind);

        // A different message about the same decision: the recipe is already as it asks, so nothing moves.
        var again = await recipes.DeliverModerationAsync(recipe.Id, recipe.Version, ModerationDecisions.Approved);
        Assert.Equal(DeliveryKind.Completed, again.Kind);

        Assert.Single(
            await recipes.Host.AdminAuditAsync(), entry => entry.Action == AdminAuditActions.RecipeModerationPublished);
    }

    [Fact]
    public async Task A_decision_delivered_about_a_version_the_recipe_has_moved_on_from_records_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.WithLinesAsync("refused-in-handler", "1 onion");
        await recipes.ForceSourceAsync(recipe.Id, RecipeSources.Community, RecipeStatuses.Submitted);
        recipes.Caller.Service(RecipesService.Name);

        // Delivered, so the handler runs inside the consumer host's transaction, which also commits the inbox row:
        // the whole path a real decision travels. Business refuses this one before the data layer is reached, so no
        // row is recorded. The narrower case — a refusal after the row was recorded, which only a race reaches — is
        // what `IAdminAuditLog.Forget` is for, and `AdminAuditRecordingTests` drives it directly (PC-266).
        var delivered = await recipes.DeliverModerationAsync(
            recipe.Id, recipe.Version + 1, ModerationDecisions.Approved);

        Assert.Equal(DeliveryKind.Completed, delivered.Kind);
        Assert.False((await recipes.Public(facade => facade.GetBySlugAsync("refused-in-handler", CancellationToken.None))).Succeeded);
        Assert.DoesNotContain(
            await recipes.Host.AdminAuditAsync(), entry => entry.Action.Contains("moderation-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_decision_about_a_recipe_that_is_not_there_changes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var delivered = await recipes.DeliverModerationAsync(Guid.CreateVersion7(), 1, ModerationDecisions.Approved);

        Assert.Equal(DeliveryKind.Completed, delivered.Kind);
        Assert.DoesNotContain(await recipes.Host.AdminAuditAsync(), entry => entry.Action.Contains("moderation-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_decision_about_something_that_is_not_this_services_is_left_alone()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.WithLinesAsync("not-ours", "1 onion");
        await recipes.ForceSourceAsync(recipe.Id, RecipeSources.Community, RecipeStatuses.Submitted);

        // A review's photograph, say: Community's own, and another service's to act on.
        var delivered = await recipes.DeliverModerationAsync(
            recipe.Id, recipe.Version, ModerationDecisions.Approved, kind: ModerationKinds.Photo, service: "community");

        Assert.Equal(DeliveryKind.Completed, delivered.Kind);
        Assert.False((await recipes.Public(facade => facade.GetBySlugAsync("not-ours", CancellationToken.None))).Succeeded);
        Assert.DoesNotContain(await recipes.Host.AdminAuditAsync(), entry => entry.Action.Contains("moderation-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_decision_that_names_no_recipe_is_dead_lettered()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var delivered = await recipes.DeliverModerationAsync(Guid.Empty, 1, ModerationDecisions.Approved);

        Assert.Equal(DeliveryKind.DeadLettered, delivered.Kind);
    }

    [Theory]
    [InlineData(RecipeSources.Imported)]
    [InlineData(RecipeSources.AiAdapted)]
    public async Task A_private_copy_is_never_published_whatever_a_decision_says(string source)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.WithLinesAsync($"private-{source}", "1 onion");
        await recipes.ForceSourceAsync(recipe.Id, source, RecipeStatuses.Submitted);

        var applied = await recipes.ApplyModerationAsync(recipe.Id, recipe.Version, ModerationDecisions.Approved);

        Assert.Equal(ModerationApplication.NothingToDo, applied);
        Assert.False((await recipes.Public(facade => facade.GetBySlugAsync($"private-{source}", CancellationToken.None))).Succeeded);
        Assert.DoesNotContain(await recipes.Host.AdminAuditAsync(), entry => entry.Action.Contains("moderation-", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(RecipeStatuses.Draft)]
    [InlineData(RecipeStatuses.Retired)]
    public async Task A_refusal_takes_down_what_is_public_and_leaves_everything_else_alone(string status)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.WithLinesAsync($"left-alone-{status}", "1 onion");
        await recipes.ForceSourceAsync(recipe.Id, RecipeSources.Community, status);

        var applied = await recipes.ApplyModerationAsync(recipe.Id, recipe.Version, ModerationDecisions.Rejected);

        // A draft nobody submitted is not hidden by a decision about a submission, and a recipe an editor retired
        // for good is not reopened by moderation (PC-267).
        Assert.Equal(ModerationApplication.NothingToDo, applied);
        Assert.Equal(status, (await recipes.Editor(editor => editor.GetAsync(recipe.Id, CancellationToken.None))).Value!.Status);
        Assert.DoesNotContain(
            await recipes.Host.AdminAuditAsync(), entry => entry.Action.Contains("moderation-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_draft_is_not_published_by_a_decision_about_a_submission()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.WithLinesAsync("still-a-draft", "1 onion");
        await recipes.ForceSourceAsync(recipe.Id, RecipeSources.Community);

        var applied = await recipes.ApplyModerationAsync(recipe.Id, recipe.Version, ModerationDecisions.Approved);

        Assert.Equal(ModerationApplication.NothingToDo, applied);
        Assert.False((await recipes.Public(facade => facade.GetBySlugAsync("still-a-draft", CancellationToken.None))).Succeeded);
    }

    private static long RevisionOf(OutboxRow message) =>
        System.Text.Json.JsonDocument.Parse(message.Body).RootElement.GetProperty("revision").GetInt64();
}
