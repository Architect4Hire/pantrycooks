using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Api;

/// <summary>
/// A recipe's tags over HTTP (RP.1.9): who may override one — a moderator, and nobody else — who may read the record,
/// and the names a page binds to.
/// </summary>
public sealed class TagApiTests(RecipesApiFactory api) : IClassFixture<RecipesApiFactory>
{
    private const string Admin = "/api/v1/admin/recipes";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_a_moderator_overrides_a_tag_and_staff_read_the_record()
    {
        var recipe = await CreatedAsync();
        var route = $"{Admin}/{recipe["id"]}/tags/peanuts";
        object Body(int version) => new { version, state = "does-not-contain", reason = "Nothing in it is made from peanuts." };
        var version = recipe["version"]!.GetValue<int>();

        using var editor = api.AsEditor();
        using var tester = api.AsUserWithRoles(PlatformRoleNames.TestKitchen);
        using var admin = api.AsUserWithRoles(PlatformRoleNames.PlatformAdmin);
        using var visitor = api.Anonymous();

        Assert.Equal(HttpStatusCode.Forbidden, (await editor.PutAsJsonAsync(route, Body(version), Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tester.PutAsJsonAsync(route, Body(version), Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PutAsJsonAsync(route, Body(version), Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.PutAsJsonAsync(route, Body(version), Cancel)).StatusCode);

        using var moderator = api.AsUserWithRoles(PlatformRoleNames.Moderator);
        using var set = await moderator.PutAsJsonAsync(route, Body(version), Cancel);
        Assert.Equal(HttpStatusCode.OK, set.StatusCode);

        var peanuts = JsonNode.Parse(await set.Content.ReadAsStringAsync(Cancel))!["tags"]!["allergens"]!.AsArray()
            .Single(tag => tag!["key"]!.GetValue<string>() == "peanuts")!;
        Assert.Equal("does-not-contain", peanuts["state"]!.GetValue<string>());
        Assert.Equal("override", peanuts["basis"]!.GetValue<string>());
        Assert.Equal("not-confirmed", peanuts["computedState"]!.GetValue<string>());
        Assert.False(peanuts["override"]!["lapsed"]!.GetValue<bool>());

        // The record is staff's to read; the person who acted is in it.
        using var audit = await editor.GetAsync($"{Admin}/{recipe["id"]}/tags/audit", Cancel);
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        var entry = JsonNode.Parse(await audit.Content.ReadAsStringAsync(Cancel))!.AsArray().Single()!;
        Assert.Equal(("set", "not-confirmed", "does-not-contain"), (entry["action"]!.GetValue<string>(), entry["fromState"]!.GetValue<string>(), entry["toState"]!.GetValue<string>()));
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync($"{Admin}/{recipe["id"]}/tags/audit", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await moderator.GetAsync($"{Admin}/{recipe["id"]}/tags/audit", Cancel)).StatusCode);

        // Published, the override is in effect for a visitor — and nothing of who or why reaches them.
        var current = JsonNode.Parse(await (await editor.GetAsync($"{Admin}/{recipe["id"]}", Cancel)).Content.ReadAsStringAsync(Cancel))!;
        using var published = await editor.PostAsJsonAsync($"{Admin}/{recipe["id"]}/publish", new { version = current["version"]!.GetValue<int>() }, Cancel);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);

        var page = await visitor.GetStringAsync($"/api/v1/recipes/{recipe["slug"]}", Cancel);
        var shown = JsonNode.Parse(page)!["tags"]!["allergens"]!.AsArray().Single(tag => tag!["key"]!.GetValue<string>() == "peanuts")!;
        Assert.Equal(("does-not-contain", "override"), (shown["state"]!.GetValue<string>(), shown["basis"]!.GetValue<string>()));
        Assert.DoesNotContain("Nothing in it is made from peanuts", page, StringComparison.Ordinal);
        Assert.Null(shown["override"]);
        Assert.Null(shown["reason"]);
    }

    [Fact]
    public async Task A_visitor_reads_every_tag_under_the_names_a_page_binds_to()
    {
        var recipe = await CreatedAsync();
        using var editor = api.AsEditor();
        using var published = await editor.PostAsJsonAsync($"{Admin}/{recipe["id"]}/publish", new { version = recipe["version"]!.GetValue<int>() }, Cancel);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);

        using var visitor = api.Anonymous();
        var page = JsonNode.Parse(await visitor.GetStringAsync($"/api/v1/recipes/{recipe["slug"]}", Cancel))!;
        var tags = page["tags"]!;

        Assert.Equal(6, tags["diets"]!.AsArray().Count);
        Assert.Equal(9, tags["allergens"]!.AsArray().Count);
        var milk = tags["allergens"]![0]!;
        Assert.Equal(("milk", "Milk", "not-confirmed", "computed"), (milk["key"]!.GetValue<string>(), milk["name"]!.GetValue<string>(), milk["state"]!.GetValue<string>(), milk["basis"]!.GetValue<string>()));

        // Nothing about who changed a tag, or why, reaches a visitor.
        Assert.Null(milk["override"]);
        Assert.Null(milk["computedState"]);
    }

    private async Task<JsonNode> CreatedAsync()
    {
        using var editor = api.AsEditor();
        using var created = await editor.PostAsJsonAsync(Admin, new
        {
            title = "Tagged",
            slug = $"tagged-{Guid.NewGuid():N}",
            ingredientGroups = new[] { new { lines = new[] { new { text = "8 wooden skewers" } } } },
        }, Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return JsonNode.Parse(await created.Content.ReadAsStringAsync(Cancel))!;
    }
}
