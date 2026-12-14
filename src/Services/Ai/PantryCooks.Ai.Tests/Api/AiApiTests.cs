using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PantryCooks.Ai.Domain.Managers.Metering;
using PantryCooks.Ai.Tests.Support;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Testing;

namespace PantryCooks.Ai.Tests.Api;

/// <summary>
/// The AI service's one route over HTTP: an account's own allowance, read from the session and nowhere else.
/// </summary>
public sealed class AiApiTests(AiApiFactory api) : IClassFixture<AiApiFactory>
{
    private const string Allowance = "/api/v1/me/ai/allowance";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_allowance_refuses_a_visitor_and_a_service()
    {
        using var visitor = api.Anonymous();
        using var service = api.AsService("community");

        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(Allowance, Cancel)).StatusCode);

        // Product routes take user tokens only (.claude/rules/auth.md, "Gateway-to-service trust"). A service that
        // wants AI work sends a command, and the queue is the only way in.
        Assert.Equal(HttpStatusCode.Forbidden, (await service.GetAsync(Allowance, Cancel)).StatusCode);
    }

    [Fact]
    public async Task A_cook_who_has_never_used_ai_still_gets_a_figure()
    {
        using var cook = api.AsUser();

        var allowance = await cook.GetFromJsonAsync<AiAllowanceServiceModel>(Allowance, Json, Cancel);

        // Reading opens the period, so the answer is the deployment's allowance rather than nothing at all.
        Assert.Equal("credits", allowance!.Unit);
        Assert.Equal(1_000m, allowance.Allowance);
        Assert.Equal(0m, allowance.Spent);
        Assert.Equal(0m, allowance.Held);
        Assert.Equal(1_000m, allowance.Remaining);
        Assert.False(allowance.IsNearlySpent);
        Assert.False(allowance.IsSuspended);
        Assert.True(allowance.ResetsAt > allowance.PeriodStartsAt);
    }

    [Fact]
    public async Task Two_accounts_read_their_own_figures()
    {
        using var first = api.AsUser(Guid.CreateVersion7());
        using var second = api.AsUser(Guid.CreateVersion7());

        var one = await first.GetFromJsonAsync<AiAllowanceServiceModel>(Allowance, Json, Cancel);
        var two = await second.GetFromJsonAsync<AiAllowanceServiceModel>(Allowance, Json, Cancel);

        // Each gets a period of its own. Nothing in either answer says anything about the other, about the
        // deployment's default, or about what the platform has spent.
        Assert.Equal(1_000m, one!.Remaining);
        Assert.Equal(1_000m, two!.Remaining);
    }

    [Fact]
    public async Task A_role_is_not_needed_and_does_not_change_the_answer()
    {
        using var moderator = api.AsUserWithRoles(PlatformRoleNames.Moderator);

        var allowance = await moderator.GetFromJsonAsync<AiAllowanceServiceModel>(Allowance, Json, Cancel);

        // An allowance is an account's, not a role's. A moderator's own AI use is metered like anybody's.
        Assert.Equal(1_000m, allowance!.Allowance);
    }

    [Fact]
    public async Task The_answer_carries_no_model_no_prompt_and_no_platform_figure()
    {
        using var cook = api.AsUser();

        var body = await cook.GetStringAsync(Allowance, Cancel);

        // The caller's own figures and nothing else (.claude/rules/api-contract.md, "Shapes").
        Assert.DoesNotContain("model", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("prompt", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("deployment", body, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>The served OpenAPI document against the reviewed snapshot (<c>.claude/rules/api-contract.md</c>).</summary>
public sealed class OpenApiContractTests(AiApiFactory api) : IClassFixture<AiApiFactory>
{
    [Fact]
    public async Task The_served_document_matches_the_reviewed_snapshot()
    {
        using var client = api.Anonymous();
        var document = await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Empty(OpenApiContract.Differences(document));
    }
}
