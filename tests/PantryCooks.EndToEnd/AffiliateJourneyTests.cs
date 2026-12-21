using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace PantryCooks.EndToEnd;

/// <summary>
/// An affiliate link across the real stack (GR-09, RP.4.6): Catalog's equipment reaches Commerce, by its startup read or
/// over the Service Bus emulator; an editor adds a link for one piece of it; and the recipe page the SSR host renders
/// for a visitor shows the link with its disclosure in the same card, and loses it when the link is turned off.
/// </summary>
[Collection(AppHostCollection.Name)]
public sealed class AffiliateJourneyTests(AppHostFixture app)
{
    /// <summary>The Editor platform role's fixed id, as Identity's migration seeds it.</summary>
    private const string EditorRoleId = "0193a6c0-0000-7000-8000-000000000002";

    private const string Desk = "/api/v1/admin/commerce/affiliate-links";

    private const string Address = "https://shop.example.com/dutch-oven?tag=pantrycooks-20";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_link_for_a_recipes_equipment_is_on_its_page_with_its_disclosure_until_it_is_turned_off()
    {
        using var editor = new Browser(app);
        var email = await Journeys.SignedUpAsync(app, editor);
        await GrantEditorAsync(email);
        using (var signedIn = await editor.PostAsync("/bff/sign-in", new { email, password = Journeys.Password }))
        {
            Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
        }

        // ---- What the link is for, out of Commerce's own copy of Catalog ----------------------------------------
        var pot = await EventuallyAsync(
            async () =>
            {
                var found = await editor.GetAsync<JsonElement>($"{Desk}/subjects?kind=equipment&q=Dutch");
                return found.GetProperty("subjects").GetArrayLength() == 1 ? found.GetProperty("subjects")[0] : null;
            },
            "Catalog's equipment never reached Commerce.");

        using var added = await editor.PostAsync(
            Desk,
            new
            {
                subjectKind = "equipment",
                subjectId = pot.GetProperty("id").GetGuid(),
                product = "Journey 6-quart Dutch oven",
                retailer = "Journey Kitchens",
                url = Address,
            });
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        var link = await BodyAsync(added);

        // ---- A recipe that uses it --------------------------------------------------------------------------------
        var slug = $"journey-pot-roast-{Guid.CreateVersion7():N}";
        var recipe = await EventuallyAsync(
            async () =>
            {
                // 400 on the taxonomy until Catalog's terms are in Recipes' projection.
                using var created = await editor.PostAsync(
                    "/api/v1/admin/recipes",
                    new
                    {
                        title = "Journey pot roast",
                        slug,
                        taxonomy = new { equipment = new[] { "dutch-oven" } },
                        ingredientGroups = new[] { new { lines = new[] { new { text = "2 kg beef chuck" } } } },
                        stepGroups = new[] { new { steps = new[] { new { text = "Braise it." } } } },
                    });
                return created.StatusCode == HttpStatusCode.Created ? await BodyAsync(created) : null;
            },
            "Recipes never took a recipe with a Dutch oven.");

        using (var published = await editor.PostAsync(
            $"/api/v1/admin/recipes/{recipe.GetProperty("id").GetGuid()}/publish", new { version = recipe.GetProperty("version").GetInt32() }))
        {
            Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        }

        // ---- The page a visitor and a crawler are sent, with JavaScript off ------------------------------------------
        using var visitor = new Browser(app);
        var page = await visitor.Client.GetStringAsync($"/recipes/{slug}", Cancel);

        Assert.Contains("Journey 6-quart Dutch oven", page, StringComparison.Ordinal);
        Assert.Contains($"href=\"{Address}\"", page, StringComparison.Ordinal);
        Assert.Contains("sponsored nofollow noopener", page, StringComparison.Ordinal);
        Assert.Contains("We may earn a commission", page, StringComparison.Ordinal);
        Assert.Contains("Affiliate link, Journey Kitchens", page, StringComparison.Ordinal);

        // ---- Turned off, it is gone from the next read -----------------------------------------------------------------
        using (var off = await editor.PostAsync(
            $"{Desk}/{link.GetProperty("id").GetGuid()}/turn-off", new { version = link.GetProperty("version").GetInt32() }))
        {
            Assert.Equal(HttpStatusCode.OK, off.StatusCode);
        }

        var after = await visitor.Client.GetStringAsync($"/recipes/{slug}", Cancel);
        Assert.Contains("Journey pot roast", after, StringComparison.Ordinal);
        Assert.DoesNotContain("Journey 6-quart Dutch oven", after, StringComparison.Ordinal);
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Journeys.Json, Cancel);

    private async Task GrantEditorAsync(string email)
    {
        await using var connection = new SqlConnection(await app.ConnectionStringAsync("pantrycooks"));
        await connection.OpenAsync(Cancel);
        await using var command = connection.CreateCommand();
        command.CommandText =
            "INSERT INTO [identity].[AccountRoles] ([UserId], [RoleId]) SELECT [Id], @role FROM [identity].[Accounts] WHERE [Email] = @email";
        command.Parameters.AddWithValue("@role", Guid.Parse(EditorRoleId));
        command.Parameters.AddWithValue("@email", email);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(Cancel));
    }

    /// <summary>Services that agree by event are waited for, never assumed (<c>.claude/rules/services.md</c>, "Consistency").</summary>
    private static async Task<JsonElement> EventuallyAsync(Func<Task<JsonElement?>> attempt, string whatDidNotHappen)
    {
        for (var tries = 0; tries < 90; tries++)
        {
            if (await attempt() is { } answer)
            {
                return answer;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), Cancel);
        }

        throw new InvalidOperationException(whatDidNotHappen);
    }
}
