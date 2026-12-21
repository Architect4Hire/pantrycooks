using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace PantryCooks.EndToEnd;

/// <summary>
/// A taxonomy merge across the real stack (AD-04, RP.4.5): Catalog's editor merges one cuisine into another; the event
/// reaches Recipes over the Service Bus emulator, whose sweep moves the recipe that named it and publishes it again;
/// and Search, told by both, answers the old hub's address with the one that stands for it, which the SSR host turns
/// into a 301. Three services and a host, none of which knows about the others' part.
/// </summary>
[Collection(AppHostCollection.Name)]
public sealed class TaxonomyJourneyTests(AppHostFixture app)
{
    /// <summary>The Editor platform role's fixed id, as Identity's migration seeds it.</summary>
    private const string EditorRoleId = "0193a6c0-0000-7000-8000-000000000002";

    private const string Terms = "/api/v1/admin/catalog/taxonomy";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_merged_cuisines_recipes_and_its_old_address_follow_the_one_that_stands_for_it()
    {
        using var editor = new Browser(app);
        var email = await Journeys.SignedUpAsync(app, editor);
        await GrantEditorAsync(email);
        using (var signedIn = await editor.PostAsync("/bff/sign-in", new { email, password = Journeys.Password }))
        {
            Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
        }

        // ---- Two names for one cuisine, and a recipe that has the wrong one -----------------------------------
        var survivor = await CreatedAsync(editor, "nordic", "Nordic", "Rye, pickles and butter.");
        var duplicate = await CreatedAsync(editor, "scandinavian", "Scandinavian", "The same food by another name.");

        var recipe = await EventuallyAsync(
            async () =>
            {
                // 400 on the taxonomy until the new term's event reaches Recipes' projection.
                using var created = await editor.PostAsync(
                    "/api/v1/admin/recipes",
                    new { title = "Rye bread", slug = "journey-rye-bread", taxonomy = new { cuisines = new[] { "scandinavian" } } });
                return created.StatusCode == HttpStatusCode.Created ? await BodyAsync(created) : null;
            },
            "Catalog's new cuisine never reached Recipes.");

        using (var published = await editor.PostAsync(
            $"/api/v1/admin/recipes/{recipe.GetProperty("id").GetGuid()}/publish", new { version = recipe.GetProperty("version").GetInt32() }))
        {
            Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        }

        using var visitor = new Browser(app);
        await EventuallyAsync(
            async () => await HubAsync(visitor, "scandinavian") is { } hub && hub.GetProperty("recipes").GetArrayLength() == 1
                && hub.GetProperty("lede").GetString() == "The same food by another name."
                    ? hub
                    : null,
            "The duplicate's hub never showed its recipe under its editors' words.");

        // ---- The merge ----------------------------------------------------------------------------------------
        using (var merged = await editor.PostAsync(
            $"{Terms}/{duplicate.GetProperty("id").GetGuid()}/merge",
            new
            {
                version = duplicate.GetProperty("version").GetInt32(),
                intoTermId = survivor.GetProperty("id").GetGuid(),
                intoVersion = survivor.GetProperty("version").GetInt32(),
            }))
        {
            Assert.Equal(HttpStatusCode.OK, merged.StatusCode);
        }

        // ---- The recipe follows ---------------------------------------------------------------------------------
        await EventuallyAsync(
            async () =>
            {
                var page = await visitor.GetAsync<JsonElement>("/api/v1/recipes/journey-rye-bread");
                var cuisines = page.GetProperty("taxonomy").GetProperty("cuisines");
                return cuisines.GetArrayLength() == 1 && cuisines[0].GetProperty("key").GetString() == "nordic" ? page : null;
            },
            "The recipe never moved to the cuisine that stands for the merged one.");

        // ---- And so does the old address, with the recipe in the hub it leads to ----------------------------------
        await EventuallyAsync(
            async () => await HubAsync(visitor, "scandinavian") is { } hub
                && hub.GetProperty("key").GetString() == "nordic"
                && hub.GetProperty("redirectedFromKey").GetString() == "scandinavian"
                && hub.GetProperty("recipes").GetArrayLength() == 1
                    ? hub
                    : null,
            "The old hub never answered with the one that stands for it.");

        using var browser = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            // The local development certificate; this test only ever talks to the AppHost on this machine.
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        })
        { BaseAddress = visitor.Client.BaseAddress };

        using var old = await browser.GetAsync("/cuisines/scandinavian", Cancel);
        Assert.Equal(HttpStatusCode.MovedPermanently, old.StatusCode);
        Assert.EndsWith("/cuisines/nordic", old.Headers.Location!.ToString(), StringComparison.Ordinal);
    }

    private static async Task<JsonElement> CreatedAsync(Browser editor, string key, string name, string lede)
    {
        using var created = await editor.PostAsync(
            Terms,
            new
            {
                facet = "cuisine",
                key,
                names = new[] { new { locale = "en-US", name } },
                landing = new[] { new { locale = "en-US", lede, body = "Cold-weather cooking." } },
            });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return await BodyAsync(created);
    }

    private static async Task<JsonElement?> HubAsync(Browser visitor, string key)
    {
        using var answer = await visitor.Client.GetAsync($"/api/v1/search/hubs/cuisines/{key}", Cancel);
        return answer.StatusCode == HttpStatusCode.OK ? await BodyAsync(answer) : null;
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
