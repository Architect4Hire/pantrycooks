using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Editorial.Contracts;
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

    private const string Audit = "/api/v1/admin/editorial/audit";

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

        // The role opens the desk; what each may *do* to a piece is the Business's. The test kitchen has no
        // transition of its own until RP.4.2, and reading the desk is what it can do meanwhile.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Cms, Cancel)).StatusCode);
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
