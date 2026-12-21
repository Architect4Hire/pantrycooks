using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Commerce.Contracts;
using PantryCooks.Commerce.Domain.Facade;
using PantryCooks.Commerce.Domain.Managers.Affiliates;
using PantryCooks.Commerce.Tests.Support;

namespace PantryCooks.Commerce.Tests.Api;

/// <summary>
/// The affiliate links' routes over HTTP (GR-09, RP.4.6): the public reads anyone's, the desk the four editorial
/// roles', a change an editor's alone, and the audit log <c>PlatformAdmin</c>'s.
/// </summary>
public sealed class CommerceApiTests(CommerceApiFactory api) : IClassFixture<CommerceApiFactory>
{
    private const string Public = "/api/v1/affiliates";

    private const string Desk = "/api/v1/admin/commerce/affiliate-links";

    private const string Audit = "/api/v1/admin/commerce/audit";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private async Task<TaxonomyTermChangedV1> EquipmentAsync()
    {
        var term = Subjects.Equipment($"pot-{Guid.NewGuid():N}", "Dutch oven");
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ICatalogSubjectFacade>().ApplyTermAsync(term, Cancel);
        return term;
    }

    private static object Body(Guid subjectId, string product = "A pot", int? version = null) => new
    {
        version,
        subjectKind = AffiliateSubjectKinds.Equipment,
        subjectId,
        product,
        retailer = "A shop",
        url = "https://shop.example.com/pot?tag=pantrycooks-20",
    };

    [Fact]
    public async Task A_visitor_reads_a_recipes_links_and_the_answer_is_the_same_signed_in()
    {
        var term = await EquipmentAsync();
        using var editor = api.AsEditor();
        using var visitor = api.Anonymous();
        using var cook = api.AsUser();
        using var created = await editor.PostAsJsonAsync(Desk, Body(term.TermId), Cancel);
        var link = await created.Content.ReadFromJsonAsync<AffiliateLinkDeskServiceModel>(Json, Cancel);

        var anonymous = await visitor.GetStringAsync($"{Public}/for-recipe?equipment={term.Key}", Cancel);
        var signedIn = await cook.GetStringAsync($"{Public}/for-recipe?equipment={term.Key}", Cancel);
        var byId = await visitor.GetStringAsync($"{Public}/links?ids={link!.Id}", Cancel);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(anonymous, signedIn);
        Assert.Equal(anonymous, byId);

        // Exactly the address the editor wrote: nothing added for whoever is reading.
        var shown = Assert.Single(JsonSerializer.Deserialize<AffiliateLinksServiceModel>(anonymous, Json)!.Links);
        Assert.Equal("https://shop.example.com/pot?tag=pantrycooks-20", shown.Url);

        using var refused = await visitor.GetAsync($"{Public}/links?ids=nonsense", Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    }

    [Fact]
    public async Task The_desk_is_refused_to_a_visitor_a_cook_another_staff_role_and_a_service()
    {
        using var visitor = api.Anonymous();
        using var cook = api.AsUser();
        using var staff = api.AsUserWithRoles(PlatformRoleNames.Moderator, PlatformRoleNames.PlatformAdmin);
        using var service = api.AsService("identity");

        foreach (var route in new[] { Desk, $"{Desk}/subjects?kind=equipment", $"{Desk}/{Guid.NewGuid()}" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(route, Cancel)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await cook.GetAsync(route, Cancel)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync(route, Cancel)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await service.GetAsync(route, Cancel)).StatusCode);
        }
    }

    [Theory]
    [InlineData(PlatformRoleNames.Writer)]
    [InlineData(PlatformRoleNames.TestKitchen)]
    [InlineData(PlatformRoleNames.Publisher)]
    public async Task The_other_three_desk_roles_read_the_links_and_change_none(string role)
    {
        using var client = api.AsUserWithRoles(role);
        var id = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Desk, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"{Desk}/subjects?kind=equipment", Cancel)).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Desk, Body(id), Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"{Desk}/{id}", Body(id), Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"{Desk}/{id}/turn-off", new { version = 1 }, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"{Desk}/{id}/turn-on", new { version = 1 }, Cancel)).StatusCode);
    }

    [Fact]
    public async Task An_editor_changes_a_link_and_turns_it_off_and_a_stale_change_says_to_read_it_again()
    {
        var term = await EquipmentAsync();
        using var editor = api.AsEditor();
        using var visitor = api.Anonymous();
        using var created = await editor.PostAsJsonAsync(Desk, Body(term.TermId), Cancel);
        var link = (await created.Content.ReadFromJsonAsync<AffiliateLinkDeskServiceModel>(Json, Cancel))!;

        using var saved = await editor.PutAsJsonAsync($"{Desk}/{link.Id}", Body(term.TermId, "A better pot", 1), Cancel);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        using var stale = await editor.PostAsJsonAsync($"{Desk}/{link.Id}/turn-off", new { version = 1 }, Cancel);
        var problem = JsonDocument.Parse(await stale.Content.ReadAsStringAsync(Cancel)).RootElement;
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal((AffiliateErrorCodes.Stale, "reread"), (problem.GetProperty("code").GetString(), problem.GetProperty("retry").GetString()));

        using var off = await editor.PostAsJsonAsync($"{Desk}/{link.Id}/turn-off", new { version = 2 }, Cancel);
        Assert.Equal(HttpStatusCode.OK, off.StatusCode);

        // Off everywhere, from the next read.
        var shown = await visitor.GetFromJsonAsync<AffiliateLinksServiceModel>($"{Public}/links?ids={link.Id}", Json, Cancel);
        Assert.Empty(shown!.Links);

        Assert.Equal(HttpStatusCode.NotFound, (await editor.GetAsync($"{Desk}/{Guid.NewGuid()}", Cancel)).StatusCode);
    }

    [Fact]
    public async Task Anyone_reads_the_ad_slots_and_a_deployment_that_named_no_frame_has_none()
    {
        using var visitor = api.Anonymous();

        Assert.Equal("""{"slots":[]}""", await visitor.GetStringAsync("/api/v1/ads/slots?page=recipe", Cancel));
        Assert.Equal(HttpStatusCode.BadRequest, (await visitor.GetAsync("/api/v1/ads/slots?page=cook", Cancel)).StatusCode);
    }

    [Fact]
    public async Task The_audit_log_is_the_platform_administrators_alone()
    {
        using var admin = api.AsUserWithRoles(PlatformRoleNames.PlatformAdmin);
        using var editor = api.AsEditor();

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(Audit, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.GetAsync(Audit, Cancel)).StatusCode);
    }
}

/// <summary>The served OpenAPI document is the reviewed one (<c>.claude/rules/api-contract.md</c>, "Compatibility").</summary>
public sealed class OpenApiContractTests(CommerceApiFactory api) : IClassFixture<CommerceApiFactory>
{
    [Fact]
    public async Task The_served_document_matches_the_reviewed_snapshot()
    {
        using var client = api.Anonymous();
        var document = await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Empty(OpenApiContract.Differences(document));
    }
}
