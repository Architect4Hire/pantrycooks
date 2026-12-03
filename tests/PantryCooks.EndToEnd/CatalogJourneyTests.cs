using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace PantryCooks.EndToEnd;

/// <summary>
/// The ingredient catalogue (RP.0.9, AD-03) across the real stack: the starter catalogue loaded into SQL Server 2025 by
/// the Catalog service from empty, a visitor's lookups through the gateway, and the editors' routes refused to a
/// person without the Editor role and answered for one with it.
/// </summary>
[Collection(AppHostCollection.Name)]
public sealed class CatalogJourneyTests(AppHostFixture app)
{
    /// <summary>The Editor platform role's fixed id, as Identity's migration seeds it.</summary>
    private const string EditorRoleId = "0193a6c0-0000-7000-8000-000000000002";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_visitor_looks_up_the_starter_catalogue_and_an_editor_changes_it()
    {
        using var visitor = new Browser(app);

        // The starter catalogue loads behind startup; it is there within moments of the service being healthy.
        var lookup = await EventuallyAsync(async () =>
        {
            var answer = await visitor.GetAsync<JsonElement>("/api/v1/catalog/ingredients/lookup?q=courgettes");
            return answer.GetProperty("match").ValueKind == JsonValueKind.Object ? answer : (JsonElement?)null;
        });
        Assert.Equal("zucchini", lookup.GetProperty("match").GetProperty("key").GetString());

        var unknown = await visitor.GetAsync<JsonElement>("/api/v1/catalog/ingredients/lookup?q=dragonfruit%20jam");
        Assert.Equal(JsonValueKind.Null, unknown.GetProperty("match").ValueKind);

        var onion = await visitor.GetAsync<JsonElement>("/api/v1/catalog/ingredients/onion");
        Assert.Equal(160m, onion.GetProperty("density").GetProperty("grams").GetDecimal());
        Assert.Equal(9, onion.GetProperty("allergens").GetArrayLength());

        // A visitor and a signed-in cook without the role are refused the editors' routes.
        using var anonymous = await visitor.Client.GetAsync("/api/v1/admin/catalog/ingredients", Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        using var cook = new Browser(app);
        await Journeys.SignedUpAndInAsync(app, cook);
        using var refused = await cook.Client.GetAsync("/api/v1/admin/catalog/ingredients", Cancel);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

        // An editor: the role is granted in Identity's own tables (there is no route for it yet), then they sign in.
        using var editor = new Browser(app);
        var email = await Journeys.SignedUpAsync(app, editor);
        await GrantEditorAsync(email);
        using var signedIn = await editor.PostAsync("/bff/sign-in", new { email, password = Journeys.Password });
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);

        using var created = await editor.PostAsync("/api/v1/admin/catalog/ingredients", new
        {
            key = "yuzu",
            names = new[] { new { locale = "en-US", singular = "yuzu", plural = "yuzus" } },
            synonyms = new[] { new { locale = "en-US", singular = "yuja", plural = (string?)null } },
            aisle = "produce",
            density = (object?)null,
            allergens = new[] { new { allergen = "sesame", status = "does-not-contain", source = "editor-review", citation = "A whole citrus fruit." } },
            nutrition = Array.Empty<object>(),
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var found = await visitor.GetAsync<JsonElement>("/api/v1/catalog/ingredients/lookup?q=Yuja");
        Assert.Equal("yuzu", found.GetProperty("match").GetProperty("key").GetString());
    }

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

    private static async Task<JsonElement> EventuallyAsync(Func<Task<JsonElement?>> attempt)
    {
        for (var tries = 0; tries < 60; tries++)
        {
            if (await attempt() is { } answer)
            {
                return answer;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), Cancel);
        }

        throw new InvalidOperationException("The starter catalogue did not load.");
    }
}
