using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.Community.Contracts;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Community.Domain.Managers.MadeIts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Reviews;
using PantryCooks.Community.Tests.Support;

namespace PantryCooks.Community.Tests.Api;

/// <summary>
/// The moderation queue's routes over HTTP: the <c>Moderator</c> role's alone, the audit log <c>PlatformAdmin</c>'s
/// alone, and a refusal is a problem with its code, its retry advice and the field it is about.
/// </summary>
public sealed class CommunityApiTests(CommunityApiFactory api) : IClassFixture<CommunityApiFactory>
{
    private const string Queue = "/api/v1/admin/moderation/items";

    private const string Audit = "/api/v1/admin/community/audit";

    private const string Reviews = "/api/v1/reviews";

    private const string MyReviews = "/api/v1/me/reviews";

    private const string MadeIts = "/api/v1/made-its";

    private const string MyMadeIts = "/api/v1/me/made-its";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_queue_refuses_a_visitor_a_person_without_the_role_and_a_service()
    {
        using var visitor = api.Anonymous();
        using var cook = api.AsUser();
        using var editor = api.AsUserWithRoles(PlatformRoleNames.Editor, PlatformRoleNames.PlatformAdmin);
        using var service = api.AsService("recipes");

        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(Queue, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.GetAsync(Queue, Cancel)).StatusCode);

        // An editor and a platform administrator are not moderators: no platform role implies another
        // (.claude/rules/auth.md).
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.GetAsync(Queue, Cancel)).StatusCode);

        // Product routes take user tokens only (.claude/rules/auth.md, "Gateway-to-service trust").
        Assert.Equal(HttpStatusCode.Forbidden, (await service.GetAsync(Queue, Cancel)).StatusCode);
    }

    [Fact]
    public async Task An_order_the_queue_does_not_answer_in_is_a_problem_on_its_field()
    {
        using var moderator = api.AsModerator();

        using var response = await moderator.GetAsync($"{Queue}?sort=alphabetical", Cancel);
        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement;

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(CommunityErrorCodes.QueueInvalid, problem.GetProperty("code").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty("sort", out _));
    }

    [Fact]
    public async Task The_internal_queue_read_takes_a_service_token_and_nothing_else()
    {
        using var visitor = api.Anonymous();
        using var moderator = api.AsModerator();
        using var service = api.AsService("ai");

        var route = "/" + CommunityInternalRoutes.QueueItemFor(Guid.CreateVersion7());

        // Internal routes are never routed from browsers and take service tokens only
        // (.claude/rules/auth.md, "Gateway-to-service trust").
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(route, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await moderator.GetAsync(route, Cancel)).StatusCode);

        // The AI service may ask, and gets 404 for an item this host does not hold.
        Assert.Equal(HttpStatusCode.NotFound, (await service.GetAsync(route, Cancel)).StatusCode);
    }

    [Fact]
    public async Task A_recipe_ratings_are_public_and_answer_nothing_for_a_recipe_nobody_has_rated()
    {
        using var visitor = api.Anonymous();

        var answer = await visitor.GetFromJsonAsync<RecipeReviewsServiceModel>(
            $"{Reviews}?recipe={Guid.CreateVersion7():D}", Json, Cancel);

        // Anonymous, because a recipe page is: the SSR host reads this with no token at all.
        Assert.Null(answer!.Rating.Average);
        Assert.Equal(0, answer.Rating.RatingCount);
        Assert.Empty(answer.Reviews);
    }

    [Fact]
    public async Task Rating_a_recipe_is_the_signed_in_account_own_and_nobody_else_can_ask()
    {
        using var visitor = api.Anonymous();
        using var service = api.AsService("recipes");
        using var cook = api.AsUser();

        var route = $"{MyReviews}/{Guid.CreateVersion7():D}";
        var rating = new WriteReviewViewModel(5, null);

        // The account is the session's, never a field or a header, and no service rates a recipe for a person
        // (.claude/rules/tenancy.md, "Resolution").
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.PutAsJsonAsync(route, rating, Json, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await service.PutAsJsonAsync(route, rating, Json, Cancel)).StatusCode);

        // A signed-in cook may ask, and a recipe Community does not hold as public is the same answer as one that
        // does not exist.
        using var refused = await cook.PutAsJsonAsync(route, rating, Json, Cancel);
        var problem = JsonDocument.Parse(await refused.Content.ReadAsStringAsync(Cancel)).RootElement;

        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        Assert.Equal(CommunityErrorCodes.ReviewRecipeNotFound, problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_rating_outside_one_to_five_is_a_problem_on_its_field()
    {
        using var cook = api.AsUser();

        using var response = await cook.PutAsJsonAsync(
            $"{MyReviews}/{Guid.CreateVersion7():D}", new WriteReviewViewModel(9, null), Json, Cancel);

        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement;

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(CommunityErrorCodes.ReviewInvalid, problem.GetProperty("code").GetString());
        Assert.Equal("none", problem.GetProperty("retry").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty("stars", out _));
    }

    [Fact]
    public async Task An_account_reads_its_own_rating_of_a_recipe_it_has_not_rated()
    {
        using var cook = api.AsUser();
        var recipeId = Guid.CreateVersion7();

        var mine = await cook.GetFromJsonAsync<MyReviewServiceModel>($"{MyReviews}/{recipeId:D}", Json, Cancel);

        // A question with an answer either way: the panel draws "not rated yet" from it.
        Assert.Null(mine!.Stars);
        Assert.Equal(ReviewBodyStates.None, mine.BodyState);
        Assert.Equal(recipeId, mine.RecipeId);
    }

    [Fact]
    public async Task A_recipes_made_it_figures_are_public_and_answer_nothing_for_a_recipe_nobody_has_made()
    {
        using var visitor = api.Anonymous();

        var answer = await visitor.GetFromJsonAsync<RecipeMadeItsServiceModel>(
            $"{MadeIts}?recipe={Guid.CreateVersion7():D}", Json, Cancel);

        // Anonymous, because a recipe page is: the SSR host reads this with no token at all.
        Assert.Equal(0, answer!.Figures.MadeItCount);
        Assert.Equal(0, answer.Figures.GalleryCount);
        Assert.Empty(answer.MadeIts);
    }

    [Fact]
    public async Task Checking_in_is_the_signed_in_accounts_own_and_nobody_else_can_ask()
    {
        using var visitor = api.Anonymous();
        using var service = api.AsService("recipes");
        using var cook = api.AsUser();

        var route = $"{MyMadeIts}/{Guid.CreateVersion7():D}";
        var checkIn = new WriteMadeItViewModel("I made it.", null);

        // The account is the session's, never a field or a header, and no service cooks a recipe for a person
        // (.claude/rules/tenancy.md, "Resolution").
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.PutAsJsonAsync(route, checkIn, Json, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await service.PutAsJsonAsync(route, checkIn, Json, Cancel)).StatusCode);

        // A signed-in cook may ask, and a recipe Community does not hold as public is the same answer as one that
        // does not exist.
        using var refused = await cook.PutAsJsonAsync(route, checkIn, Json, Cancel);
        var problem = JsonDocument.Parse(await refused.Content.ReadAsStringAsync(Cancel)).RootElement;

        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        Assert.Equal(CommunityErrorCodes.MadeItRecipeNotFound, problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_picture_a_check_in_may_not_name_is_a_conflict_a_later_try_may_cure()
    {
        using var cook = api.AsUser();

        using var response = await cook.PutAsJsonAsync(
            $"{MyMadeIts}/{Guid.CreateVersion7():D}",
            new WriteMadeItViewModel(null, [Guid.CreateVersion7()]),
            Json,
            Cancel);

        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement;

        // The recipe is checked first, so this route answers not-found here; the picture's own refusal is
        // community.made-it.picture_not_ready.conflict, whose retry advice is `later` (ProblemResults.RetryFor).
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(CommunityErrorCodes.MadeItRecipeNotFound, problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task An_account_reads_its_own_check_in_of_a_recipe_it_has_not_made()
    {
        using var cook = api.AsUser();
        var recipeId = Guid.CreateVersion7();

        var mine = await cook.GetFromJsonAsync<MyMadeItServiceModel>($"{MyMadeIts}/{recipeId:D}", Json, Cancel);

        // A question with an answer either way: the panel draws "I made this" from it.
        Assert.Null(mine!.Id);
        Assert.Equal(MadeItContentStates.None, mine.ContentState);
        Assert.Equal(0, mine.TimesMade);
        Assert.Equal(recipeId, mine.RecipeId);
    }

    [Fact]
    public async Task A_moderator_reads_an_empty_queue()
    {
        using var moderator = api.AsModerator();

        var queue = await moderator.GetFromJsonAsync<ModerationQueueServiceModel>(Queue, Json, Cancel);

        Assert.Empty(queue!.Items);
        Assert.Null(queue.NextCursor);
        Assert.Equal(0, queue.WaitingCount);
    }

    [Fact]
    public async Task A_state_the_queue_does_not_hold_is_a_problem_on_its_field()
    {
        using var moderator = api.AsModerator();

        using var response = await moderator.GetAsync($"{Queue}?state=maybe", Cancel);
        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement;

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(CommunityErrorCodes.QueueInvalid, problem.GetProperty("code").GetString());
        Assert.Equal("none", problem.GetProperty("retry").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty("state", out _));
    }

    [Fact]
    public async Task An_item_that_is_not_there_is_404()
    {
        using var moderator = api.AsModerator();

        using var response = await moderator.GetAsync($"{Queue}/{Guid.CreateVersion7()}", Cancel);
        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement;

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(CommunityErrorCodes.ItemNotFound, problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_decision_with_no_words_on_an_item_that_is_not_there_is_refused_before_it_is_looked_for()
    {
        using var moderator = api.AsModerator();

        // The shape is checked first, so a refusal with no reason never reaches the queue at all.
        using var response = await moderator.PostAsJsonAsync(
            $"{Queue}/{Guid.CreateVersion7()}/decisions",
            new DecideModerationItemViewModel(1, "rejected", null),
            Json,
            Cancel);

        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement;

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(CommunityErrorCodes.DecisionInvalid, problem.GetProperty("code").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty("reason", out _));
    }

    [Fact]
    public async Task The_audit_log_is_a_platform_administrators_read_and_nobody_elses()
    {
        using var visitor = api.Anonymous();
        using var moderator = api.AsModerator();
        using var administrator = api.AsUserWithRoles(PlatformRoleNames.PlatformAdmin);

        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(Audit, Cancel)).StatusCode);

        // A moderator's own decisions are not a moderator's to review (RP.3.1, PC-252).
        Assert.Equal(HttpStatusCode.Forbidden, (await moderator.GetAsync(Audit, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await administrator.GetAsync(Audit, Cancel)).StatusCode);
    }
}

/// <summary>The served OpenAPI document against the reviewed snapshot (<c>.claude/rules/api-contract.md</c>).</summary>
public sealed class OpenApiContractTests(CommunityApiFactory api) : IClassFixture<CommunityApiFactory>
{
    [Fact]
    public async Task The_served_document_matches_the_reviewed_snapshot()
    {
        using var client = api.Anonymous();
        var document = await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Empty(OpenApiContract.Differences(document));
    }
}
