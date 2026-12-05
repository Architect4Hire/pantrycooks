using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace PantryCooks.EndToEnd;

/// <summary>
/// The recipe library (RP.1.2, RC-01) across the real stack, and the one cross-service seam this prompt adds: an
/// editor uploads a picture through Media, the worker renders it, <c>Media.MediaReady</c> travels over the Service
/// Bus emulator into Recipes' own projection, and only then can a recipe name that picture. The recipe is published,
/// a visitor who is not signed in reads it with the whole <c>srcset</c> in one call, and after a rename the old
/// slug still answers with the canonical one.
///
/// One journey rather than several, because every journey in the run shares one address and so one account
/// rate-limit window at the gateway.
/// </summary>
[Collection(AppHostCollection.Name)]
public sealed class RecipeJourneyTests(AppHostFixture app)
{
    /// <summary>The Editor platform role's fixed id, as Identity's migration seeds it.</summary>
    private const string EditorRoleId = "0193a6c0-0000-7000-8000-000000000002";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_editor_publishes_a_recipe_with_a_photograph_and_a_visitor_reads_it()
    {
        // ---- An editor ----------------------------------------------------------------------------------------
        using var editor = new Browser(app);
        var email = await Journeys.SignedUpAsync(app, editor);
        await GrantEditorAsync(email);

        using var signedIn = await editor.PostAsync("/bff/sign-in", new { email, password = Journeys.Password });
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);

        // ---- A picture through the photo pipeline ------------------------------------------------------------
        var assetId = await UploadedAndRenderedAsync(editor);

        // ---- The picture reaches Recipes by event ------------------------------------------------------------
        //
        // Media publishes Media.MediaReady from the worker's own transaction; Recipes keeps the projection a recipe
        // page is drawn from. Until that message arrives a recipe cannot name the picture at all — which is what
        // makes the photo pipeline the only way one reaches a recipe (.claude/rules/media.md).
        var recipe = await EventuallyAsync<JsonElement>(async () =>
        {
            using var created = await editor.PostAsync(
                "/api/v1/admin/recipes",
                new
                {
                    title = "Weeknight Chicken Traybake",
                    slug = "weeknight-chicken-traybake",
                    summary = "One tray, one hour, no washing up.",
                    heroPictureAssetId = assetId,
                });

            if (created.StatusCode == HttpStatusCode.Created)
            {
                return (JsonElement?)await created.Content.ReadFromJsonAsync<JsonElement>(Journeys.Json, Cancel);
            }

            // 409 recipes.recipe.picture_not_ready.conflict until the event has been handled: the one refusal this
            // loop is waiting out. Anything else is a defect and fails the journey now.
            var problem = await created.Content.ReadFromJsonAsync<JsonElement>(Journeys.Json, Cancel);
            Assert.Equal(HttpStatusCode.Conflict, created.StatusCode);
            Assert.Equal("recipes.recipe.picture_not_ready.conflict", problem.GetProperty("code").GetString());
            Assert.Equal("later", problem.GetProperty("retry").GetString());
            return null;
        });

        var recipeId = recipe.GetProperty("id").GetGuid();
        Assert.Equal("draft", recipe.GetProperty("status").GetString());

        // ---- A draft is not public ---------------------------------------------------------------------------
        using var visitor = new Browser(app);
        using var draft = await visitor.Client.GetAsync("/api/v1/recipes/weeknight-chicken-traybake", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, draft.StatusCode);

        // ---- Published ---------------------------------------------------------------------------------------
        using var published = await editor.PostAsync(
            $"/api/v1/admin/recipes/{recipeId}/publish", new { version = recipe.GetProperty("version").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        var publishedRecipe = await published.Content.ReadFromJsonAsync<JsonElement>(Journeys.Json, Cancel);

        // ---- A visitor reads it, pictures and all, in one call -----------------------------------------------
        var read = await visitor.GetAsync<JsonElement>("/api/v1/recipes/weeknight-chicken-traybake");

        Assert.Equal("Weeknight Chicken Traybake", read.GetProperty("title").GetString());
        Assert.Equal(JsonValueKind.Null, read.GetProperty("redirectedFromSlug").ValueKind);

        // No video field at all until Media can hold one (ED-03, RP.10.17): an optional field added then is a
        // compatible change, and one shipped now would freeze a shape nobody has designed.
        Assert.False(read.TryGetProperty("video", out _));

        var hero = read.GetProperty("heroPicture");
        Assert.Equal(assetId, hero.GetProperty("assetId").GetGuid());
        Assert.Equal(400, hero.GetProperty("width").GetInt32());
        Assert.Equal(300, hero.GetProperty("height").GetInt32());
        Assert.Equal("A bowl of soup on a wooden table.", hero.GetProperty("altText").GetString());

        // ---- And it is already divided into groups, with nothing to divide --------------------------------
        //
        // A recipe created without any has one of each kind, unnamed (RC-03, RP.1.3), so RP.1.4's steps and
        // RP.1.8's lines always have exactly one group to belong to. A heading separates, and there is nothing
        // here to separate from, so the page is given none to draw.
        var onlyGroup = Assert.Single(read.GetProperty("ingredientGroups").EnumerateArray().ToList());
        var ingredientGroupId = onlyGroup.GetProperty("id").GetGuid();
        Assert.Equal(JsonValueKind.Null, onlyGroup.GetProperty("heading").ValueKind);
        Assert.Equal(
            JsonValueKind.Null,
            Assert.Single(read.GetProperty("stepGroups").EnumerateArray().ToList()).GetProperty("heading").ValueKind);

        var sources = hero.GetProperty("sources").EnumerateArray().ToList();
        Assert.Equal(["avif", "webp", "jpeg"], [.. sources.Select(source => source.GetProperty("format").GetString())]);

        // ---- And those renditions really are Media's bytes ---------------------------------------------------
        var avif = sources.Single(source => source.GetProperty("format").GetString() == "avif");
        Assert.Contains("320w", avif.GetProperty("srcset").GetString()!, StringComparison.Ordinal);

        var narrowest = avif.GetProperty("renditions").EnumerateArray().First().GetProperty("url").GetString()!;
        using var served = await visitor.Client.GetAsync(narrowest, Cancel);

        Assert.Equal(HttpStatusCode.OK, served.StatusCode);
        Assert.Equal("image/avif", served.Content.Headers.ContentType!.MediaType);
        Assert.NotEmpty(await served.Content.ReadAsByteArrayAsync(Cancel));

        // ---- A rename keeps the old slug working -------------------------------------------------------------
        using var renamed = await editor.SendAsync(
            HttpMethod.Put,
            $"/api/v1/admin/recipes/{recipeId}",
            new
            {
                title = "Sheet-Pan Chicken Traybake",
                slug = "sheet-pan-chicken-traybake",
                summary = "One tray, one hour, no washing up.",
                heroPictureAssetId = assetId,

                // The group it already had, by id, and a new one beside it. Naming the first by id is what keeps
                // it — and what will keep the lines in it once RP.1.8 puts any there.
                ingredientGroups = new object[]
                {
                    new { id = ingredientGroupId, name = "For the traybake" },
                    new { name = "For the dressing" },
                },
                version = publishedRecipe.GetProperty("version").GetInt32(),
            });

        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);

        var old = await visitor.GetAsync<JsonElement>("/api/v1/recipes/weeknight-chicken-traybake");
        Assert.Equal("sheet-pan-chicken-traybake", old.GetProperty("slug").GetString());
        Assert.Equal("weeknight-chicken-traybake", old.GetProperty("redirectedFromSlug").GetString());

        var canonical = await visitor.GetAsync<JsonElement>("/api/v1/recipes/sheet-pan-chicken-traybake");
        Assert.Equal(JsonValueKind.Null, canonical.GetProperty("redirectedFromSlug").ValueKind);
        Assert.Equal(recipeId, canonical.GetProperty("id").GetGuid());

        // Two groups now, so both headings are worth drawing — and the first group is the one that was there
        // before, with the same id, rather than a replacement wearing its name.
        var groups = canonical.GetProperty("ingredientGroups").EnumerateArray().ToList();
        Assert.Equal(
            ["For the traybake", "For the dressing"],
            [.. groups.Select(group => group.GetProperty("heading").GetString())]);
        Assert.Equal(ingredientGroupId, groups[0].GetProperty("id").GetGuid());

        // ---- Deleting the account takes the photograph off the published recipe ------------------------------
        //
        // The whole of PC-53 across three services over the real bus: Identity publishes, Media erases the bytes
        // and answers, Recipes erases its projection — the uploader's description and credit with it — takes the
        // picture off the recipe, and answers. The recipe stays published, because it is public content; what it
        // shows is what is left (PC-101).
        using var removal = await editor.PostAsync(
            "/api/v1/account/deletions", new { currentPassword = Journeys.Password });
        Assert.Equal(HttpStatusCode.OK, removal.StatusCode);

        var withoutPicture = await EventuallyAsync<JsonElement>(async () =>
        {
            var current = await visitor.GetAsync<JsonElement>("/api/v1/recipes/sheet-pan-chicken-traybake");
            return current.GetProperty("heroPicture").ValueKind == JsonValueKind.Null ? current : null;
        });

        Assert.Equal("Sheet-Pan Chicken Traybake", withoutPicture.GetProperty("title").GetString());
        Assert.Empty(withoutPicture.GetProperty("gallery").EnumerateArray());

        // And the rendition itself has gone from Media, so nothing anywhere still serves that photograph.
        using var gone = await visitor.Client.GetAsync(narrowest, Cancel);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }

    /// <summary>Uploads one picture and waits for the worker's renditions; the asset's id.</summary>
    private static async Task<Guid> UploadedAndRenderedAsync(Browser editor)
    {
        // The scanner loads its signature database on a cold start; until it answers, an upload is refused with a
        // 503 rather than stored unscanned (.claude/rules/media.md).
        var assetId = await EventuallyAsync(
            async () =>
            {
                using var form = Journeys.PictureForm();
                using var uploaded = await editor.PostFormAsync("/api/v1/media/uploads", form);

                return uploaded.StatusCode == HttpStatusCode.Accepted
                    ? (await uploaded.Content.ReadFromJsonAsync<JsonElement>(Journeys.Json, Cancel))
                        .GetProperty("id").GetGuid()
                    : (Guid?)null;
            },
            TimeSpan.FromMinutes(4));

        await EventuallyAsync<bool>(async () =>
        {
            var current = await editor.GetAsync<JsonElement>($"/api/v1/media/assets/{assetId}");
            return current.GetProperty("status").GetString() == "ready" ? true : null;
        });

        return assetId;
    }

    /// <summary>The role is granted in Identity's own tables; there is no route for it yet.</summary>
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

    /// <summary>
    /// Reads until <paramref name="read"/> answers. Two services agreeing by event are eventually consistent, so a
    /// journey waits for the answer rather than assuming the next request has it
    /// (<c>.claude/rules/services.md</c>, "Consistency").
    /// </summary>
    private static async Task<T> EventuallyAsync<T>(Func<Task<T?>> read, TimeSpan? within = null)
        where T : struct
    {
        var deadline = DateTimeOffset.UtcNow + (within ?? TimeSpan.FromMinutes(2));
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (await read() is { } answer)
            {
                return answer;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), Cancel);
        }

        throw new TimeoutException("The journey did not get there in time.");
    }
}
