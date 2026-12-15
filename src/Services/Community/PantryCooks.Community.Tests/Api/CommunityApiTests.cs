using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.Community.Contracts;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Community.Domain.Managers.Moderation;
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
