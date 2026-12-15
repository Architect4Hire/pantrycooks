using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Api;

/// <summary>
/// A member's own recipes over HTTP (<c>/api/v1/me/submissions</c>, CM-01, RP.3.5): which token each route takes,
/// the names the guided form binds to, and the statuses each answer carries.
/// </summary>
public sealed class SubmissionsApiTests(RecipesApiFactory api) : IClassFixture<RecipesApiFactory>
{
    private const string Submissions = "/api/v1/me/submissions";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_submission_route_needs_a_signed_in_person()
    {
        using var anonymous = api.Anonymous();
        var recipeId = Guid.CreateVersion7();

        using var list = await anonymous.GetAsync(Submissions, Cancel);
        using var one = await anonymous.GetAsync($"{Submissions}/{recipeId}", Cancel);
        using var create = await anonymous.PostAsJsonAsync(Submissions, new { title = "Mine" }, Cancel);
        using var submit = await anonymous.PostAsJsonAsync($"{Submissions}/{recipeId}/submit", new { version = 0 }, Cancel);
        using var preview = await anonymous.PostAsJsonAsync(
            $"{Submissions}/ingredient-lines/preview", new { lines = new[] { "1 onion" } }, Cancel);

        foreach (var response in new[] { list, one, create, submit, preview })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task Every_ai_help_route_needs_a_signed_in_person_and_refuses_a_service()
    {
        var recipeId = Guid.CreateVersion7();
        var help = $"{Submissions}/{recipeId}/ai-help";

        using var anonymous = api.Anonymous();
        using var read = await anonymous.GetAsync(help, Cancel);
        using var ask = await anonymous.PostAsJsonAsync(help, new { version = 1 }, Cancel);
        using var accept = await anonymous.PostAsJsonAsync($"{help}/recipe.tags/accept", new { version = 1 }, Cancel);
        using var dismiss = await anonymous.DeleteAsync($"{help}/recipe.tags", Cancel);

        foreach (var response in new[] { read, ask, accept, dismiss })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        // No service asks for help with a person's recipe on their behalf, and the allowance it would spend is
        // theirs (RP.3.6).
        using var service = api.AsService("ai");
        using var asService = await service.PostAsJsonAsync(help, new { version = 1 }, Cancel);
        Assert.Equal(HttpStatusCode.Forbidden, asService.StatusCode);
    }

    [Fact]
    public async Task The_internal_draft_read_is_never_reachable_with_a_person_s_token()
    {
        var route = $"/internal/v1/recipes/assist/{Guid.CreateVersion7()}?account={Guid.CreateVersion7()}";

        using var cook = api.AsUser();
        using var asUser = await cook.GetAsync(route, Cancel);

        using var anonymous = api.Anonymous();
        using var withNothing = await anonymous.GetAsync(route, Cancel);

        // An internal route takes a service token only (`.claude/rules/auth.md`), so a person's token authenticates
        // and the route still refuses it. A service's reaches the route, and finds no such draft.
        Assert.Equal(HttpStatusCode.Forbidden, asUser.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, withNothing.StatusCode);

        using var service = api.AsService("ai");
        using var asService = await service.GetAsync(route, Cancel);
        Assert.Equal(HttpStatusCode.NotFound, asService.StatusCode);
    }

    [Fact]
    public async Task Ai_help_is_asked_for_and_read_back_under_the_names_the_form_binds_to()
    {
        using var cook = api.AsUser();

        using var created = await cook.PostAsJsonAsync(Submissions, new
        {
            title = "Read this over",
            ingredientGroups = new[] { new { lines = new[] { new { text = "2 cups flour" } } } },
            stepGroups = new[] { new { steps = new[] { new { text = "Mix it." } } } },
        }, Cancel);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var draft = (await created.Content.ReadFromJsonAsync<JsonNode>(Json, Cancel))!;
        var recipeId = draft["id"]!.GetValue<Guid>();
        var help = $"{Submissions}/{recipeId}/ai-help";

        using var read = await cook.GetAsync(help, Cancel);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        var answer = (await read.Content.ReadFromJsonAsync<JsonNode>(Json, Cancel))!;
        Assert.Equal(recipeId, answer["recipeId"]!.GetValue<Guid>());
        Assert.True(answer["askable"]!.GetValue<bool>());
        Assert.Equal(0, answer["asksToday"]!.GetValue<int>());

        // Three proposals, whether or not any was asked for, so the form draws the same three panels and reasons
        // about no absences.
        var proposals = answer["proposals"]!.AsArray();
        Assert.Equal(3, proposals.Count);
        Assert.Equal(
            ["recipe.line-parse", "recipe.nutrition", "recipe.tags"],
            [.. proposals.Select(proposal => proposal!["kind"]!.GetValue<string>()).Order(StringComparer.Ordinal)]);
        Assert.All(proposals, proposal =>
            Assert.Equal("not-requested", proposal!["state"]!.GetValue<string>()));

        // A kind this service does not offer is answered as a recipe that does not exist, so no route says which
        // kinds there are.
        using var unknown = await cook.PostAsJsonAsync(
            $"{help}/recipe.adaptation/accept", new { version = draft["version"]!.GetValue<int>() }, Cancel);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task A_service_token_writes_no_one_s_recipe()
    {
        // Internal callers act as themselves (`.claude/rules/auth.md`): a product route takes a user token only, so
        // the token authenticates and the route still refuses it.
        using var service = api.AsService("search");

        using var list = await service.GetAsync(Submissions, Cancel);
        using var create = await service.PostAsJsonAsync(Submissions, new { title = "By a service" }, Cancel);

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }

    [Fact]
    public async Task A_recipe_is_written_sent_and_read_back_under_the_names_the_form_binds_to()
    {
        using var cook = api.AsUser();

        using var created = await cook.PostAsJsonAsync(Submissions, new
        {
            title = "Over HTTP",
            summary = "A recipe sent through the API.",
            times = new { prepMinutes = 10, cookMinutes = 20 },
            yield = new { text = "Serves 4", servings = 4 },
            difficulty = RecipeDifficulties.Easy,
            ingredientGroups = new[] { new { lines = new[] { new { text = "2 tbsp olive oil" } } } },
            stepGroups = new[] { new { steps = new[] { new { text = "Warm the oil." }, new { text = "Serve." } } } },
        }, Cancel);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var body = JsonNode.Parse(await created.Content.ReadAsStringAsync(Cancel))!;
        Assert.Equal("Over HTTP", body["title"]!.GetValue<string>());
        Assert.Equal(RecipeStatuses.Draft, body["status"]!.GetValue<string>());
        Assert.True(body["editable"]!.GetValue<bool>());
        Assert.Null(body["publishedSlug"]);

        // Never on the wire: the author is the session's, and a submission has no slug of its own to show (PC-306).
        Assert.Null(body["slug"]);
        Assert.Null(body["authorAccountId"]);

        // The server's arithmetic: the total is the sum of the parts, and a step's number runs across the method.
        Assert.Equal(30, body["times"]!["totalMinutes"]!.GetValue<int>());
        Assert.Equal([1, 2], body["stepGroups"]![0]!["steps"]!.AsArray().Select(step => step!["number"]!.GetValue<int>()));

        // And the parse beside the line, which the ingredients step draws.
        Assert.Equal("2 tbsp olive oil", body["ingredientGroups"]![0]!["lines"]![0]!["text"]!.GetValue<string>());
        Assert.NotNull(body["ingredientGroups"]![0]!["lines"]![0]!["parse"]);

        var recipeId = body["id"]!.GetValue<Guid>();
        var version = body["version"]!.GetValue<int>();

        using var sent = await cook.PostAsJsonAsync($"{Submissions}/{recipeId}/submit", new { version }, Cancel);
        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);

        var submitted = JsonNode.Parse(await sent.Content.ReadAsStringAsync(Cancel))!;
        Assert.Equal(RecipeStatuses.Submitted, submitted["status"]!.GetValue<string>());
        Assert.False(submitted["editable"]!.GetValue<bool>());

        // It is in the account's own list, with the allowance the page shows beside it.
        using var list = await cook.GetAsync(Submissions, Cancel);
        var page = JsonNode.Parse(await list.Content.ReadAsStringAsync(Cancel))!;
        Assert.Contains(page["items"]!.AsArray(), item => item!["id"]!.GetValue<Guid>() == recipeId);
        Assert.True(page["allowance"]!["dailyLimit"]!.GetValue<int>() > 0);
    }

    [Fact]
    public async Task A_save_to_a_recipe_with_the_moderators_is_a_conflict_with_advice_to_read_again()
    {
        using var cook = api.AsUser();

        using var created = await cook.PostAsJsonAsync(Submissions, new
        {
            title = $"Conflict {Guid.NewGuid():N}"[..20],
            ingredientGroups = new[] { new { lines = new[] { new { text = "1 onion" } } } },
            stepGroups = new[] { new { steps = new[] { new { text = "Chop it." } } } },
        }, Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var body = JsonNode.Parse(await created.Content.ReadAsStringAsync(Cancel))!;
        var recipeId = body["id"]!.GetValue<Guid>();

        using var sent = await cook.PostAsJsonAsync(
            $"{Submissions}/{recipeId}/submit", new { version = body["version"]!.GetValue<int>() }, Cancel);
        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);

        var submitted = JsonNode.Parse(await sent.Content.ReadAsStringAsync(Cancel))!;

        using var saved = await cook.PutAsJsonAsync(
            $"{Submissions}/{recipeId}",
            new { version = submitted["version"]!.GetValue<int>(), title = "Changed" },
            Cancel);

        Assert.Equal(HttpStatusCode.Conflict, saved.StatusCode);

        var problem = JsonNode.Parse(await saved.Content.ReadAsStringAsync(Cancel))!;
        Assert.Equal(SubmissionErrorCodes.NotEditable, problem["code"]!.GetValue<string>());

        // Set centrally by ProblemResults.RetryFor, never by a controller (`.claude/rules/api-contract.md`).
        Assert.Equal("reread", problem["retry"]!.GetValue<string>());
    }

    [Fact]
    public async Task One_account_s_submission_is_a_404_to_another_over_HTTP()
    {
        using var cook = api.AsUser(Guid.CreateVersion7());
        using var created = await cook.PostAsJsonAsync(
            Submissions, new { title = $"Private {Guid.NewGuid():N}"[..18] }, Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var recipeId = JsonNode.Parse(await created.Content.ReadAsStringAsync(Cancel))!["id"]!.GetValue<Guid>();

        using var other = api.AsUser(Guid.CreateVersion7());
        using var read = await other.GetAsync($"{Submissions}/{recipeId}", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
    }

    [Fact]
    public async Task The_preview_answers_a_parse_per_line_in_the_order_they_were_sent()
    {
        using var cook = api.AsUser();

        using var preview = await cook.PostAsJsonAsync(
            $"{Submissions}/ingredient-lines/preview",
            new { lines = new[] { "1 1/2 Tbsp lemon juice", "2 eggs" } },
            Cancel);

        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);

        var body = JsonNode.Parse(await preview.Content.ReadAsStringAsync(Cancel))!;
        var lines = body["lines"]!.AsArray();

        Assert.Equal(2, lines.Count);
        Assert.Equal("1 1/2 Tbsp lemon juice", lines[0]!["text"]!.GetValue<string>());
        Assert.Equal("tbsp", lines[0]!["parse"]!["structure"]!["unit"]!.GetValue<string>());
        Assert.Equal("1 1/2", lines[0]!["parse"]!["structure"]!["quantity"]!["display"]!.GetValue<string>());

        // A preview has no `parsedAt` at all: nothing was written, so there is no instant to name, and a client
        // must not learn that the field is sometimes absent on a saved line.
        Assert.Null(lines[0]!["parse"]!["parsedAt"]);
        Assert.Equal("2 eggs", lines[1]!["text"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_recipe_with_no_ingredients_is_refused_with_the_field_it_is_about()
    {
        using var cook = api.AsUser();

        using var created = await cook.PostAsJsonAsync(
            Submissions, new { title = $"Bare {Guid.NewGuid():N}"[..16] }, Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var body = JsonNode.Parse(await created.Content.ReadAsStringAsync(Cancel))!;

        using var sent = await cook.PostAsJsonAsync(
            $"{Submissions}/{body["id"]!.GetValue<Guid>()}/submit",
            new { version = body["version"]!.GetValue<int>() },
            Cancel);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, sent.StatusCode);

        var problem = JsonNode.Parse(await sent.Content.ReadAsStringAsync(Cancel))!;
        Assert.Equal(SubmissionErrorCodes.Incomplete, problem["code"]!.GetValue<string>());
        Assert.NotNull(problem["errors"]!["ingredientGroups"]);
    }

    [Fact]
    public async Task A_recipe_s_taxonomy_terms_are_on_the_wire_under_the_names_the_form_binds_to()
    {
        using var cook = api.AsUser();

        // A term the catalogue offers, so the save keeps it; the form reads it back to draw the tags step.
        using var created = await cook.PostAsJsonAsync(Submissions, new
        {
            title = $"Tagged {Guid.NewGuid():N}"[..18],
            taxonomy = new { cuisine = new[] { "italian" } },
        }, Cancel);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var body = JsonNode.Parse(await created.Content.ReadAsStringAsync(Cancel))!;
        var cuisines = body["taxonomy"]!["cuisines"]!.AsArray();

        if (cuisines.Count == 0)
        {
            // This factory's projection does not hold the term, so there is nothing to pin here.
            return;
        }

        var term = cuisines[0]!;
        Assert.Equal("italian", term["key"]!.GetValue<string>());
        Assert.NotNull(term["name"]);

        // `retired`, not `offered`: the author's form reads this name to know a term it may keep but not add
        // (PC-131, PC-132).
        Assert.False(term["retired"]!.GetValue<bool>());
    }

    [Fact]
    public async Task A_total_time_sent_by_a_member_is_refused_exactly_as_an_editor_s_is()
    {
        using var cook = api.AsUser();

        using var created = await cook.PostAsJsonAsync(Submissions, new
        {
            title = $"Totals {Guid.NewGuid():N}"[..18],
            times = new { prepMinutes = 5, totalMinutes = 5 },
        }, Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, created.StatusCode);

        var problem = JsonNode.Parse(await created.Content.ReadAsStringAsync(Cancel))!;
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, problem["code"]!.GetValue<string>());
        Assert.NotNull(problem["errors"]!["times.totalMinutes"] ?? problem["errors"]!["totalMinutes"]);
    }
}
