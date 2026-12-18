using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Managers.Articles;
using PantryCooks.Editorial.Domain.Managers.Contributors;
using PantryCooks.Editorial.Domain.Managers.TestKitchen;
using PantryCooks.Editorial.Domain.Managers.Workflow;
using PantryCooks.Editorial.Tests.Support;

namespace PantryCooks.Editorial.Tests.Api;

/// <summary>
/// The editorial desk's routes over HTTP: the four desk roles' alone, the audit log <c>PlatformAdmin</c>'s alone, and
/// a refusal is a problem with its code, its retry advice and the field it is about.
/// </summary>
public sealed class EditorialApiTests(EditorialApiFactory api) : IClassFixture<EditorialApiFactory>
{
    private const string Cms = "/api/v1/admin/cms/items";

    private const string Kitchen = "/api/v1/admin/cms/recipe-tests";

    private const string Audit = "/api/v1/admin/editorial/audit";

    private const string Desk = "/api/v1/admin/cms/contributors";

    private const string Contributors = "/api/v1/contributors";

    private const string Articles = "/api/v1/articles";

    private const string ArticleSitemap = "/api/v1/sitemaps/articles";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_desk_refuses_a_visitor_a_person_without_a_desk_role_and_a_service()
    {
        using var visitor = api.Anonymous();
        using var cook = api.AsUser();
        using var moderator = api.AsUserWithRoles(PlatformRoleNames.Moderator, PlatformRoleNames.PlatformAdmin);
        using var service = api.AsService("identity");

        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(Cms, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.GetAsync(Cms, Cancel)).StatusCode);

        // A moderator and a platform administrator are not on the editorial desk: no platform role implies another
        // (.claude/rules/auth.md).
        Assert.Equal(HttpStatusCode.Forbidden, (await moderator.GetAsync(Cms, Cancel)).StatusCode);

        // Product routes take user tokens only (.claude/rules/auth.md, "Gateway-to-service trust").
        Assert.Equal(HttpStatusCode.Forbidden, (await service.GetAsync(Cms, Cancel)).StatusCode);
    }

    [Theory]
    [InlineData(PlatformRoleNames.Writer)]
    [InlineData(PlatformRoleNames.Editor)]
    [InlineData(PlatformRoleNames.TestKitchen)]
    [InlineData(PlatformRoleNames.Publisher)]
    public async Task Each_of_the_four_desk_roles_opens_the_desk(string role)
    {
        using var client = api.AsUserWithRoles(role);

        // The role opens the desk; what each may *do* to a piece is the Business's. The test kitchen's own work is
        // its verdicts (ED-01, RP.4.2), which the whole desk reads as well.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Cms, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Kitchen, Cancel)).StatusCode);

        // And the contributors, whose names go under a piece's title (ED-09, RP.4.3): the desk is a shared
        // workspace, so every role reads them.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Desk, Cancel)).StatusCode);
    }

    [Fact]
    public async Task The_test_kitchens_verdicts_are_refused_to_a_visitor_a_cook_and_a_service()
    {
        using var visitor = api.Anonymous();
        using var cook = api.AsUser();
        using var moderator = api.AsUserWithRoles(PlatformRoleNames.Moderator, PlatformRoleNames.PlatformAdmin);
        using var service = api.AsService("recipes");

        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(Kitchen, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.GetAsync(Kitchen, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await moderator.GetAsync(Kitchen, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await service.GetAsync(Kitchen, Cancel)).StatusCode);
    }

    [Theory]
    [InlineData(PlatformRoleNames.Writer)]
    [InlineData(PlatformRoleNames.Editor)]
    [InlineData(PlatformRoleNames.Publisher)]
    public async Task Recording_a_verdict_is_refused_to_every_desk_role_but_the_test_kitchen(string role)
    {
        using var client = api.AsUserWithRoles(role);
        var recipeId = Guid.CreateVersion7();

        using var recorded = await client.PutAsJsonAsync(
            $"{Kitchen}/{recipeId}", new { version = 0, notes = "Not mine to write." }, Cancel);
        using var withdrawn = await client.DeleteAsync($"{Kitchen}/{recipeId}?version=1", Cancel);

        // No role implies another: reading is the desk's and writing is the kitchen's, and the refusal comes before
        // the recipe is looked up at all.
        Assert.Equal(HttpStatusCode.Forbidden, recorded.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, withdrawn.StatusCode);
    }

    [Fact]
    public async Task A_verdict_the_kitchen_has_not_recorded_is_not_found()
    {
        using var tester = api.AsUserWithRoles(PlatformRoleNames.TestKitchen);

        using var read = await tester.GetAsync($"{Kitchen}/{Guid.CreateVersion7()}", Cancel);
        var problem = JsonDocument.Parse(await read.Content.ReadAsStringAsync(Cancel)).RootElement;

        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(RecipeTestErrorCodes.NotFound, problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task The_test_kitchen_finds_a_recipe_by_its_address_and_records_a_verdict_over_http()
    {
        var recipe = api.Recipes.Holding($"roast-{Guid.NewGuid():N}", title: "Roast chicken with lemon");
        using var tester = api.AsUserWithRoles(PlatformRoleNames.TestKitchen);

        var subject = await tester.GetFromJsonAsync<RecipeTestSubjectServiceModel>(
            $"{Kitchen}/recipes/{recipe.Slug}", Json, Cancel);

        Assert.Equal(recipe.RecipeId, subject!.RecipeId);
        Assert.Equal("Roast chicken with lemon", subject.Title);
        Assert.Null(subject.Test);

        using var recorded = await tester.PutAsJsonAsync(
            $"{Kitchen}/{recipe.RecipeId}", new { version = 0, notes = "Dry the skin first." }, Cancel);

        Assert.Equal(HttpStatusCode.OK, recorded.StatusCode);
        var verdict = await recorded.Content.ReadFromJsonAsync<RecipeTestServiceModel>(Json, Cancel);

        Assert.Equal(RecipeTestStates.Tested, verdict!.State);
        Assert.Equal("Dry the skin first.", verdict.Notes);
        Assert.NotNull(verdict.TestedAt);
        Assert.True(verdict.Editable);
    }

    [Fact]
    public async Task A_recipe_the_kitchen_does_not_test_is_unprocessable_and_says_not_to_retry()
    {
        var recipe = api.Recipes.Holding($"theirs-{Guid.NewGuid():N}", source: "community");
        using var tester = api.AsUserWithRoles(PlatformRoleNames.TestKitchen);

        using var refused = await tester.PutAsJsonAsync(
            $"{Kitchen}/{recipe.RecipeId}", new { version = 0, notes = (string?)null }, Cancel);
        var problem = JsonDocument.Parse(await refused.Content.ReadAsStringAsync(Cancel)).RootElement;

        // A source never changes, so waiting answers the same.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal(RecipeTestErrorCodes.NotTestable, problem.GetProperty("code").GetString());
        Assert.Equal("none", problem.GetProperty("retry").GetString());
    }

    [Fact]
    public async Task Recipes_being_unreachable_is_a_503_that_says_to_try_later()
    {
        var recipe = api.Recipes.Holding($"down-{Guid.NewGuid():N}");
        api.Recipes.Fails = new HttpRequestException("Recipes is down.");

        try
        {
            using var tester = api.AsUserWithRoles(PlatformRoleNames.TestKitchen);
            using var refused = await tester.GetAsync($"{Kitchen}/recipes/{recipe.Slug}", Cancel);
            var problem = JsonDocument.Parse(await refused.Content.ReadAsStringAsync(Cancel)).RootElement;

            Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
            Assert.Equal(RecipeTestErrorCodes.RecipesUnavailable, problem.GetProperty("code").GetString());
            Assert.Equal("later", problem.GetProperty("retry").GetString());
        }
        finally
        {
            api.Recipes.Fails = null;
        }
    }

    [Fact]
    public async Task A_state_the_test_kitchen_does_not_hold_is_a_problem_on_its_field()
    {
        using var tester = api.AsUserWithRoles(PlatformRoleNames.TestKitchen);

        using var response = await tester.GetAsync($"{Kitchen}?state=published", Cancel);
        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement;

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(EditorialErrorCodes.DeskInvalid, problem.GetProperty("code").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty("state", out _));
    }

    [Fact]
    public async Task A_state_the_desk_does_not_hold_is_a_problem_on_its_field()
    {
        using var writer = api.AsWriter();

        using var response = await writer.GetAsync($"{Cms}?state=retired", Cancel);
        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement;

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(EditorialErrorCodes.DeskInvalid, problem.GetProperty("code").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty("state", out _));
    }

    [Fact]
    public async Task A_writer_creates_a_draft_and_the_answer_says_where_to_read_it()
    {
        using var writer = api.AsWriter();

        using var created = await writer.PostAsJsonAsync(
            Cms,
            new CreateEditorialItemViewModel(EditorialKinds.Article, "Braising, explained", "braising-explained", null),
            Json,
            Cancel);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var detail = (await created.Content.ReadFromJsonAsync<EditorialItemDetailServiceModel>(Json, Cancel))!;
        Assert.Equal(EditorialStates.Draft, detail.Item.State);
        Assert.Equal($"{Cms}/{detail.Item.Id}", created.Headers.Location?.AbsolutePath);

        using var read = await writer.GetAsync($"{Cms}/{detail.Item.Id}", Cancel);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    [Fact]
    public async Task A_publisher_cannot_create_a_piece_and_is_told_so_as_a_forbidden()
    {
        using var publisher = api.AsPublisher();

        using var response = await publisher.PostAsJsonAsync(
            Cms,
            new CreateEditorialItemViewModel(EditorialKinds.Article, "A piece", "a-publishers-piece", null),
            Json,
            Cancel);

        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement;

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(EditorialErrorCodes.NotTheirs, problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_move_from_an_older_version_is_a_conflict_that_says_to_read_it_again()
    {
        using var writer = api.AsWriter();

        using var created = await writer.PostAsJsonAsync(
            Cms,
            new CreateEditorialItemViewModel(EditorialKinds.Article, "Stock", "stock-from-scratch", null),
            Json,
            Cancel);

        var detail = (await created.Content.ReadFromJsonAsync<EditorialItemDetailServiceModel>(Json, Cancel))!;

        using var response = await writer.PostAsJsonAsync(
            $"{Cms}/{detail.Item.Id}/transitions",
            new TakeEditorialTransitionViewModel(detail.Item.Version + 1, EditorialTransitions.Submit, null, null),
            Json,
            Cancel);

        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement;

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(EditorialErrorCodes.Stale, problem.GetProperty("code").GetString());

        // The retry advice is the platform's, set centrally: this one is cured by reading the piece again.
        Assert.Equal("reread", problem.GetProperty("retry").GetString());
    }

    [Fact]
    public async Task A_piece_nobody_has_is_a_404_whoever_asks()
    {
        using var writer = api.AsWriter();

        Assert.Equal(
            HttpStatusCode.NotFound,
            (await writer.GetAsync($"{Cms}/{Guid.CreateVersion7()}", Cancel)).StatusCode);
    }

    [Fact]
    public async Task The_audit_log_is_platform_admins_and_nobody_elses()
    {
        using var visitor = api.Anonymous();
        using var publisher = api.AsPublisher();
        using var admin = api.AsUserWithRoles(PlatformRoleNames.PlatformAdmin);

        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(Audit, Cancel)).StatusCode);

        // A publisher's own actions are not a publisher's to review (.claude/rules/auth.md, "Authorization").
        Assert.Equal(HttpStatusCode.Forbidden, (await publisher.GetAsync(Audit, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(Audit, Cancel)).StatusCode);
    }

    [Fact]
    public async Task The_desks_contributors_are_refused_to_a_visitor_a_cook_and_a_service()
    {
        using var visitor = api.Anonymous();
        using var cook = api.AsUser();
        using var service = api.AsService("recipes");

        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(Desk, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.GetAsync(Desk, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await service.GetAsync(Desk, Cancel)).StatusCode);
    }

    [Fact]
    public async Task A_writer_makes_a_contributors_page_over_http_and_the_answer_says_where_to_read_it()
    {
        using var writer = api.AsWriter();
        var slug = $"ana-{Guid.NewGuid():N}";

        using var created = await writer.PostAsJsonAsync(
            Desk,
            new CreateContributorViewModel(
                "Ana Reyes", slug, "Ana writes about bread.", ContributorOrigins.Staff, null, true),
            Json,
            Cancel);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var contributor = (await created.Content.ReadFromJsonAsync<ContributorServiceModel>(Json, Cancel))!;

        Assert.Equal(EditorialKinds.Contributor, contributor.Item.Kind);
        Assert.Equal(EditorialStates.Draft, contributor.Item.State);
        Assert.Equal(ContributorOrigins.Staff, contributor.Origin);
        Assert.True(contributor.Mine);
        Assert.Equal($"{Desk}/{contributor.Item.Id}", created.Headers.Location?.AbsolutePath);
    }

    [Fact]
    public async Task A_contributors_public_page_is_anonymous_and_is_a_404_until_the_desk_publishes_it()
    {
        using var writer = api.AsWriter();
        using var visitor = api.Anonymous();
        var slug = $"sam-{Guid.NewGuid():N}";

        using var created = await writer.PostAsJsonAsync(
            Desk,
            new CreateContributorViewModel("Sam Okafor", slug, null, ContributorOrigins.PantryPress, null, null),
            Json,
            Cancel);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        using var waiting = await visitor.GetAsync($"{Contributors}/{slug}", Cancel);
        var problem = JsonDocument.Parse(await waiting.Content.ReadAsStringAsync(Cancel)).RootElement;

        // A byline links to a profile only when it is public, so until then there is nothing at the address — the
        // same 404 as an address nobody has taken.
        Assert.Equal(HttpStatusCode.NotFound, waiting.StatusCode);
        Assert.Equal(ContributorErrorCodes.NotFound, problem.GetProperty("code").GetString());
        Assert.Equal("none", problem.GetProperty("retry").GetString());
    }

    [Fact]
    public async Task An_articles_public_page_is_anonymous_and_is_a_404_until_the_desk_publishes_it()
    {
        using var writer = api.AsWriter();
        using var visitor = api.Anonymous();
        var slug = $"braising-{Guid.NewGuid():N}";

        using var created = await writer.PostAsJsonAsync(
            Cms,
            new CreateEditorialItemViewModel(EditorialKinds.Article, "Braising, explained", slug, null),
            Json,
            Cancel);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var piece = (await created.Content.ReadFromJsonAsync<EditorialItemDetailServiceModel>(Json, Cancel))!.Item;

        using var written = await writer.PutAsJsonAsync(
            $"/api/v1/admin/cms/articles/{piece.Id}",
            new SaveArticleViewModel(
                piece.Version,
                "Braising, explained",
                slug,
                null,
                [new ArticleBlockViewModel("paragraph", "Low, slow and covered.", null, null, null)]),
            Json,
            Cancel);

        Assert.Equal(HttpStatusCode.OK, written.StatusCode);
        var article = (await written.Content.ReadFromJsonAsync<ArticleDeskServiceModel>(Json, Cancel))!;
        Assert.Equal(["paragraph"], article.Blocks.Select(block => block.Kind));

        using var waiting = await visitor.GetAsync($"{Articles}/{slug}", Cancel);
        var problem = JsonDocument.Parse(await waiting.Content.ReadAsStringAsync(Cancel)).RootElement;

        // The page is what a reader reads, and it exists only once the desk has published the article.
        Assert.Equal(HttpStatusCode.NotFound, waiting.StatusCode);
        Assert.Equal(ArticleErrorCodes.NotFound, problem.GetProperty("code").GetString());
        Assert.Equal("none", problem.GetProperty("retry").GetString());
    }

    [Fact]
    public async Task The_desks_articles_are_refused_to_a_visitor_a_cook_and_a_service()
    {
        using var visitor = api.Anonymous();
        using var cook = api.AsUser();
        using var service = api.AsService("search");
        var id = Guid.CreateVersion7();

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await visitor.GetAsync($"/api/v1/admin/cms/articles/{id}", Cancel)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await cook.GetAsync($"/api/v1/admin/cms/articles/{id}", Cancel)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await service.GetAsync($"/api/v1/admin/cms/articles/{id}", Cancel)).StatusCode);
    }

    [Fact]
    public async Task The_articles_sitemap_is_anonymous_and_answers_a_list_a_crawler_file_is_built_from()
    {
        using var visitor = api.Anonymous();

        using var read = await visitor.GetAsync(ArticleSitemap, Cancel);

        // Each owning service answers its own part of the sitemap, anonymously, as Recipes' does (RP.1.12).
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.NotNull(await read.Content.ReadFromJsonAsync<ArticleSitemapServiceModel>(Json, Cancel));
    }

    [Fact]
    public void Editorial_routes_nothing_a_browser_should_not_reach()
    {
        // Editorial has no internal API: no other service reads its content synchronously, and the one message it
        // sends is its answer to an account's deletion (.claude/rules/services.md, "Communication").
        Assert.DoesNotContain(
            typeof(Editorial.Api.Controllers.CmsController).Assembly.GetTypes(),
            type => type.Namespace?.Contains(".Internal", StringComparison.Ordinal) == true);
    }
}

/// <summary>The service's HTTP contract against its reviewed snapshot (<c>.claude/rules/api-contract.md</c>).</summary>
public sealed class OpenApiContractTests(EditorialApiFactory api) : IClassFixture<EditorialApiFactory>
{
    [Fact]
    public async Task The_served_document_matches_the_reviewed_snapshot()
    {
        using var client = api.Anonymous();
        var document = await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Empty(OpenApiContract.Differences(document));
    }
}
