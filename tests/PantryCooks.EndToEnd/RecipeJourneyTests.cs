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

        using var visitorOfCatalog = new Browser(app);

        // ---- A picture through the photo pipeline ------------------------------------------------------------
        var assetId = await UploadedAndRenderedAsync(editor);

        // ---- The managed taxonomy, from Catalog's starter list (RP.1.6) ----------------------------------------
        //
        // Catalog loads its starter terms behind startup and publishes each from its outbox; a visitor's read of the
        // list goes through the gateway to Catalog.
        var cuisines = await EventuallyAsync<JsonElement>(async () =>
        {
            var offered = await visitorOfCatalog.GetAsync<JsonElement>("/api/v1/catalog/taxonomy?facet=cuisine");
            var terms = offered.GetProperty("facets")[0].GetProperty("terms");
            return terms.GetArrayLength() > 0 ? terms : null;
        });
        Assert.Contains(
            cuisines.EnumerateArray(),
            term => term.GetProperty("key").GetString() == "american" && term.GetProperty("name").GetString() == "American");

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
                    times = new { prepMinutes = 15, cookMinutes = 45 },
                    @yield = new { text = "One large tray", servings = 4 },
                    difficulty = "easy",
                    taxonomy = new
                    {
                        cuisines = new[] { "american" },
                        courses = new[] { "main-dish" },
                        techniques = new[] { "roasting" },
                        equipment = new[] { "sheet-pan" },
                    },
                });

            if (created.StatusCode == HttpStatusCode.Created)
            {
                return (JsonElement?)await created.Content.ReadFromJsonAsync<JsonElement>(Journeys.Json, Cancel);
            }

            var problem = await created.Content.ReadFromJsonAsync<JsonElement>(Journeys.Json, Cancel);

            // 400 on the taxonomy alone until Catalog's terms reach Recipes' projection — by Catalog.TaxonomyTermChanged
            // over the emulator, or by Recipes' startup backfill through Catalog's internal API, whichever is first
            // (PC-127, PC-130). Checked before the picture, because Business answers every problem with the content
            // at once and a picture is looked at only when the rest is sound.
            if (created.StatusCode == HttpStatusCode.BadRequest)
            {
                Assert.Equal("recipes.recipe.invalid", problem.GetProperty("code").GetString());
                Assert.All(
                    problem.GetProperty("errors").EnumerateObject(),
                    error => Assert.StartsWith("taxonomy.", error.Name, StringComparison.Ordinal));
                return null;
            }

            // 409 recipes.recipe.picture_not_ready.conflict until the event has been handled: the other refusal this
            // loop is waiting out. Anything else is a defect and fails the journey now.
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

        // ---- Its times, with the total the server worked out (RC-05, RP.1.5) ---------------------------------
        //
        // Entered as two parts and read back with a third figure no one typed: the total is the sum of the parts
        // entered, computed on the read and stored nowhere (PC-122). Read from the columns MigrationService added.
        var times = read.GetProperty("times");
        Assert.Equal(15, times.GetProperty("prepMinutes").GetInt32());
        Assert.Equal(45, times.GetProperty("cookMinutes").GetInt32());
        Assert.Equal(JsonValueKind.Null, times.GetProperty("restMinutes").ValueKind);
        Assert.Equal(60, times.GetProperty("totalMinutes").GetInt32());
        Assert.Equal("One large tray", read.GetProperty("yield").GetProperty("text").GetString());
        Assert.Equal(4, read.GetProperty("yield").GetProperty("servings").GetInt32());
        Assert.Equal("easy", read.GetProperty("difficulty").GetString());

        // ---- Where it came from, and the test kitchen's mark (RC-10, RP.1.7) ---------------------------------
        //
        // Written by the editors' desk, so editorial; not tested, because no one in the test kitchen has marked it;
        // and no author on a public page, which carries a byline only once there are profiles (PC-139).
        Assert.Equal("editorial", read.GetProperty("source").GetString());
        Assert.False(read.GetProperty("testKitchen").GetProperty("tested").GetBoolean());
        Assert.False(read.TryGetProperty("authorAccountId", out _));
        Assert.NotEqual(JsonValueKind.Null, publishedRecipe.GetProperty("authorAccountId").ValueKind);

        // ---- Its terms, by key and by Catalog's name for them (RC-06, RP.1.6) ----------------------------------
        //
        // Sent as keys, stored as Catalog's term ids, and read back with the names from Recipes' own projection:
        // the page makes no call to Catalog to draw them.
        var taxonomy = read.GetProperty("taxonomy");
        var american = Assert.Single(taxonomy.GetProperty("cuisines").EnumerateArray().ToList());
        Assert.Equal("american", american.GetProperty("key").GetString());
        Assert.Equal("American", american.GetProperty("name").GetString());
        Assert.Equal("Sheet pan", Assert.Single(taxonomy.GetProperty("equipment").EnumerateArray().ToList()).GetProperty("name").GetString());
        Assert.Equal(0, taxonomy.GetProperty("seasons").GetArrayLength());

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
        Assert.Empty(onlyGroup.GetProperty("lines").EnumerateArray());

        var onlyStepGroup = Assert.Single(read.GetProperty("stepGroups").EnumerateArray().ToList());
        var stepGroupId = onlyStepGroup.GetProperty("id").GetGuid();
        Assert.Equal(JsonValueKind.Null, onlyStepGroup.GetProperty("heading").ValueKind);
        Assert.Empty(onlyStepGroup.GetProperty("steps").EnumerateArray());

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
                // it, and the lines in it, which RP.1.8 parses.
                ingredientGroups = new object[]
                {
                    new
                    {
                        id = ingredientGroupId,
                        name = "For the traybake",
                        lines = new object[] { new { text = "6 chicken thighs" }, new { text = "2 peppers" } },
                    },
                    new { name = "For the dressing", lines = new object[] { new { text = "1 lemon" } } },
                },
                version = publishedRecipe.GetProperty("version").GetInt32(),
            });

        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        var withLines = await renamed.Content.ReadFromJsonAsync<JsonElement>(Journeys.Json, Cancel);

        // The save said nothing about stepGroups, and that leaves them exactly as they are (PC-116) — the rule
        // that replaced RP.1.3's before anything went inside a group.
        Assert.Equal(
            stepGroupId,
            Assert.Single(withLines.GetProperty("stepGroups").EnumerateArray().ToList()).GetProperty("id").GetGuid());

        var old = await visitor.GetAsync<JsonElement>("/api/v1/recipes/weeknight-chicken-traybake");
        Assert.Equal("sheet-pan-chicken-traybake", old.GetProperty("slug").GetString());
        Assert.Equal("weeknight-chicken-traybake", old.GetProperty("redirectedFromSlug").GetString());

        var canonical = await visitor.GetAsync<JsonElement>("/api/v1/recipes/sheet-pan-chicken-traybake");
        Assert.Equal(JsonValueKind.Null, canonical.GetProperty("redirectedFromSlug").ValueKind);
        Assert.Equal(recipeId, canonical.GetProperty("id").GetGuid());

        // The rename sent no times, yield or difficulty, and the PUT replaces: all three are cleared (PC-126),
        // unlike the step groups beside them, which an omission leaves alone (PC-116).
        Assert.Equal(JsonValueKind.Null, canonical.GetProperty("times").ValueKind);
        Assert.Equal(JsonValueKind.Null, canonical.GetProperty("yield").ValueKind);
        Assert.Equal(JsonValueKind.Null, canonical.GetProperty("difficulty").ValueKind);

        // And its terms, by the same rule (PC-131): each facet is answered, and empty.
        Assert.All(
            canonical.GetProperty("taxonomy").EnumerateObject(),
            facet => Assert.Equal(0, facet.Value.GetArrayLength()));

        // Two groups now, so both headings are worth drawing — and the first group is the one that was there
        // before, with the same id, rather than a replacement wearing its name.
        var groups = canonical.GetProperty("ingredientGroups").EnumerateArray().ToList();
        Assert.Equal(
            ["For the traybake", "For the dressing"],
            [.. groups.Select(group => group.GetProperty("heading").GetString())]);
        Assert.Equal(ingredientGroupId, groups[0].GetProperty("id").GetGuid());
        Assert.Equal(["6 chicken thighs", "2 peppers"], [.. groups[0].GetProperty("lines").EnumerateArray()
            .Select(line => line.GetProperty("text").GetString())]);

        // ---- The lines, parsed against Catalog's starter catalogue (RP.1.8, RC-02) ------------------------------
        // Recipes' projection of Catalog's ingredients is filled by Catalog.IngredientChanged and by the backfill
        // when Recipes starts (PC-141); until it holds chicken thighs, the line is "no ingredient". A save parses
        // every line again, so the journey saves the same lines until the projection has caught up.
        withLines = await EventuallyAsync<JsonElement>(async () =>
        {
            var current = await editor.GetAsync<JsonElement>($"/api/v1/admin/recipes/{recipeId}");
            var thighs = current.GetProperty("ingredientGroups")[0].GetProperty("lines")[0].GetProperty("parse");
            if (thighs.GetProperty("status").GetString() == "parsed")
            {
                return current;
            }

            using var again = await editor.SendAsync(
                HttpMethod.Put,
                $"/api/v1/admin/recipes/{recipeId}",
                new
                {
                    title = current.GetProperty("title").GetString(),
                    summary = current.GetProperty("summary").GetString(),
                    heroPictureAssetId = assetId,
                    ingredientGroups = current.GetProperty("ingredientGroups").EnumerateArray().Select(group => new
                    {
                        id = group.GetProperty("id").GetGuid(),
                        name = group.GetProperty("name").GetString(),
                        lines = group.GetProperty("lines").EnumerateArray()
                            .Select(line => new { id = line.GetProperty("id").GetGuid(), text = line.GetProperty("text").GetString() })
                            .ToArray(),
                    }).ToArray(),
                    version = current.GetProperty("version").GetInt32(),
                });
            Assert.Equal(HttpStatusCode.OK, again.StatusCode);
            return null;
        });

        var parsedLines = withLines.GetProperty("ingredientGroups").EnumerateArray()
            .SelectMany(group => group.GetProperty("lines").EnumerateArray())
            .ToDictionary(line => line.GetProperty("text").GetString()!, line => line.GetProperty("parse"));

        var thighParse = parsedLines["6 chicken thighs"];
        Assert.Equal("chicken-thigh", thighParse.GetProperty("structure").GetProperty("ingredient").GetProperty("key").GetString());
        Assert.Equal("6", thighParse.GetProperty("structure").GetProperty("quantity").GetProperty("display").GetString());
        Assert.Equal("lemon", parsedLines["1 lemon"].GetProperty("structure").GetProperty("ingredient").GetProperty("key").GetString());

        // "Peppers" is no ingredient the starter catalogue has: it waits for a person, in the queue.
        var peppers = parsedLines["2 peppers"];
        Assert.Equal("needs-review", peppers.GetProperty("status").GetString());
        var peppersId = withLines.GetProperty("ingredientGroups")[0].GetProperty("lines")[1].GetProperty("id").GetGuid();

        var queue = await editor.GetAsync<JsonElement>("/api/v1/admin/recipes/ingredient-lines/needs-review?limit=200");
        Assert.Contains(queue.GetProperty("items").EnumerateArray(), item => item.GetProperty("lineId").GetGuid() == peppersId);

        // A visitor sees the trusted lines' structure and the waiting line's text alone.
        var parsedPage = await visitor.GetAsync<JsonElement>("/api/v1/recipes/sheet-pan-chicken-traybake");
        var pageLines = parsedPage.GetProperty("ingredientGroups")[0].GetProperty("lines");
        Assert.Equal("chicken-thigh", pageLines[0].GetProperty("structure").GetProperty("ingredient").GetProperty("key").GetString());
        Assert.Equal(JsonValueKind.Null, pageLines[1].GetProperty("structure").ValueKind);

        // An editor confirms it as bell peppers, and it leaves the queue: a person's reading, on real SQL Server.
        using var confirmed = await editor.SendAsync(
            HttpMethod.Put,
            $"/api/v1/admin/recipes/{recipeId}/ingredient-lines/{peppersId}/parse",
            new
            {
                version = withLines.GetProperty("version").GetInt32(),
                quantity = new { kind = "amount", value = new { numerator = 2, denominator = 1 } },
                ingredient = "bell-pepper",
                item = "peppers",
            });
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        withLines = await confirmed.Content.ReadFromJsonAsync<JsonElement>(Journeys.Json, Cancel);
        Assert.Equal(
            "confirmed",
            withLines.GetProperty("ingredientGroups")[0].GetProperty("lines")[1].GetProperty("parse").GetProperty("status").GetString());

        // ---- Diet and allergen tags, from Catalog's starter review (RP.1.9, RC-07) ------------------------------
        // Chicken is not vegetarian by the review, and the answer reaches Recipes with the ingredient's facts — by
        // Catalog.IngredientChanged or the backfill — so the journey waits for it rather than assuming it.
        var vegetarian = await EventuallyAsync<JsonElement>(async () =>
        {
            var current = await editor.GetAsync<JsonElement>($"/api/v1/admin/recipes/{recipeId}");
            var tag = current.GetProperty("tags").GetProperty("diets").EnumerateArray()
                .Single(each => each.GetProperty("key").GetString() == "vegetarian");
            return tag.GetProperty("state").GetString() == "not-suitable" ? tag : null;
        });

        Assert.Equal("computed", vegetarian.GetProperty("basis").GetString());
        Assert.Contains(
            vegetarian.GetProperty("lineIds").EnumerateArray().Select(id => id.GetGuid()),
            id => id == withLines.GetProperty("ingredientGroups")[0].GetProperty("lines")[0].GetProperty("id").GetGuid());

        // Low-carb waits for nutrition, whatever the ingredients.
        Assert.Equal(
            "not-confirmed",
            (await visitor.GetAsync<JsonElement>("/api/v1/recipes/sheet-pan-chicken-traybake")).GetProperty("tags").GetProperty("diets")
                .EnumerateArray().Single(each => each.GetProperty("key").GetString() == "low-carb").GetProperty("state").GetString());

        // ---- The method, with a timer, a photograph and the lines each step uses (RC-04) ---------------------
        var lineIds = groups.SelectMany(group => group.GetProperty("lines").EnumerateArray())
            .Select(line => line.GetProperty("id").GetGuid())
            .ToList();

        using var withMethod = await editor.SendAsync(
            HttpMethod.Put,
            $"/api/v1/admin/recipes/{recipeId}",
            new
            {
                title = "Sheet-Pan Chicken Traybake",
                summary = "One tray, one hour, no washing up.",
                heroPictureAssetId = assetId,
                stepGroups = new object[]
                {
                    new
                    {
                        id = stepGroupId,
                        name = "Roast",
                        steps = new object[]
                        {
                            new
                            {
                                text = "Toss the chicken and peppers in the tray.",
                                ingredientLineIds = new[] { lineIds[0], lineIds[1] },
                                pictureAssetId = assetId,
                            },
                            new { text = "Roast for forty minutes.", timerSeconds = 2400 },
                        },
                    },
                    new
                    {
                        name = "Dress",
                        steps = new object[]
                        {
                            new { text = "Squeeze the lemon over it.", ingredientLineIds = new[] { lineIds[2] } },
                        },
                    },
                },
                version = withLines.GetProperty("version").GetInt32(),
            });

        Assert.Equal(HttpStatusCode.OK, withMethod.StatusCode);
        var methodSaved = await withMethod.Content.ReadFromJsonAsync<JsonElement>(Journeys.Json, Cancel);
        Assert.Empty(methodSaved.GetProperty("warnings").EnumerateArray());

        var withSteps = await visitor.GetAsync<JsonElement>("/api/v1/recipes/sheet-pan-chicken-traybake");
        var steps = withSteps.GetProperty("stepGroups").EnumerateArray()
            .SelectMany(group => group.GetProperty("steps").EnumerateArray())
            .ToList();

        // Numbered 1 to n across the heading, by the server, so a phone and an app mean the same step (PC-117).
        Assert.Equal([1, 2, 3], [.. steps.Select(step => step.GetProperty("number").GetInt32())]);
        Assert.Equal(2400, steps[1].GetProperty("timerSeconds").GetInt32());
        Assert.Equal([lineIds[0], lineIds[1]],
            [.. steps[0].GetProperty("ingredientLineIds").EnumerateArray().Select(id => id.GetGuid())]);

        // A step's photograph is the same projection the hero is drawn from, renditions and all.
        Assert.Equal(assetId, steps[0].GetProperty("picture").GetProperty("assetId").GetGuid());

        // ---- Removing a line drops the reference to it, and says so ------------------------------------------
        //
        // RP.1.4's restriction over the real stack: the lemon goes, the step that used it is not mentioned, and
        // the reference goes with the line rather than being left to point at nothing (PC-118).
        using var withoutLemon = await editor.SendAsync(
            HttpMethod.Put,
            $"/api/v1/admin/recipes/{recipeId}",
            new
            {
                title = "Sheet-Pan Chicken Traybake",
                summary = "One tray, one hour, no washing up.",
                heroPictureAssetId = assetId,
                ingredientGroups = new object[]
                {
                    new
                    {
                        id = ingredientGroupId,
                        name = "For the traybake",
                        lines = new object[] { new { id = lineIds[0], text = "6 chicken thighs" } },
                    },
                },
                version = methodSaved.GetProperty("version").GetInt32(),
            });

        Assert.Equal(HttpStatusCode.OK, withoutLemon.StatusCode);
        var dropped = await withoutLemon.Content.ReadFromJsonAsync<JsonElement>(Journeys.Json, Cancel);

        var warning = Assert.Single(dropped.GetProperty("warnings").EnumerateArray().ToList());
        Assert.Equal("ingredientGroups", warning.GetProperty("path").GetString());

        var afterDrop = await visitor.GetAsync<JsonElement>("/api/v1/recipes/sheet-pan-chicken-traybake");

        var referenced = afterDrop.GetProperty("stepGroups").EnumerateArray()
            .SelectMany(group => group.GetProperty("steps").EnumerateArray())
            .SelectMany(step => step.GetProperty("ingredientLineIds").EnumerateArray())
            .Select(id => id.GetGuid())
            .ToList();

        Assert.DoesNotContain(lineIds[2], referenced);
        Assert.Contains(lineIds[0], referenced);

        // ---- Deleting a step group takes its referenced step with it -----------------------------------------
        //
        // The one thing the unit suite cannot prove. RecipeStepIngredientLines' foreign key to the step is
        // NO ACTION in the database, because the cascade the restriction needs is the line's and two cascading
        // paths into one table is what SQL Server refuses (PC-118). So nothing but the application's own removal
        // stops this request being a 547, and only a real SQL Server says which.
        using var fewerGroups = await editor.SendAsync(
            HttpMethod.Put,
            $"/api/v1/admin/recipes/{recipeId}",
            new
            {
                title = "Sheet-Pan Chicken Traybake",
                summary = "One tray, one hour, no washing up.",
                heroPictureAssetId = assetId,
                stepGroups = new object[]
                {
                    new { id = stepGroupId, name = "Roast", steps = Array.Empty<object>() },
                },
                version = dropped.GetProperty("version").GetInt32(),
            });

        Assert.Equal(HttpStatusCode.OK, fewerGroups.StatusCode);

        var swept = await visitor.GetAsync<JsonElement>("/api/v1/recipes/sheet-pan-chicken-traybake");
        var leftGroup = Assert.Single(swept.GetProperty("stepGroups").EnumerateArray().ToList());

        // The second group went with its step, and the first group's steps went because it named none: the whole
        // method is gone and the one ingredient line that is left is untouched.
        Assert.Empty(leftGroup.GetProperty("steps").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, leftGroup.GetProperty("heading").ValueKind);
        Assert.Single(swept.GetProperty("ingredientGroups").EnumerateArray()
            .SelectMany(group => group.GetProperty("lines").EnumerateArray()));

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
