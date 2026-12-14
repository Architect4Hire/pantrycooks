using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Api;

/// <summary>
/// The admin audit log over HTTP (RP.3.1, AD-09): who may read it — <c>PlatformAdmin</c>, and nobody else — and what
/// one page of it says.
/// </summary>
public sealed class AuditApiTests(RecipesApiFactory api) : IClassFixture<RecipesApiFactory>
{
    private const string Audit = "/api/v1/admin/recipes/audit";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_a_platform_admin_reads_the_log()
    {
        using var editor = api.AsEditor();
        using var tester = api.AsUserWithRoles(PlatformRoleNames.TestKitchen);
        using var moderator = api.AsUserWithRoles(PlatformRoleNames.Moderator);
        using var visitor = api.Anonymous();

        // A moderator's own actions are not a moderator's to review (.claude/rules/auth.md, "Authorization").
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.GetAsync(Audit, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tester.GetAsync(Audit, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await moderator.GetAsync(Audit, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(Audit, Cancel)).StatusCode);

        using var admin = api.AsUserWithRoles(PlatformRoleNames.PlatformAdmin);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(Audit, Cancel)).StatusCode);
    }

    [Fact]
    public async Task The_page_says_what_was_done_to_what_by_which_account_and_in_which_role()
    {
        var slug = $"audited-{Guid.NewGuid():N}";
        using var editor = api.AsEditor();
        using var created = await editor.PostAsJsonAsync("/api/v1/admin/recipes", new { title = "Audited", slug }, Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var recipe = JsonNode.Parse(await created.Content.ReadAsStringAsync(Cancel))!;

        using var admin = api.AsUserWithRoles(PlatformRoleNames.PlatformAdmin);
        using var read = await admin.GetAsync($"{Audit}?subjectId={recipe["id"]}", Cancel);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        var page = JsonNode.Parse(await read.Content.ReadAsStringAsync(Cancel))!;
        var entry = Assert.Single(page["items"]!.AsArray())!;

        Assert.Equal(
            ("recipes.recipe.created", "recipes", "recipe", slug, "Editor"),
            (entry["action"]!.GetValue<string>(), entry["service"]!.GetValue<string>(), entry["subject"]!.GetValue<string>(),
             entry["subjectKey"]!.GetValue<string>(), entry["actorRole"]!.GetValue<string>()));

        // The actor is an opaque account id and never a name or an address: no service but Identity holds those.
        Assert.NotNull(entry["actorAccountId"]!.GetValue<Guid?>());

        // One page held it all, so there is nothing to read on from.
        Assert.Null(page["nextCursor"]);
    }

    [Fact]
    public async Task A_question_the_log_cannot_answer_is_a_bad_request_with_its_code()
    {
        using var admin = api.AsUserWithRoles(PlatformRoleNames.PlatformAdmin);

        using var refused = await admin.GetAsync($"{Audit}?action=catalog.ingredient.retired", Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        var problem = JsonNode.Parse(await refused.Content.ReadAsStringAsync(Cancel))!;
        Assert.Equal("admin.audit.invalid", problem["code"]!.GetValue<string>());
        Assert.Equal("none", problem["retry"]!.GetValue<string>());
        Assert.Contains("action", problem["errors"]!.AsObject().Select(pair => pair.Key), StringComparer.Ordinal);
    }
}
