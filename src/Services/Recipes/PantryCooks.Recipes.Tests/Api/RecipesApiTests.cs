using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Api;

/// <summary>
/// Recipes' routes over HTTP: the read is anyone's, the editors' routes are the <c>Editor</c> role's alone, and a
/// refusal is a problem with its code, its retry advice and the field it is about.
/// </summary>
public sealed class RecipesApiTests(RecipesApiFactory api) : IClassFixture<RecipesApiFactory>
{
    private const string Admin = "/api/v1/admin/recipes";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_visitor_reads_the_sitemap_which_lists_a_published_recipe_and_not_a_draft()
    {
        using var editor = api.AsEditor();
        using var draft = await editor.PostAsJsonAsync(Admin, new { title = "Sitemap Draft Only" }, Cancel);
        var unpublished = await draft.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel);
        using var created = await editor.PostAsJsonAsync(Admin, new { title = "Sitemap Listed Recipe" }, Cancel);
        var recipe = await created.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel);
        using var published = await editor.PostAsJsonAsync(
            $"{Admin}/{recipe!.Id}/publish", new { version = recipe.Version }, Cancel);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);

        // Anyone's, signed in or not: the SSR host reads it with no token at all.
        using var visitor = api.Anonymous();
        var index = await visitor.GetFromJsonAsync<RecipeSitemapIndexServiceModel>("/api/v1/sitemaps/recipes", Json, Cancel);
        Assert.Equal(RecipeSitemapPaging.ProtocolMaximum, index!.PageSize);
        var first = Assert.Single(index.Pages);
        Assert.Equal(1, first.Page);

        var page = await visitor.GetFromJsonAsync<RecipeSitemapPageServiceModel>("/api/v1/sitemaps/recipes/1", Json, Cancel);
        Assert.Contains(page!.Entries, entry => entry.Slug == recipe.Slug);
        Assert.DoesNotContain(page.Entries, entry => entry.Slug == unpublished!.Slug);

        // Past the last page, below the first, or not a number: not found, a problem with the sitemap's own code.
        using var past = await visitor.GetAsync("/api/v1/sitemaps/recipes/2", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, past.StatusCode);
        var problem = await past.Content.ReadFromJsonAsync<JsonObject>(Json, Cancel);
        Assert.Equal(RecipeErrorCodes.SitemapPageNotFound, problem!["code"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync("/api/v1/sitemaps/recipes/0", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync("/api/v1/sitemaps/recipes/two", Cancel)).StatusCode);
        // A page whose offset would overflow is past the last one, not a server error.
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await visitor.GetAsync($"/api/v1/sitemaps/recipes/{int.MaxValue}", Cancel)).StatusCode);
    }

    [Fact]
    public async Task An_editor_creates_a_recipe_publishes_it_and_a_visitor_reads_it()
    {
        var hero = await api.ReadyPictureAsync();

        using var editor = api.AsEditor();
        using var created = await editor.PostAsJsonAsync(
            Admin,
            new
            {
                title = "Weeknight Chicken Traybake",
                summary = "One tray, one hour, no washing up.",
                heroPictureAssetId = hero,
            },
            Cancel);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var recipe = await created.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel);
        Assert.NotNull(recipe);
        Assert.Equal($"/api/v1/admin/recipes/{recipe.Id}", created.Headers.Location?.AbsolutePath);
        Assert.Equal(RecipeStatuses.Draft, recipe.Status);

        using var visitor = api.Anonymous();

        // A draft is not public, and says nothing more than a recipe that does not exist.
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await visitor.GetAsync($"/api/v1/recipes/{recipe.Slug}", Cancel)).StatusCode);

        using var published = await editor.PostAsJsonAsync(
            $"{Admin}/{recipe.Id}/publish", new { version = recipe.Version }, Cancel);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);

        var read = await visitor.GetFromJsonAsync<RecipeServiceModel>($"/api/v1/recipes/{recipe.Slug}", Json, Cancel);
        Assert.NotNull(read);
        Assert.Equal("Weeknight Chicken Traybake", read.Title);
        Assert.Equal(hero, read.HeroPicture!.AssetId);
        Assert.Equal(3, read.HeroPicture.Sources.Count);
        Assert.Null(read.RedirectedFromSlug);
    }

    [Fact]
    public async Task A_recipes_terms_are_sent_as_keys_and_read_as_keys_with_names_under_the_names_a_page_binds_to()
    {
        // Unique keys, because the factory's projection is shared by every test in the class.
        var cuisine = $"cuisine-{Guid.NewGuid():N}";
        var season = $"season-{Guid.NewGuid():N}";
        await api.ProjectTermAsync(TestTerms.Term(Catalog.Contracts.TaxonomyFacets.Cuisine, cuisine, "Persian"));
        await api.ProjectTermAsync(TestTerms.Term(Catalog.Contracts.TaxonomyFacets.Season, season, "Winter"));

        using var editor = api.AsEditor();
        using var created = await editor.PostAsJsonAsync(
            Admin,
            new { title = "Fesenjan", slug = $"fesenjan-{Guid.NewGuid():N}", taxonomy = new { cuisines = new[] { cuisine }, seasons = new[] { season } } },
            Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var recipe = (await created.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel))!;

        using var published = await editor.PostAsJsonAsync($"{Admin}/{recipe.Id}/publish", new { version = recipe.Version }, Cancel);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);

        using var visitor = api.Anonymous();
        var read = JsonNode.Parse(await visitor.GetStringAsync($"/api/v1/recipes/{recipe.Slug}", Cancel))!;
        var taxonomy = read["taxonomy"]!;

        Assert.Equal(cuisine, taxonomy["cuisines"]![0]!["key"]!.GetValue<string>());
        Assert.Equal("Persian", taxonomy["cuisines"]![0]!["name"]!.GetValue<string>());
        Assert.Equal("Winter", taxonomy["seasons"]![0]!["name"]!.GetValue<string>());

        // Every facet is a list, empty when the recipe has none, and never null.
        foreach (var facet in new[] { "cuisines", "courses", "mealTypes", "occasions", "seasons", "mainIngredients", "techniques", "equipment" })
        {
            Assert.NotNull(taxonomy[facet]!.AsArray());
        }

        // The editors' read marks whether each is still offered.
        var forEditors = JsonNode.Parse(await editor.GetStringAsync($"{Admin}/{recipe.Id}", Cancel))!;
        Assert.False(forEditors["taxonomy"]!["cuisines"]![0]!["retired"]!.GetValue<bool>());
    }

    [Fact]
    public async Task A_key_that_is_not_on_the_list_is_refused_under_its_own_path()
    {
        using var editor = api.AsEditor();

        using var refused = await editor.PostAsJsonAsync(
            Admin,
            new { title = "Untagged", slug = $"untagged-{Guid.NewGuid():N}", taxonomy = new { cuisines = new[] { "klingon" }, techniques = new[] { "Braising" } } },
            Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var problem = JsonDocument.Parse(await refused.Content.ReadAsStringAsync(Cancel)).RootElement;
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, problem.GetProperty("code").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty("taxonomy.cuisines[0]", out _));
        Assert.True(problem.GetProperty("errors").TryGetProperty("taxonomy.techniques[0]", out _));
    }

    [Theory]
    [InlineData("\"italian\"")]
    [InlineData("{ \"cuisines\": \"italian\" }")]
    [InlineData("{ \"cuisines\": [ 7 ] }")]
    public async Task A_taxonomy_of_the_wrong_shape_is_refused_before_it_reaches_the_recipe(string taxonomy)
    {
        using var editor = api.AsEditor();
        var slug = $"wire-taxonomy-{Guid.NewGuid():N}";

        using var content = new StringContent(
            $$"""{ "title": "Misshapen", "slug": "{{slug}}", "taxonomy": {{taxonomy}} }""",
            System.Text.Encoding.UTF8,
            "application/json");
        using var refused = await editor.PostAsync(Admin, content, Cancel);

        // ASP.NET's validation problem while the body is read, as for every malformed field in every service — never
        // a 500, and naming the field.
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var problem = JsonDocument.Parse(await refused.Content.ReadAsStringAsync(Cancel)).RootElement;
        Assert.Contains(
            problem.GetProperty("errors").EnumerateObject(),
            error => error.Name.Contains("taxonomy", StringComparison.OrdinalIgnoreCase));

        var page = await editor.GetFromJsonAsync<AdminRecipePageServiceModel>($"{Admin}?q={slug}", Json, Cancel);
        Assert.Empty(page!.Items);
    }

    [Fact]
    public async Task A_renamed_recipe_answers_on_its_old_slug_with_the_canonical_one()
    {
        using var editor = api.AsEditor();
        using var created = await editor.PostAsJsonAsync(
            Admin, new { title = "Lemon Dal", slug = "lemon-dal" }, Cancel);
        var recipe = (await created.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel))!;

        using var published = await editor.PostAsJsonAsync(
            $"{Admin}/{recipe.Id}/publish", new { version = recipe.Version }, Cancel);
        var publishedRecipe = (await published.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel))!;

        using var renamed = await editor.PutAsJsonAsync(
            $"{Admin}/{recipe.Id}",
            new { title = "Lemon and Spinach Dal", slug = "lemon-and-spinach-dal", version = publishedRecipe.Version },
            Cancel);
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);

        using var visitor = api.Anonymous();
        var read = await visitor.GetFromJsonAsync<RecipeServiceModel>("/api/v1/recipes/lemon-dal", Json, Cancel);

        Assert.NotNull(read);
        Assert.Equal("lemon-and-spinach-dal", read.Slug);
        Assert.Equal("lemon-dal", read.RedirectedFromSlug);
    }

    [Fact]
    public async Task The_editors_routes_refuse_a_visitor_a_person_without_the_role_and_a_service()
    {
        using var visitor = api.Anonymous();
        using var cook = api.AsUser();
        using var admin = api.AsUserWithRoles(PlatformRoleNames.PlatformAdmin);
        using var service = api.AsService("search");

        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(Admin, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.GetAsync(Admin, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(Admin, Cancel)).StatusCode);

        // Internal product routes accept only a user token: a service never acts as an editor
        // (.claude/rules/auth.md, "Gateway-to-service trust").
        Assert.Equal(HttpStatusCode.Forbidden, (await service.GetAsync(Admin, Cancel)).StatusCode);

        using var refused = await cook.PostAsJsonAsync(Admin, new { title = "Chicken" }, Cancel);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    [Fact]
    public async Task A_slug_another_recipe_has_used_is_a_conflict_with_no_retry()
    {
        using var editor = api.AsEditor();
        using var first = await editor.PostAsJsonAsync(Admin, new { title = "Taken", slug = "taken-slug" }, Cancel);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        using var second = await editor.PostAsJsonAsync(Admin, new { title = "Also", slug = "taken-slug" }, Cancel);
        var problem = JsonDocument.Parse(await second.Content.ReadAsStringAsync(Cancel)).RootElement;

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(RecipeErrorCodes.SlugTaken, problem.GetProperty("code").GetString());
        Assert.Equal("none", problem.GetProperty("retry").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty("slug", out _));
    }

    [Fact]
    public async Task A_picture_the_pipeline_has_not_finished_is_a_conflict_to_try_again_later()
    {
        using var editor = api.AsEditor();

        using var created = await editor.PostAsJsonAsync(
            Admin,
            new { title = "Still Rendering", slug = "still-rendering", heroPictureAssetId = Guid.CreateVersion7() },
            Cancel);

        var problem = JsonDocument.Parse(await created.Content.ReadAsStringAsync(Cancel)).RootElement;

        Assert.Equal(HttpStatusCode.Conflict, created.StatusCode);
        Assert.Equal(RecipeErrorCodes.PictureNotReady, problem.GetProperty("code").GetString());
        Assert.Equal("later", problem.GetProperty("retry").GetString());
    }

    [Fact]
    public async Task A_save_from_an_older_version_is_a_conflict_to_read_again()
    {
        using var editor = api.AsEditor();
        using var created = await editor.PostAsJsonAsync(Admin, new { title = "Stale", slug = "stale-recipe" }, Cancel);
        var recipe = (await created.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel))!;

        using var ok = await editor.PutAsJsonAsync(
            $"{Admin}/{recipe.Id}", new { title = "Stale Again", version = recipe.Version }, Cancel);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

        using var stale = await editor.PutAsJsonAsync(
            $"{Admin}/{recipe.Id}", new { title = "Third", version = recipe.Version }, Cancel);
        var problem = JsonDocument.Parse(await stale.Content.ReadAsStringAsync(Cancel)).RootElement;

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(RecipeErrorCodes.Stale, problem.GetProperty("code").GetString());
        Assert.Equal("reread", problem.GetProperty("retry").GetString());
    }

    [Fact]
    public async Task An_absent_group_field_and_an_empty_one_are_told_apart_on_the_wire()
    {
        using var editor = api.AsEditor();

        using var created = await editor.PostAsJsonAsync(
            Admin,
            new
            {
                title = "Traybake",
                slug = "wire-traybake",
                ingredientGroups = new object[]
                {
                    new { name = "For the tray", lines = new object[] { new { text = "6 chicken thighs" } } },
                },
                stepGroups = new object[]
                {
                    new { name = "Roast", steps = new object[] { new { text = "Roast it." } } },
                },
            },
            Cancel);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var recipe = (await created.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel))!;
        Assert.Empty(recipe.Warnings);

        // Absent: the JSON has no such property at all, which has to reach the facade as null and change nothing.
        // This is the distinction PC-116 rests on, and it is a deserialisation fact as much as a domain rule.
        using var untouched = await editor.PutAsJsonAsync(
            $"{Admin}/{recipe.Id}", new { title = "Traybake", version = recipe.Version }, Cancel);

        Assert.Equal(HttpStatusCode.OK, untouched.StatusCode);
        var kept = (await untouched.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel))!;

        Assert.Equal("For the tray", Assert.Single(kept.IngredientGroups).Name);
        Assert.Equal("6 chicken thighs", Assert.Single(kept.IngredientGroups[0].Lines).Text);
        Assert.Equal("Roast it.", Assert.Single(kept.StepGroups[0].Steps).Text);

        // Present and empty: the one way to clear, back to one unnamed empty group.
        using var cleared = await editor.PutAsJsonAsync(
            $"{Admin}/{recipe.Id}",
            new
            {
                title = "Traybake",
                version = kept.Version,
                ingredientGroups = Array.Empty<object>(),
            },
            Cancel);

        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        var after = (await cleared.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel))!;

        Assert.Null(Assert.Single(after.IngredientGroups).Name);
        Assert.Empty(after.IngredientGroups[0].Lines);

        // And the step groups, which that request did not mention, still hold the method.
        Assert.Equal("Roast it.", Assert.Single(after.StepGroups[0].Steps).Text);
    }

    [Fact]
    public async Task Times_yield_and_difficulty_go_in_as_parts_and_come_out_with_the_total_worked_out()
    {
        using var editor = api.AsEditor();

        using var created = await editor.PostAsJsonAsync(
            Admin,
            new
            {
                title = "Overnight Oats",
                slug = "wire-overnight-oats",
                times = new { prepMinutes = 5, cookMinutes = 0, restMinutes = 480 },
                @yield = new { text = "Two jars", servings = 2 },
                difficulty = "easy",
            },
            Cancel);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var recipe = (await created.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel))!;

        using var published = await editor.PostAsJsonAsync(
            $"{Admin}/{recipe.Id}/publish", new { version = recipe.Version }, Cancel);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);

        // Read as raw JSON, so the names a page and the SSR render bind to are what is asserted.
        using var visitor = api.Anonymous();
        var read = JsonNode.Parse(await visitor.GetStringAsync("/api/v1/recipes/wire-overnight-oats", Cancel))!;

        Assert.Equal(5, (int)read["times"]!["prepMinutes"]!);
        Assert.Equal(0, (int)read["times"]!["cookMinutes"]!);
        Assert.Equal(480, (int)read["times"]!["restMinutes"]!);
        Assert.Equal(485, (int)read["times"]!["totalMinutes"]!);
        Assert.Equal("Two jars", (string?)read["yield"]!["text"]);
        Assert.Equal(2, (int)read["yield"]!["servings"]!);
        Assert.Equal("easy", (string?)read["difficulty"]);
    }

    [Fact]
    public async Task A_total_time_on_the_wire_is_refused_under_its_own_path_rather_than_dropped()
    {
        using var editor = api.AsEditor();

        // The API skips a property it does not know; this one it knows, so that it can say no (PC-123).
        using var refused = await editor.PostAsJsonAsync(
            Admin,
            new { title = "Told Total", slug = "wire-told-total", times = new { prepMinutes = 10, totalMinutes = 10 } },
            Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var problem = JsonDocument.Parse(await refused.Content.ReadAsStringAsync(Cancel)).RootElement;
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, problem.GetProperty("code").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty("times.totalMinutes", out _));
    }

    [Theory]
    [InlineData("2.5")]
    [InlineData("\"2.5\"")]
    [InlineData("true")]
    [InlineData("3000000000")]
    public async Task Servings_that_are_not_a_whole_number_are_refused_before_they_reach_the_recipe(string servings)
    {
        using var editor = api.AsEditor();
        var slug = $"wire-servings-{Guid.NewGuid():N}";

        using var content = new StringContent(
            $$"""{ "title": "Fractional", "slug": "{{slug}}", "yield": { "servings": {{servings}} } }""",
            System.Text.Encoding.UTF8,
            "application/json");
        using var refused = await editor.PostAsync(Admin, content, Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        // Refused while the body is read, before Business, as every malformed number in every service is: the
        // answer is ASP.NET's validation problem, and it still names the field it is about.
        var problem = JsonDocument.Parse(await refused.Content.ReadAsStringAsync(Cancel)).RootElement;
        Assert.Contains(
            problem.GetProperty("errors").EnumerateObject(),
            error => error.Name.Contains("yield.servings", StringComparison.OrdinalIgnoreCase));

        var page = await editor.GetFromJsonAsync<AdminRecipePageServiceModel>($"{Admin}?q={slug}", Json, Cancel);
        Assert.Empty(page!.Items);
    }

    [Fact]
    public async Task The_editors_list_pages_filters_and_refuses_a_page_size_it_does_not_offer()
    {
        using var editor = api.AsEditor();

        foreach (var slug in new[] { "list-a", "list-b", "list-c" })
        {
            using var created = await editor.PostAsJsonAsync(Admin, new { title = slug, slug }, Cancel);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        var page = await editor.GetFromJsonAsync<AdminRecipePageServiceModel>(
            $"{Admin}?q=list-&limit=2", Json, Cancel);

        Assert.NotNull(page);
        Assert.Equal(["list-a", "list-b"], page.Items.Select(item => item.Slug));
        Assert.Equal("list-b", page.NextCursor);

        var next = await editor.GetFromJsonAsync<AdminRecipePageServiceModel>(
            $"{Admin}?q=list-&limit=2&cursor={page.NextCursor}", Json, Cancel);
        Assert.Equal(["list-c"], next!.Items.Select(item => item.Slug));
        Assert.Null(next.NextCursor);

        var drafts = await editor.GetFromJsonAsync<AdminRecipePageServiceModel>(
            $"{Admin}?q=list-&status={RecipeStatuses.Published}", Json, Cancel);
        Assert.Empty(drafts!.Items);

        foreach (var limit in new[] { "0", "201" })
        {
            using var refused = await editor.GetAsync($"{Admin}?limit={limit}", Cancel);
            var problem = JsonDocument.Parse(await refused.Content.ReadAsStringAsync(Cancel)).RootElement;

            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Equal(RecipeErrorCodes.RecipeInvalid, problem.GetProperty("code").GetString());
            Assert.True(problem.GetProperty("errors").TryGetProperty("limit", out _));
        }

        using var unknownState = await editor.GetAsync($"{Admin}?status=nonsense", Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, unknownState.StatusCode);
    }

    [Fact]
    public async Task A_picture_uploaded_for_something_else_is_unprocessable_and_says_not_to_retry()
    {
        var profilePhoto = await api.ReadyPictureAsync(MediaPurposes.ProfilePhoto);

        using var editor = api.AsEditor();
        using var created = await editor.PostAsJsonAsync(
            Admin,
            new { title = "Wrong Purpose", slug = "wrong-purpose-over-http", heroPictureAssetId = profilePhoto },
            Cancel);

        var problem = JsonDocument.Parse(await created.Content.ReadAsStringAsync(Cancel)).RootElement;

        Assert.Equal(HttpStatusCode.UnprocessableEntity, created.StatusCode);
        Assert.Equal(RecipeErrorCodes.PictureNotARecipePhoto, problem.GetProperty("code").GetString());
        Assert.Equal("none", problem.GetProperty("retry").GetString());
    }

    [Fact]
    public async Task Publishing_a_recipe_twice_over_http_answers_the_same_recipe()
    {
        using var editor = api.AsEditor();
        using var created = await editor.PostAsJsonAsync(
            Admin, new { title = "Twice", slug = "published-twice" }, Cancel);
        var recipe = (await created.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel))!;

        using var first = await editor.PostAsJsonAsync(
            $"{Admin}/{recipe.Id}/publish", new { version = recipe.Version }, Cancel);
        var published = (await first.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel))!;

        // The retry a client sends when it lost the first answer, naming the version it still holds.
        using var again = await editor.PostAsJsonAsync(
            $"{Admin}/{recipe.Id}/publish", new { version = recipe.Version }, Cancel);
        var answered = (await again.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel))!;

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(published.Version, answered.Version);
        Assert.Equal(published.UpdatedAt, answered.UpdatedAt);
        Assert.Equal(published.PublishedAt, answered.PublishedAt);
    }

    [Fact]
    public async Task A_problem_body_says_nothing_about_a_recipe_the_caller_may_not_see()
    {
        using var editor = api.AsEditor();
        using var created = await editor.PostAsJsonAsync(Admin, new { title = "Hidden", slug = "a-private-draft" }, Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        using var visitor = api.Anonymous();
        using var draft = await visitor.GetAsync("/api/v1/recipes/a-private-draft", Cancel);
        using var missing = await visitor.GetAsync("/api/v1/recipes/no-such-recipe", Cancel);

        var draftBody = await draft.Content.ReadAsStringAsync(Cancel);
        var missingBody = await missing.Content.ReadAsStringAsync(Cancel);

        Assert.Equal(HttpStatusCode.NotFound, draft.StatusCode);
        Assert.Equal(missing.StatusCode, draft.StatusCode);

        // Byte for byte but for the correlation id: a draft and a recipe that was never written must be
        // indistinguishable (.claude/rules/api-contract.md, "Shapes").
        Assert.Equal(WithoutTrace(missingBody), WithoutTrace(draftBody));
        Assert.DoesNotContain("Hidden", draftBody, StringComparison.Ordinal);
    }

    private static string WithoutTrace(string problem)
    {
        var body = JsonNode.Parse(problem)!.AsObject();
        body.Remove("traceId");
        return body.ToJsonString();
    }
}

/// <summary>The service's HTTP contract, held to the reviewed <c>Api/Snapshots/openapi-v1.json</c>.</summary>
public sealed class OpenApiContractTests(RecipesApiFactory api) : IClassFixture<RecipesApiFactory>
{
    [Fact]
    public async Task The_served_document_matches_the_reviewed_snapshot()
    {
        using var client = api.Anonymous();
        var document = await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Empty(OpenApiContract.Differences(document));
    }
}
