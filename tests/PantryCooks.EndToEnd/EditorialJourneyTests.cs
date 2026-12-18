using System.Net;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace PantryCooks.EndToEnd;

/// <summary>
/// The editorial CMS workflow (AD-01, RP.4.1) across the real stack: the desk refused to everyone but its own four
/// roles, a piece written, reviewed, approved and scheduled by three different people, and the <b>Worker</b>
/// publishing it when its instant arrives — the whole loop every editorial page will hang from.
/// </summary>
/// <remarks>
/// <para>
/// The platform roles are granted in Identity's own tables for want of a route, as the moderation journey grants
/// them (RP.0.9, RP.3.2).
/// </para>
/// <para>
/// The publication at the end is nobody's request: the piece is scheduled a moment ahead and the journey waits for
/// Editorial's Worker to find it, so what is proved is the real sweep against the real database, not a facade call.
/// </para>
/// </remarks>
[Collection(AppHostCollection.Name)]
public sealed class EditorialJourneyTests(AppHostFixture app)
{
    /// <summary>The platform roles' fixed ids, as Identity's migrations seed them.</summary>
    private const string EditorRoleId = "0193a6c0-0000-7000-8000-000000000002";

    private const string WriterRoleId = "0193a6c0-0000-7000-8000-000000000005";

    private const string PublisherRoleId = "0193a6c0-0000-7000-8000-000000000006";

    private const string TestKitchenRoleId = "0193a6c0-0000-7000-8000-000000000003";

    private const string Desk = "/api/v1/admin/cms/items";

    private const string Kitchen = "/api/v1/admin/cms/recipe-tests";

    private const string Contributors = "/api/v1/admin/cms/contributors";

    private const string DeskArticles = "/api/v1/admin/cms/articles";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_piece_is_written_reviewed_approved_scheduled_and_published_by_the_worker()
    {
        // A visitor and a signed-in cook are refused: the desk is its four roles' and nobody else's.
        using var visitor = new Browser(app);
        using var refusedAnonymous = await visitor.Client.GetAsync(Desk, Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, refusedAnonymous.StatusCode);

        using var cook = new Browser(app);
        await Journeys.SignedUpAndInAsync(app, cook);
        using var refusedCook = await cook.Client.GetAsync(Desk, Cancel);
        Assert.Equal(HttpStatusCode.Forbidden, refusedCook.StatusCode);

        var writer = await DeskMemberAsync(WriterRoleId);
        var editor = await DeskMemberAsync(EditorRoleId);
        var publisher = await DeskMemberAsync(PublisherRoleId);

        // The writer drafts a piece.
        var slug = $"braising-explained-{Guid.CreateVersion7():N}";
        using var created = await writer.PostAsync(Desk, new
        {
            kind = "article",
            title = "Braising, explained",
            slug,
            summary = "Low, slow and covered.",
        });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var piece = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync(Cancel), Journeys.Json)
            .GetProperty("item");
        var id = piece.GetProperty("id").GetGuid();

        // The server says what this caller may do next, so no page reasons about states.
        Assert.Equal("draft", piece.GetProperty("state").GetString());
        Assert.Equal(["submit"], piece.GetProperty("available").EnumerateArray().Select(verb => verb.GetString()));

        var submitted = await MoveAsync(writer, id, piece.GetProperty("version").GetInt32(), "submit");
        Assert.Equal("in-review", submitted.GetProperty("state").GetString());

        // The writer cannot approve their own work, and the editor cannot publish it: no desk role implies another.
        using var writerApproving = await writer.PostAsync(
            $"{Desk}/{id}/transitions",
            new { version = submitted.GetProperty("version").GetInt32(), verb = "approve" });
        Assert.Equal(HttpStatusCode.Forbidden, writerApproving.StatusCode);

        var approved = await MoveAsync(editor, id, submitted.GetProperty("version").GetInt32(), "approve");
        Assert.Equal("approved", approved.GetProperty("state").GetString());

        using var editorPublishing = await editor.PostAsync(
            $"{Desk}/{id}/transitions",
            new { version = approved.GetProperty("version").GetInt32(), verb = "publish" });
        Assert.Equal(HttpStatusCode.Forbidden, editorPublishing.StatusCode);

        // The publisher schedules it a moment ahead, and nobody publishes it: the Worker does, when the instant
        // arrives.
        var scheduled = await MoveAsync(
            publisher,
            id,
            approved.GetProperty("version").GetInt32(),
            "schedule",
            publishAt: DateTimeOffset.UtcNow.AddSeconds(5));

        Assert.Equal("scheduled", scheduled.GetProperty("state").GetString());
        Assert.True(scheduled.TryGetProperty("scheduledFor", out var instant) && instant.ValueKind is JsonValueKind.String);

        var published = await EventuallyAsync(
            async () =>
            {
                var read = await publisher.GetAsync<JsonElement>($"{Desk}/{id}");
                var state = read.GetProperty("item").GetProperty("state").GetString();
                return state == "published" ? read.GetProperty("item") : (JsonElement?)null;
            },
            "Editorial's Worker did not publish the scheduled piece.");

        Assert.NotEqual(JsonValueKind.Null, published.GetProperty("publishedAt").ValueKind);

        // The instant is cleared on the way out, so no pass can publish it a second time.
        Assert.Equal(JsonValueKind.Null, published.GetProperty("scheduledFor").ValueKind);

        // Every state change is written down, and the Worker's publication is recorded as the service, because
        // nobody was asking (RP.3.1, AD-09).
        var admin = await DeskMemberAsync("0193a6c0-0000-7000-8000-000000000004");
        var audit = await admin.GetAsync<JsonElement>($"/api/v1/admin/editorial/audit?subjectId={id}");
        var rows = audit.GetProperty("items").EnumerateArray().ToList();

        Assert.Equal(
            ["editorial.item.published", "editorial.item.scheduled", "editorial.item.approved",
             "editorial.item.submitted", "editorial.item.created"],
            rows.Select(row => row.GetProperty("action").GetString()));

        var byTheWorker = rows[0];
        Assert.Equal("service:editorial", byTheWorker.GetProperty("actorRole").GetString());
        Assert.Equal(JsonValueKind.Null, byTheWorker.GetProperty("actorAccountId").ValueKind);
    }

    [Fact]
    public async Task The_test_kitchens_verdict_reaches_the_recipes_own_page()
    {
        // ED-01, RP.4.2, across three services: an editor publishes a recipe in Recipes; a test-kitchen cook finds it
        // on Editorial's desk, which reads Recipes' internal API over the one hop the AppHost declares; the verdict is
        // published to Recipes, which marks its own recipe; and a visitor reads the badge, the date and the kitchen's
        // notes on the public page.
        var editor = await DeskMemberAsync(EditorRoleId);
        var tester = await DeskMemberAsync(TestKitchenRoleId);
        var slug = $"kitchen-{Guid.CreateVersion7():N}";

        using var created = await editor.PostAsync(
            "/api/v1/admin/recipes",
            new
            {
                title = "A recipe our kitchen cooked",
                slug,
                ingredientGroups = new[] { new { lines = new[] { new { text = "2 onions" } } } },
                stepGroups = new[] { new { steps = new[] { new { text = "Cook them." } } } },
            });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var recipe = JsonSerializer.Deserialize<JsonElement>(
            await created.Content.ReadAsStringAsync(Cancel), Journeys.Json);
        var recipeId = recipe.GetProperty("id").GetGuid();

        using var madePublic = await editor.PostAsync(
            $"/api/v1/admin/recipes/{recipeId}/publish",
            new { version = recipe.GetProperty("version").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, madePublic.StatusCode);

        // An editor reads the kitchen's verdicts and may not write one: the four roles read this desk, and the mark
        // is the test kitchen's alone.
        using var byEditor = await editor.SendAsync(
            HttpMethod.Put, $"{Kitchen}/{recipeId}", new { version = 0, notes = "Not mine." });
        Assert.Equal(HttpStatusCode.Forbidden, byEditor.StatusCode);

        // The tester finds the recipe by the address on its page — Editorial's one synchronous hop to Recipes.
        var subject = await tester.GetAsync<JsonElement>($"{Kitchen}/recipes/{slug}");
        Assert.Equal(recipeId, subject.GetProperty("recipeId").GetGuid());
        Assert.Equal("A recipe our kitchen cooked", subject.GetProperty("title").GetString());
        Assert.Equal(JsonValueKind.Null, subject.GetProperty("test").ValueKind);
        Assert.Equal(JsonValueKind.Null, subject.GetProperty("markedAt").ValueKind);

        using var recorded = await tester.SendAsync(
            HttpMethod.Put, $"{Kitchen}/{recipeId}", new { version = 0, notes = "Two onions, and give them the time." });
        Assert.Equal(HttpStatusCode.OK, recorded.StatusCode);

        // And Recipes marks its own recipe, on Editorial.RecipeTested and on nothing else.
        using var visitor = new Browser(app);
        var page = await EventuallyAsync(
            async () =>
            {
                var read = await visitor.GetAsync<JsonElement>($"/api/v1/recipes/{slug}");
                var kitchen = read.GetProperty("testKitchen");
                return kitchen.GetProperty("tested").GetBoolean() ? kitchen : (JsonElement?)null;
            },
            "Recipes never marked the recipe tested from Editorial's verdict.");

        Assert.NotEqual(JsonValueKind.Null, page.GetProperty("testedAt").ValueKind);
        Assert.Equal("Two onions, and give them the time.", page.GetProperty("notes").GetString());

        // And taking it back takes the badge and the notes off the page.
        var standing = await tester.GetAsync<JsonElement>($"{Kitchen}/{recipeId}");
        using var withdrawn = await tester.SendAsync(
            HttpMethod.Delete, $"{Kitchen}/{recipeId}?version={standing.GetProperty("version").GetInt32()}", new { });
        Assert.Equal(HttpStatusCode.OK, withdrawn.StatusCode);

        var after = await EventuallyAsync(
            async () =>
            {
                var read = await visitor.GetAsync<JsonElement>($"/api/v1/recipes/{slug}");
                var kitchen = read.GetProperty("testKitchen");
                return kitchen.GetProperty("tested").GetBoolean() ? (JsonElement?)null : kitchen;
            },
            "Recipes never took the mark off when the kitchen withdrew its verdict.");

        Assert.Equal(JsonValueKind.Null, after.GetProperty("notes").ValueKind);
    }

    [Fact]
    public async Task A_byline_links_to_a_contributors_page_only_once_the_desk_has_published_it()
    {
        // ED-09, RP.4.3: a contributor's page is a piece of editorial content, so it goes public the way everything
        // else on this desk does — an editor passes it, a publisher publishes it — and a byline to it links only then.
        var writer = await DeskMemberAsync(WriterRoleId);
        var editor = await DeskMemberAsync(EditorRoleId);
        var publisher = await DeskMemberAsync(PublisherRoleId);

        using var visitor = new Browser(app);
        var anaSlug = $"ana-reyes-{Guid.CreateVersion7():N}";
        var samSlug = $"sam-okafor-{Guid.CreateVersion7():N}";

        // Two contributors: one the desk will publish, one it will leave as a draft.
        var ana = await ContributorAsync(writer, "Ana Reyes", anaSlug, "staff", "https://anareyes.example");
        var sam = await ContributorAsync(writer, "Sam Okafor", samSlug, "pantrypress", "https://weeknightbakes.example");

        // Neither page exists yet: a page the desk has not published is the same 404 as an address nobody has taken.
        using var tooEarly = await visitor.Client.GetAsync($"/api/v1/contributors/{anaSlug}", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, tooEarly.StatusCode);

        // A contributor is not made through the desk's generic create: its body would belong to nothing.
        using var wrongRoute = await writer.PostAsync(Desk, new { kind = "contributor", title = "Nobody", slug = "nobody" });
        Assert.Equal(HttpStatusCode.BadRequest, wrongRoute.StatusCode);

        // Ana's page goes through the one workflow. The writer cannot pass their own page, so the editor does.
        var anaId = ana.GetProperty("item").GetProperty("id").GetGuid();
        var submitted = await MoveAsync(writer, anaId, ana.GetProperty("item").GetProperty("version").GetInt32(), "submit");
        var approved = await MoveAsync(editor, anaId, submitted.GetProperty("version").GetInt32(), "approve");
        await MoveAsync(publisher, anaId, approved.GetProperty("version").GetInt32(), "publish");

        // And now there is a page, with what a reader is told and nothing else.
        var page = await visitor.GetAsync<JsonElement>($"/api/v1/contributors/{anaSlug}");
        Assert.Equal("Ana Reyes", page.GetProperty("name").GetString());
        Assert.Equal("staff", page.GetProperty("origin").GetString());
        Assert.Equal("https://anareyes.example", page.GetProperty("externalUrl").GetString());
        Assert.False(page.TryGetProperty("accountId", out _));
        Assert.False(page.TryGetProperty("state", out _));

        // Sam's page is still a draft, so his name is on a byline without a link.
        var pieceSlug = $"braised-{Guid.CreateVersion7():N}";
        using var createdPiece = await writer.PostAsync(Desk, new
        {
            kind = "article",
            title = "Braised everything",
            slug = pieceSlug,
        });

        Assert.Equal(HttpStatusCode.Created, createdPiece.StatusCode);
        var piece = JsonSerializer
            .Deserialize<JsonElement>(await createdPiece.Content.ReadAsStringAsync(Cancel), Journeys.Json)
            .GetProperty("item");

        var samId = sam.GetProperty("item").GetProperty("id").GetGuid();
        using var saved = await writer.SendAsync(HttpMethod.Put, $"{Desk}/{piece.GetProperty("id").GetGuid()}", new
        {
            version = piece.GetProperty("version").GetInt32(),
            title = "Braised everything",
            slug = pieceSlug,
            byline = new[] { anaId, samId },
        });

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var byline = JsonSerializer
            .Deserialize<JsonElement>(await saved.Content.ReadAsStringAsync(Cancel), Journeys.Json)
            .GetProperty("item")
            .GetProperty("byline")
            .EnumerateArray()
            .ToList();

        Assert.Equal(["Ana Reyes", "Sam Okafor"], byline.Select(name => name.GetProperty("name").GetString()));
        Assert.Equal([true, false], byline.Select(name => name.GetProperty("linked").GetBoolean()));

        // Archiving Ana's page takes the link off her name and the page off the public.
        var standing = await publisher.GetAsync<JsonElement>($"{Desk}/{anaId}");
        await MoveAsync(publisher, anaId, standing.GetProperty("item").GetProperty("version").GetInt32(), "archive");

        using var gone = await visitor.Client.GetAsync($"/api/v1/contributors/{anaSlug}", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);

        var after = await writer.GetAsync<JsonElement>($"{Desk}/{piece.GetProperty("id").GetGuid()}");
        Assert.All(
            after.GetProperty("item").GetProperty("byline").EnumerateArray(),
            name => Assert.False(name.GetProperty("linked").GetBoolean()));
    }

    [Fact]
    public async Task An_article_is_published_with_a_live_recipe_card_and_listed_for_crawlers()
    {
        // ED-02, RP.4.4, across three services: an editor publishes a recipe in Recipes, which reaches Search's copy
        // on RecipeVersionPublished; a writer builds an article out of blocks with that recipe's id in one of them;
        // the desk publishes it; and a visitor reads the article from Editorial and its card from Search, which is
        // what makes the card the recipe's live title and never a copy.
        var writer = await DeskMemberAsync(WriterRoleId);
        var editor = await DeskMemberAsync(EditorRoleId);
        var publisher = await DeskMemberAsync(PublisherRoleId);
        using var visitor = new Browser(app);

        var recipeSlug = $"short-ribs-{Guid.CreateVersion7():N}";
        using var recipeCreated = await editor.PostAsync(
            "/api/v1/admin/recipes",
            new
            {
                title = "Braised short ribs",
                slug = recipeSlug,
                ingredientGroups = new[] { new { lines = new[] { new { text = "2 kg short ribs" } } } },
                stepGroups = new[] { new { steps = new[] { new { text = "Braise them." } } } },
            });

        Assert.Equal(HttpStatusCode.Created, recipeCreated.StatusCode);
        var recipe = JsonSerializer.Deserialize<JsonElement>(
            await recipeCreated.Content.ReadAsStringAsync(Cancel), Journeys.Json);
        var recipeId = recipe.GetProperty("id").GetGuid();

        using var recipePublished = await editor.PostAsync(
            $"/api/v1/admin/recipes/{recipeId}/publish",
            new { version = recipe.GetProperty("version").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, recipePublished.StatusCode);

        // Search's copy is fed by Recipes' publication, so the card exists only once that has arrived.
        await EventuallyAsync(
            async () =>
            {
                var cards = await visitor.GetAsync<JsonElement>($"/api/v1/search/recipes/cards?ids={recipeId}");
                return cards.GetProperty("recipes").GetArrayLength() == 1 ? cards : (JsonElement?)null;
            },
            "Search never held a card for the published recipe.");

        var articleSlug = $"braising-{Guid.CreateVersion7():N}";
        using var created = await writer.PostAsync(Desk, new
        {
            kind = "article",
            title = "Braising, explained",
            slug = articleSlug,
            summary = "Low, slow and covered.",
        });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var piece = JsonSerializer
            .Deserialize<JsonElement>(await created.Content.ReadAsStringAsync(Cancel), Journeys.Json)
            .GetProperty("item");
        var articleId = piece.GetProperty("id").GetGuid();

        using var written = await writer.SendAsync(HttpMethod.Put, $"{DeskArticles}/{articleId}", new
        {
            version = piece.GetProperty("version").GetInt32(),
            title = "Braising, explained",
            slug = articleSlug,
            summary = "Low, slow and covered.",
            blocks = new object[]
            {
                new { kind = "heading", text = "Why it works" },
                new { kind = "paragraph", text = "Collagen melts at a temperature water never leaves." },
                new { kind = "list", items = new[] { "A heavy pot", "A tight lid" }, ordered = false },
                new { kind = "recipe", recipeId },
            },
        });

        Assert.Equal(HttpStatusCode.OK, written.StatusCode);
        var article = JsonSerializer.Deserialize<JsonElement>(
            await written.Content.ReadAsStringAsync(Cancel), Journeys.Json);
        Assert.Equal(4, article.GetProperty("blocks").GetArrayLength());

        // Nothing is public until the desk has published it, whatever is written in it.
        using var tooEarly = await visitor.Client.GetAsync($"/api/v1/articles/{articleSlug}", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, tooEarly.StatusCode);

        var version = article.GetProperty("item").GetProperty("version").GetInt32();
        var submitted = await MoveAsync(writer, articleId, version, "submit");
        var approved = await MoveAsync(editor, articleId, submitted.GetProperty("version").GetInt32(), "approve");
        await MoveAsync(publisher, articleId, approved.GetProperty("version").GetInt32(), "publish");

        var page = await visitor.GetAsync<JsonElement>($"/api/v1/articles/{articleSlug}");
        var blocks = page.GetProperty("blocks").EnumerateArray().ToList();

        Assert.Equal("Braising, explained", page.GetProperty("title").GetString());
        Assert.Equal(["heading", "paragraph", "list", "recipe"], blocks.Select(block => block.GetProperty("kind").GetString()));

        // The one thing the article holds about the recipe is its id: the title, the rating and the picture a reader
        // sees are Search's to answer when the page renders.
        var embedded = blocks[3];
        Assert.Equal(recipeId, embedded.GetProperty("recipeId").GetGuid());
        Assert.Equal(JsonValueKind.Null, embedded.GetProperty("text").ValueKind);

        var cards = await visitor.GetAsync<JsonElement>($"/api/v1/search/recipes/cards?ids={recipeId}");
        var card = cards.GetProperty("recipes").EnumerateArray().Single();
        Assert.Equal("Braised short ribs", card.GetProperty("title").GetString());
        Assert.Equal(recipeSlug, card.GetProperty("slug").GetString());

        // And a crawler is told where it is (NF-06): Editorial answers its own part of the sitemap.
        var sitemap = await visitor.GetAsync<JsonElement>("/api/v1/sitemaps/articles");
        Assert.Contains(
            sitemap.GetProperty("entries").EnumerateArray(),
            entry => entry.GetProperty("slug").GetString() == articleSlug);
    }

    /// <summary>Writes a contributor's page as a draft, which must succeed.</summary>
    private async Task<JsonElement> ContributorAsync(
        Browser browser, string name, string slug, string origin, string? externalUrl)
    {
        using var created = await browser.PostAsync(
            Contributors, new { name, slug, origin, externalUrl, mine = false });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        return JsonSerializer.Deserialize<JsonElement>(
            await created.Content.ReadAsStringAsync(Cancel), Journeys.Json);
    }

    /// <summary>A signed-in browser whose account holds one platform role.</summary>
    private async Task<Browser> DeskMemberAsync(string roleId)
    {
        var browser = new Browser(app);
        var email = await Journeys.SignedUpAsync(app, browser);
        await GrantAsync(email, roleId);

        using var signedIn = await browser.PostAsync(
            "/bff/sign-in", new { email, password = Journeys.Password });

        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
        return browser;
    }

    private async Task<JsonElement> MoveAsync(
        Browser browser, Guid id, int version, string verb, DateTimeOffset? publishAt = null)
    {
        using var response = await browser.PostAsync(
            $"{Desk}/{id}/transitions",
            publishAt is { } instant
                ? new { version, verb, publishAt = instant }
                : (object)new { version, verb });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return JsonSerializer
            .Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(Cancel), Journeys.Json)
            .GetProperty("item");
    }

    private async Task GrantAsync(string email, string roleId)
    {
        await using var connection = new SqlConnection(await app.ConnectionStringAsync("pantrycooks"));
        await connection.OpenAsync(Cancel);
        await using var command = connection.CreateCommand();
        command.CommandText =
            "INSERT INTO [identity].[AccountRoles] ([UserId], [RoleId]) SELECT [Id], @role FROM [identity].[Accounts] WHERE [Email] = @email";
        command.Parameters.AddWithValue("@role", Guid.Parse(roleId));
        command.Parameters.AddWithValue("@email", email);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(Cancel));
    }

    private static async Task<JsonElement> EventuallyAsync(Func<Task<JsonElement?>> attempt, string whatDidNotHappen)
    {
        for (var tries = 0; tries < 60; tries++)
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
