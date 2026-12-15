using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Community.Contracts;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// A member's own recipes (CM-01, RP.3.5): writing one, saving a draft, sending it for moderation — and that
/// nothing of it is public before a moderator says so, and nothing of it is another account's.
/// </summary>
public class SubmissionTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    // ---- Whose recipe it is ---------------------------------------------------------------------------------

    [Fact]
    public async Task A_new_submission_is_a_community_draft_written_by_the_session_s_account()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();

        var draft = await recipes.DraftAsync(cook, "My banana bread");

        Assert.Equal(RecipeStatuses.Draft, draft.Status);
        Assert.True(draft.Editable);

        // Not theirs to read until it has a public page.
        Assert.Null(draft.PublishedSlug);

        var row = await recipes.RecipeRowAsync(draft.Id);
        Assert.Equal(RecipeStatuses.Draft, row.Status);
        Assert.Equal(RecipeSources.Community, row.Source);
        Assert.Equal(cook, row.AuthorAccountId);
    }

    [Fact]
    public async Task One_account_s_submission_is_never_another_s_to_read_change_or_send()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var a = Guid.CreateVersion7();
        var b = Guid.CreateVersion7();

        var mine = await recipes.DraftAsync(a, "Mine");

        // B reads, saves and sends A's recipe, and is answered exactly as for a recipe that does not exist: no
        // route tells an inaccessible recipe from a missing one (`.claude/rules/api-contract.md`).
        var read = await recipes.SubmissionsAs(b, submissions => submissions.GetAsync(mine.Id, None));
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, read.Error?.Code);

        var saved = await recipes.SubmissionsAs(b, submissions => submissions.SaveAsync(
            mine.Id, new SaveSubmissionViewModel(mine.Version, Title: "Theirs now"), None));
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, saved.Error?.Code);

        var sent = await recipes.SubmissionsAs(b, submissions => submissions.SubmitAsync(
            mine.Id, new SubmitRecipeViewModel(mine.Version), None));
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, sent.Error?.Code);

        // B's own list holds nothing of A's, and A's recipe is untouched.
        var theirs = await recipes.SubmissionsAs(b, submissions => submissions.ListAsync(null, null, None));
        Assert.True(theirs.Succeeded, theirs.Error?.Code);
        Assert.Empty(theirs.Value!.Items);

        var row = await recipes.RecipeRowAsync(mine.Id);
        Assert.Equal("Mine", (await recipes.SubmissionsAs(a, s => s.GetAsync(mine.Id, None))).Value!.Title);
        Assert.Equal(RecipeStatuses.Draft, row.Status);
    }

    [Fact]
    public async Task An_editorial_recipe_is_not_a_submission_even_to_the_account_that_wrote_it()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        // The host's default session is the editorial desk's, so this recipe's author really is that account.
        var editorial = await recipes.Editor(admin => admin.CreateAsync(new CreateRecipeViewModel("Desk", "desk"), None));
        Assert.True(editorial.Succeeded, editorial.Error?.Code);

        var read = await recipes.SubmissionsAs(
            recipes.EditorAccountId, submissions => submissions.GetAsync(editorial.Value!.Id, None));

        Assert.Equal(RecipeErrorCodes.RecipeNotFound, read.Error?.Code);
    }

    [Fact]
    public async Task A_request_without_a_session_and_a_service_s_request_are_answered_as_a_missing_recipe()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var draft = await recipes.DraftAsync(cook, "Mine");

        recipes.Caller.Anonymous();
        Assert.Equal(
            RecipeErrorCodes.RecipeNotFound,
            (await recipes.Submissions(submissions => submissions.GetAsync(draft.Id, None))).Error?.Code);

        // No service writes a person's recipe for them (`.claude/rules/tenancy.md`, "Resolution").
        recipes.Caller.Service("search");
        Assert.Equal(
            RecipeErrorCodes.RecipeNotFound,
            (await recipes.Submissions(submissions => submissions.CreateAsync(
                new CreateSubmissionViewModel(Title: "By a service"), None))).Error?.Code);
    }

    // ---- Nothing public before moderation -------------------------------------------------------------------

    [Fact]
    public async Task Sending_a_recipe_makes_it_submitted_tells_the_queue_and_publishes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var draft = await recipes.DraftAsync(cook, "Sourdough");

        var sent = await recipes.SubmissionsAs(cook, submissions => submissions.SubmitAsync(
            draft.Id, new SubmitRecipeViewModel(draft.Version), None));

        Assert.True(sent.Succeeded, sent.Error?.Code);
        Assert.Equal(RecipeStatuses.Submitted, sent.Value!.Status);

        // With the moderators, so no longer the author's to change: the server's answer, not the page's reasoning.
        Assert.False(sent.Value.Editable);
        Assert.Null(sent.Value.PublishedSlug);

        // Nothing public: the recipe's own public read still answers as for a recipe that does not exist.
        var slug = (await recipes.SlugRowsAsync()).Single(row => row.RecipeId == draft.Id).Slug;
        Assert.Equal(
            RecipeErrorCodes.RecipeNotFound,
            (await recipes.Public(read => read.GetBySlugAsync(slug, None))).Error?.Code);

        // One message, in the outbox, written by the transaction that moved the state (`.claude/rules/messaging.md`).
        var outbox = await recipes.Host.OutboxAsync();
        var message = Assert.Single(outbox, row => row.EventType == "Recipes.RecipeSubmitted.v1");
        var body = JsonSerializer.Deserialize<RecipeSubmittedV1>(
            message.Body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        Assert.Equal(draft.Id, body.RecipeId);
        Assert.Equal("Sourdough", body.Title);
        Assert.Equal(cook.ToString(), body.AuthorAccountId);

        // The version the queue is told is the one the row now holds, so a decision about it matches (RP.3.2).
        var row = await recipes.RecipeRowAsync(draft.Id);
        Assert.Equal(row.Version, body.Version);

        // And nothing was staged for Search or anyone else: a submitted recipe is no one's to index.
        Assert.DoesNotContain(outbox, published => published.EventType == "Recipes.RecipeVersionPublished.v1");
    }

    [Fact]
    public async Task A_moderator_s_approval_is_what_publishes_a_submission()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var draft = await recipes.DraftAsync(cook, "Chana masala");

        var sent = await recipes.SubmissionsAs(cook, submissions => submissions.SubmitAsync(
            draft.Id, new SubmitRecipeViewModel(draft.Version), None));
        Assert.True(sent.Succeeded, sent.Error?.Code);

        // A consumer acts as the service, not as the cook whose session just sent the recipe
        // (`.claude/rules/auth.md`, "Gateway-to-service trust").
        recipes.Caller.Service(RecipesService.Name);

        var delivered = await recipes.Host.DeliverAsync(new ModerationDecidedV1(
            Guid.CreateVersion7(),
            ModerationKinds.RecipeSubmission,
            RecipesService.Name,
            draft.Id,
            sent.Value!.Version,
            ModerationDecisions.Approved,
            recipes.Host.Clock.UtcNow));

        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        var row = await recipes.RecipeRowAsync(draft.Id);
        Assert.Equal(RecipeStatuses.Published, row.Status);

        // And now, and only now, the author is given the slug its public page is read by.
        var published = await recipes.SubmissionsAs(cook, submissions => submissions.GetAsync(draft.Id, None));
        Assert.Equal("chana-masala", published.Value!.PublishedSlug);
        Assert.False(published.Value.Editable);
    }

    [Fact]
    public async Task A_recipe_with_the_moderators_or_already_public_is_not_the_author_s_to_change()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var draft = await recipes.DraftAsync(cook, "Pie");

        var sent = await recipes.SubmissionsAs(cook, submissions => submissions.SubmitAsync(
            draft.Id, new SubmitRecipeViewModel(draft.Version), None));
        Assert.True(sent.Succeeded, sent.Error?.Code);

        var saved = await recipes.SubmissionsAs(cook, submissions => submissions.SaveAsync(
            draft.Id, new SaveSubmissionViewModel(sent.Value!.Version, Title: "Pie, changed"), None));
        Assert.Equal(SubmissionErrorCodes.NotEditable, saved.Error?.Code);

        // Sending it again changes nothing and answers the submission, so a lost answer is not a second queue row.
        var again = await recipes.SubmissionsAs(cook, submissions => submissions.SubmitAsync(
            draft.Id, new SubmitRecipeViewModel(draft.Version), None));
        Assert.True(again.Succeeded, again.Error?.Code);
        Assert.Equal(sent.Value.Version, again.Value!.Version);
        Assert.Equal(1, await recipes.SubmissionRowCountAsync());

        Assert.Single(await recipes.Host.OutboxAsync(), row => row.EventType == "Recipes.RecipeSubmitted.v1");
    }

    [Fact]
    public async Task Changes_asked_for_send_the_recipe_back_and_its_author_may_write_it_again()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var draft = await recipes.DraftAsync(cook, "Soup");

        var sent = await recipes.SubmissionsAs(cook, submissions => submissions.SubmitAsync(
            draft.Id, new SubmitRecipeViewModel(draft.Version), None));
        Assert.True(sent.Succeeded, sent.Error?.Code);

        // A consumer acts as the service, not as the cook whose session just sent the recipe
        // (`.claude/rules/auth.md`, "Gateway-to-service trust").
        recipes.Caller.Service(RecipesService.Name);

        var delivered = await recipes.Host.DeliverAsync(new ModerationDecidedV1(
            Guid.CreateVersion7(),
            ModerationKinds.RecipeSubmission,
            RecipesService.Name,
            draft.Id,
            sent.Value!.Version,
            ModerationDecisions.ChangesRequested,
            recipes.Host.Clock.UtcNow));
        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        var back = await recipes.SubmissionsAs(cook, submissions => submissions.GetAsync(draft.Id, None));
        Assert.Equal(RecipeStatuses.Draft, back.Value!.Status);
        Assert.True(back.Value.Editable);

        var saved = await recipes.SubmissionsAs(cook, submissions => submissions.SaveAsync(
            draft.Id, new SaveSubmissionViewModel(back.Value.Version, Title: "Soup, better"), None));
        Assert.True(saved.Succeeded, saved.Error?.Code);

        // Sent again, it is a second row and a second message: it was judged twice (PC-307).
        var resent = await recipes.SubmissionsAs(cook, submissions => submissions.SubmitAsync(
            draft.Id, new SubmitRecipeViewModel(saved.Value!.Version), None));
        Assert.True(resent.Succeeded, resent.Error?.Code);
        Assert.Equal(2, await recipes.SubmissionRowCountAsync());
        Assert.Equal(2, (await recipes.Host.OutboxAsync()).Count(row => row.EventType == "Recipes.RecipeSubmitted.v1"));
    }

    [Fact]
    public async Task A_recipe_with_no_ingredients_or_no_method_is_not_sent()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();

        var bare = await recipes.SubmissionsAs(cook, submissions => submissions.CreateAsync(
            new CreateSubmissionViewModel(Title: "Nothing in it"), None));
        Assert.True(bare.Succeeded, bare.Error?.Code);

        var noLines = await recipes.SubmissionsAs(cook, submissions => submissions.SubmitAsync(
            bare.Value!.Id, new SubmitRecipeViewModel(bare.Value.Version), None));
        Assert.Equal(SubmissionErrorCodes.Incomplete, noLines.Error?.Code);
        Assert.Contains("ingredientGroups", noLines.Error!.FieldErrors!.Keys);

        var withLines = await recipes.SubmissionsAs(cook, submissions => submissions.SaveAsync(
            bare.Value.Id,
            new SaveSubmissionViewModel(
                bare.Value.Version,
                Title: "Nothing in it",
                IngredientGroups: [new RecipeIngredientGroupViewModel(Lines: [new RecipeIngredientLineViewModel(Text: "1 onion")])]),
            None));
        Assert.True(withLines.Succeeded, withLines.Error?.Code);

        var noSteps = await recipes.SubmissionsAs(cook, submissions => submissions.SubmitAsync(
            bare.Value.Id, new SubmitRecipeViewModel(withLines.Value!.Version), None));
        Assert.Equal(SubmissionErrorCodes.Incomplete, noSteps.Error?.Code);
        Assert.Contains("stepGroups", noSteps.Error!.FieldErrors!.Keys);

        Assert.Equal(0, await recipes.SubmissionRowCountAsync());
        Assert.Empty(await recipes.Host.OutboxAsync());
    }

    // ---- The slug the author never chooses ------------------------------------------------------------------

    [Fact]
    public async Task Two_cooks_writing_one_title_both_get_a_recipe()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var a = Guid.CreateVersion7();
        var b = Guid.CreateVersion7();

        var first = await recipes.DraftAsync(a, "Banana bread");
        var second = await recipes.DraftAsync(b, "Banana bread");

        var slugs = await recipes.SlugRowsAsync();
        Assert.Equal("banana-bread", slugs.Single(row => row.RecipeId == first.Id).Slug);
        Assert.Equal("banana-bread-2", slugs.Single(row => row.RecipeId == second.Id).Slug);
    }

    [Fact]
    public async Task Retitling_a_draft_moves_its_slug_and_leaves_no_retired_one_behind()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var draft = await recipes.DraftAsync(cook, "Frist draft");

        Assert.Equal("frist-draft", (await recipes.SlugRowsAsync()).Single(row => row.RecipeId == draft.Id).Slug);

        var saved = await recipes.SubmissionsAs(cook, submissions => submissions.SaveAsync(
            draft.Id, new SaveSubmissionViewModel(draft.Version, Title: "First draft"), None));
        Assert.True(saved.Succeeded, saved.Error?.Code);

        // One row, not two: nothing could ever have linked to a draft, so the slug it leaves is dropped (PC-306).
        var slugs = await recipes.SlugRowsAsync();
        var mine = Assert.Single(slugs, row => row.RecipeId == draft.Id);
        Assert.Equal("first-draft", mine.Slug);
        Assert.True(mine.IsCurrent);
        Assert.DoesNotContain(slugs, row => row.Slug == "frist-draft");

        // And the abandoned title is free again, which is what dropping it rather than retiring it means.
        var other = await recipes.DraftAsync(Guid.CreateVersion7(), "Frist draft");
        Assert.Equal("frist-draft", (await recipes.SlugRowsAsync()).Single(row => row.RecipeId == other.Id).Slug);
    }

    [Fact]
    public async Task A_published_submission_keeps_the_slug_its_page_is_read_by()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var draft = await recipes.DraftAsync(cook, "Chilli");

        var sent = await recipes.SubmissionsAs(cook, submissions => submissions.SubmitAsync(
            draft.Id, new SubmitRecipeViewModel(draft.Version), None));
        Assert.True(sent.Succeeded, sent.Error?.Code);

        recipes.Caller.Service(RecipesService.Name);
        await recipes.Host.DeliverAsync(new ModerationDecidedV1(
            Guid.CreateVersion7(), ModerationKinds.RecipeSubmission, RecipesService.Name, draft.Id,
            sent.Value!.Version, ModerationDecisions.Approved, recipes.Host.Clock.UtcNow));

        var read = await recipes.Public(recipe => recipe.GetBySlugAsync("chilli", None));
        Assert.True(read.Succeeded, read.Error?.Code);
        Assert.Equal(RecipeSources.Community, read.Value!.Source);
        Assert.False(read.Value.TestKitchen.Tested);
    }

    // ---- The allowance --------------------------------------------------------------------------------------

    [Fact]
    public async Task An_account_may_not_pile_up_more_unsent_drafts_than_it_is_allowed()
    {
        await using var recipes = await RecipesHost.CreateAsync(services => services.Configure<SubmissionOptions>(
            options => options.MaxOpenDrafts = 2));

        var cook = Guid.CreateVersion7();
        await recipes.DraftAsync(cook, "One");
        await recipes.DraftAsync(cook, "Two");

        var third = await recipes.SubmissionsAs(cook, submissions => submissions.CreateAsync(
            new CreateSubmissionViewModel(Title: "Three"), None));

        // Not an `.exhausted`: a draft only leaves the count by being sent, so "try later" would be telling a cook
        // to wait for something that never happens (PC-307).
        Assert.Equal(SubmissionErrorCodes.TooManyDrafts, third.Error?.Code);

        // The figures are the caller's own and nobody else's, and the page reads them from its own list.
        var page = await recipes.SubmissionsAs(cook, submissions => submissions.ListAsync(null, null, None));
        Assert.Equal(2, page.Value!.Allowance.DraftsOpen);
        Assert.Equal(2, page.Value.Allowance.DraftLimit);

        // Another account's drafts are not counted against this one.
        var theirs = await recipes.DraftAsync(Guid.CreateVersion7(), "Theirs");
        Assert.Equal(RecipeStatuses.Draft, theirs.Status);
    }

    [Fact]
    public async Task An_account_may_not_send_more_recipes_in_a_day_than_it_is_allowed()
    {
        await using var recipes = await RecipesHost.CreateAsync(services => services.Configure<SubmissionOptions>(
            options => options.MaxSubmissionsADay = 1));

        var cook = Guid.CreateVersion7();
        var first = await recipes.DraftAsync(cook, "One");
        var second = await recipes.DraftAsync(cook, "Two");

        var sent = await recipes.SubmissionsAs(cook, submissions => submissions.SubmitAsync(
            first.Id, new SubmitRecipeViewModel(first.Version), None));
        Assert.True(sent.Succeeded, sent.Error?.Code);

        var refused = await recipes.SubmissionsAs(cook, submissions => submissions.SubmitAsync(
            second.Id, new SubmitRecipeViewModel(second.Version), None));
        Assert.Equal(SubmissionErrorCodes.AllowanceExhausted, refused.Error?.Code);
        Assert.Equal(RecipeStatuses.Draft, (await recipes.RecipeRowAsync(second.Id)).Status);

        // The answer says when another may be sent: a day after the oldest send still in the window, not a day from
        // the refusal (PC-307).
        var page = await recipes.SubmissionsAs(cook, submissions => submissions.ListAsync(null, null, None));
        Assert.Equal(sent.Value!.UpdatedAt + TimeSpan.FromDays(1), page.Value!.Allowance.ResetsAt);

        // Counted from the rows over a rolling day, so a day later the same account may send again.
        recipes.Host.Clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1));

        var later = await recipes.SubmissionsAs(cook, submissions => submissions.SubmitAsync(
            second.Id, new SubmitRecipeViewModel(second.Version), None));
        Assert.True(later.Succeeded, later.Error?.Code);
    }

    [Fact]
    public async Task An_account_that_has_sent_nothing_is_told_of_no_rollover_at_all()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await recipes.DraftAsync(cook, "Unsent");

        var page = await recipes.SubmissionsAs(cook, submissions => submissions.ListAsync(null, null, None));

        Assert.Equal(0, page.Value!.Allowance.SentToday);
        Assert.Null(page.Value.Allowance.ResetsAt);
    }

    [Fact]
    public async Task The_list_s_cursor_does_not_lose_a_draft_its_author_edits_while_paging()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();

        var first = await recipes.DraftAsync(cook, "First");
        recipes.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        var second = await recipes.DraftAsync(cook, "Second");
        recipes.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        var third = await recipes.DraftAsync(cook, "Third");

        var page = await recipes.SubmissionsAs(cook, submissions => submissions.ListAsync(null, 2, None));
        Assert.Equal([third.Id, second.Id], page.Value!.Items.Select(item => item.Id));

        // The oldest draft is edited between the two pages. Paged by when it last changed it would jump to the top,
        // behind the cursor, and never be answered; paged by when it was started it stays where it is.
        recipes.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        var edited = await recipes.SubmissionsAs(cook, submissions => submissions.SaveAsync(
            first.Id, new SaveSubmissionViewModel(first.Version, Title: "First, changed"), None));
        Assert.True(edited.Succeeded, edited.Error?.Code);

        var next = await recipes.SubmissionsAs(
            cook, submissions => submissions.ListAsync(page.Value.NextCursor, 2, None));

        Assert.Equal([first.Id], next.Value!.Items.Select(item => item.Id));
    }

    [Fact]
    public async Task A_slug_two_writers_reached_for_at_once_is_not_answered_as_a_stale_copy()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();

        // The editors' desk holds the slug this title would give, and every suffix the search would try, so the
        // submission's save loses the race it would otherwise win.
        var taken = await recipes.Editor(admin => admin.CreateAsync(
            new CreateRecipeViewModel("Held", "held"), None));
        Assert.True(taken.Succeeded, taken.Error?.Code);

        var draft = await recipes.DraftAsync(cook, "Something else");

        // Renaming the draft to the held title makes the server's own guess collide.
        var saved = await recipes.SubmissionsAs(cook, submissions => submissions.SaveAsync(
            draft.Id, new SaveSubmissionViewModel(draft.Version, Title: "Held"), None));

        // It still saves: the search finds `held-2`, because a suffix is the server's to choose (PC-306).
        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Equal("held-2", (await recipes.SlugRowsAsync()).Single(row => row.RecipeId == draft.Id).Slug);
    }

    // ---- The parse preview ------------------------------------------------------------------------------------

    [Fact]
    public async Task The_preview_reads_a_line_exactly_as_a_save_will_and_writes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();
        var cook = Guid.CreateVersion7();

        var preview = await recipes.SubmissionsAs(cook, submissions => submissions.PreviewLinesAsync(
            new PreviewIngredientLinesViewModel(["2 tbsp olive oil", "   ", "a pinch of nothing-in-the-catalogue"]), None));

        Assert.True(preview.Succeeded, preview.Error?.Code);
        Assert.Equal(3, preview.Value!.Lines.Count);

        var oil = preview.Value.Lines[0];
        Assert.Equal("2 tbsp olive oil", oil.Text);
        Assert.Equal(ParseStatuses.Parsed, oil.Parse.Status);
        Assert.Equal("tbsp", oil.Parse.Structure!.Unit);
        Assert.Equal("olive-oil", oil.Parse.Structure.Ingredient!.Key);


        // A blank line is read as blank rather than refused: a form sends the line its author is halfway through.
        Assert.Equal(string.Empty, preview.Value.Lines[1].Text);

        // An ingredient the catalogue does not have is unknown, never guessed at (PC-143).
        Assert.Equal(ParseStatuses.NeedsReview, preview.Value.Lines[2].Parse.Status);

        // And the save agrees with the preview, which is the point of there being one parser.
        var draft = await recipes.SubmissionsAs(cook, submissions => submissions.CreateAsync(
            new CreateSubmissionViewModel(
                Title: "Dressing",
                IngredientGroups: [new RecipeIngredientGroupViewModel(Lines: [new RecipeIngredientLineViewModel(Text: "2 tbsp olive oil")])]),
            None));

        Assert.True(draft.Succeeded, draft.Error?.Code);
        var saved = draft.Value!.IngredientGroups[0].Lines[0].Parse;
        Assert.Equal(oil.Parse.Status, saved.Status);
        Assert.Equal(oil.Parse.Confidence, saved.Confidence);
        Assert.Equal(oil.Parse.Structure.Ingredient.Key, saved.Structure!.Ingredient!.Key);
    }

    // ---- Pictures ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_member_shows_their_own_photographs_and_nobody_else_s()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var someoneElse = Guid.CreateVersion7();

        var mine = await recipes.ReadyPictureAsync(ownerAccountId: cook);
        var theirs = await recipes.ReadyPictureAsync(ownerAccountId: someoneElse);

        var draft = await recipes.DraftAsync(cook, "With a picture");

        var withMine = await recipes.SubmissionsAs(cook, submissions => submissions.SaveAsync(
            draft.Id, new SaveSubmissionViewModel(draft.Version, Title: "With a picture", HeroPictureAssetId: mine), None));
        Assert.True(withMine.Succeeded, withMine.Error?.Code);
        Assert.Equal(mine, withMine.Value!.HeroPicture!.AssetId);

        var withTheirs = await recipes.SubmissionsAs(cook, submissions => submissions.SaveAsync(
            draft.Id,
            new SaveSubmissionViewModel(withMine.Value.Version, Title: "With a picture", HeroPictureAssetId: theirs),
            None));

        // The same answer as a picture that was never there: a route that told those apart would say whose
        // pictures exist (PC-310).
        Assert.Equal(RecipeErrorCodes.PictureNotReady, withTheirs.Error?.Code);
        Assert.Contains("heroPictureAssetId", withTheirs.Error!.FieldErrors!.Keys);
    }

    // ---- The author's list ------------------------------------------------------------------------------------

    [Fact]
    public async Task The_list_is_the_account_s_own_newest_change_first_and_pages()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();

        var first = await recipes.DraftAsync(cook, "First");
        recipes.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        var second = await recipes.DraftAsync(cook, "Second");
        recipes.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        var third = await recipes.DraftAsync(cook, "Third");

        var page = await recipes.SubmissionsAs(cook, submissions => submissions.ListAsync(null, 2, None));
        Assert.True(page.Succeeded, page.Error?.Code);
        Assert.Equal([third.Id, second.Id], page.Value!.Items.Select(item => item.Id));
        Assert.NotNull(page.Value.NextCursor);

        var next = await recipes.SubmissionsAs(
            cook, submissions => submissions.ListAsync(page.Value.NextCursor, 2, None));
        Assert.Equal([first.Id], next.Value!.Items.Select(item => item.Id));
        Assert.Null(next.Value.NextCursor);
    }

    // ---- An account's deletion --------------------------------------------------------------------------------

    [Fact]
    public async Task Deleting_an_account_takes_its_unsent_drafts_and_keeps_what_was_published()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();

        var unsent = await recipes.DraftAsync(cook, "Never sent");
        var waiting = await recipes.DraftAsync(cook, "Waiting");
        var live = await recipes.DraftAsync(cook, "Live");

        foreach (var draft in new[] { waiting, live })
        {
            var sent = await recipes.SubmissionsAs(cook, submissions => submissions.SubmitAsync(
                draft.Id, new SubmitRecipeViewModel(draft.Version), None));
            Assert.True(sent.Succeeded, sent.Error?.Code);

            if (draft.Id == live.Id)
            {
                recipes.Caller.Service(RecipesService.Name);
                await recipes.Host.DeliverAsync(new ModerationDecidedV1(
                    Guid.CreateVersion7(), ModerationKinds.RecipeSubmission, RecipesService.Name, draft.Id,
                    sent.Value!.Version, ModerationDecisions.Approved, recipes.Host.Clock.UtcNow));
            }
        }

        Assert.Equal(2, await recipes.SubmissionRowCountAsync());

        await recipes.EraseAsync(cook);

        // The published recipe stays and loses its byline: the page and moderation's record of it outlive the
        // person (PC-137).
        var kept = await recipes.RecipeRowAsync(live.Id);
        Assert.Equal(RecipeStatuses.Published, kept.Status);
        Assert.Null(kept.AuthorAccountId);
        Assert.True((await recipes.Public(read => read.GetBySlugAsync("live", None))).Succeeded);

        // The drafts, sent and unsent, go with the account: a draft nobody can read, send or publish is not content
        // the platform keeps (PC-308).
        var slugs = await recipes.SlugRowsAsync();
        Assert.DoesNotContain(slugs, row => row.RecipeId == unsent.Id);
        Assert.DoesNotContain(slugs, row => row.RecipeId == waiting.Id);

        // And so does every record of the account having sent one.
        Assert.Equal(0, await recipes.SubmissionRowCountAsync());
    }

    // ---- The funnel ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task One_recipe_sent_is_one_row_in_the_funnel_and_a_refusal_is_none()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();

        var bare = await recipes.SubmissionsAs(cook, submissions => submissions.CreateAsync(
            new CreateSubmissionViewModel(Title: "Nothing in it"), None));
        Assert.True(bare.Succeeded, bare.Error?.Code);

        // A refused send did nothing worth measuring (`.claude/rules/analytics.md`).
        await recipes.SubmissionsAs(cook, submissions => submissions.SubmitAsync(
            bare.Value!.Id, new SubmitRecipeViewModel(bare.Value.Version), None));

        await recipes.Host.WriteAnalyticsAsync();
        Assert.DoesNotContain(
            await recipes.Host.AnalyticsAsync(), row => row.EventName == AnalyticsEventNames.RecipeSubmitted);

        var draft = await recipes.DraftAsync(cook, "Sent");
        var sent = await recipes.SubmissionsAs(cook, submissions => submissions.SubmitAsync(
            draft.Id, new SubmitRecipeViewModel(draft.Version), None));
        Assert.True(sent.Succeeded, sent.Error?.Code);

        await recipes.Host.WriteAnalyticsAsync();
        var recorded = Assert.Single(
            await recipes.Host.AnalyticsAsync(), row => row.EventName == AnalyticsEventNames.RecipeSubmitted);

        // The account is not on the row: Recipes has not declared ErasesAnalyticsAccounts, so every row of its own
        // is an anonymous count whatever the caller consented to (PC-82).
        Assert.Null(recorded.AccountId);
    }
}
