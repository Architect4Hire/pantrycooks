using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Domain.Managers.MealPlans;
using PantryCooks.Household.Domain.Managers.ShoppingLists;
using PantryCooks.Household.Domain.Managers.Stores;
using PantryCooks.Household.Tests.Support;

namespace PantryCooks.Household.Tests.Api;

/// <summary>Households over HTTP (AC-02, RP.5.1): nothing for a visitor, and a 404 for a household that is not yours.</summary>
public sealed class HouseholdApiTests(HouseholdApiFactory api) : IClassFixture<HouseholdApiFactory>
{
    private const string Households = "/api/v1/households";

    private const string Invitations = "/api/v1/me/household-invitations";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<HouseholdServiceModel> MadeAsync(HttpClient client)
    {
        using var created = await client.PostAsJsonAsync(Households, new { name = "The Felkins", yourName = "Robert" }, Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var made = (await created.Content.ReadFromJsonAsync<HouseholdServiceModel>(Json, Cancel))!;
        Assert.EndsWith($"{Households}/{made.Slug}", created.Headers.Location!.ToString(), StringComparison.Ordinal);
        return made;
    }

    private static async Task<(string Code, string Retry)> ProblemAsync(HttpResponseMessage response)
    {
        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement;
        return (problem.GetProperty("code").GetString()!, problem.GetProperty("retry").GetString()!);
    }

    [Fact]
    public async Task Two_people_share_a_household_from_the_invitation_to_the_goodbye()
    {
        using var robert = api.AsUser();
        using var sam = api.AsUser();
        var made = await MadeAsync(robert);
        var home = $"{Households}/{made.Slug}";

        // No mail server is configured here, so the owner is given the link to pass on.
        using var invited = await robert.PostAsJsonAsync($"{home}/invitations", new { email = "sam@example.com" }, Cancel);
        Assert.Equal(HttpStatusCode.Created, invited.StatusCode);
        var invitation = (await invited.Content.ReadFromJsonAsync<InvitationMadeServiceModel>(Json, Cancel))!;
        Assert.False(invitation.Emailed);
        var token = HouseholdHost.TokenOf(invitation.Link!);

        using var preview = await sam.PostAsJsonAsync($"{Invitations}/preview", new { token }, Cancel);
        Assert.Equal("The Felkins", (await preview.Content.ReadFromJsonAsync<InvitationPreviewServiceModel>(Json, Cancel))!.HouseholdName);

        using var accepted = await sam.PostAsJsonAsync($"{Invitations}/accept", new { token, yourName = "Sam" }, Cancel);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var shared = (await accepted.Content.ReadFromJsonAsync<HouseholdServiceModel>(Json, Cancel))!;
        var robertHere = shared.Members.Single(member => !member.IsYou);

        // A member asks what only an owner may: 403, because they already know the household.
        using var refused = await sam.DeleteAsync($"{home}/members/{robertHere.Id}", Cancel);
        Assert.Equal((HttpStatusCode.Forbidden, HouseholdErrorCodes.OwnerOnly), (refused.StatusCode, (await ProblemAsync(refused)).Code));

        using var stuck = await robert.PostAsync($"{home}/leave", null, Cancel);
        Assert.Equal(HttpStatusCode.Conflict, stuck.StatusCode);
        Assert.Equal((HouseholdErrorCodes.OwnerMustHandOver, "none"), await ProblemAsync(stuck));

        using var left = await sam.PostAsync($"{home}/leave", null, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await sam.GetAsync(home, Cancel)).StatusCode);
    }

    [Fact]
    public async Task Somebody_elses_household_is_a_404_whatever_is_sent_to_it()
    {
        using var robert = api.AsUser();
        using var stranger = api.AsUser();
        var home = $"{Households}/{(await MadeAsync(robert)).Slug}";

        using var theirs = await stranger.GetAsync(home, Cancel);
        using var nobodys = await stranger.GetAsync($"{Households}/bcdfghjkmnpq", Cancel);

        Assert.Equal(HttpStatusCode.NotFound, theirs.StatusCode);
        Assert.Equal(await ProblemAsync(nobodys), await ProblemAsync(theirs));

        // Before its body is read: a malformed one would otherwise be a 400 that says the household is there.
        using var malformed = await stranger.PutAsync(home, new StringContent("{", null, "application/json"), Cancel);
        Assert.Equal(HttpStatusCode.NotFound, malformed.StatusCode);
    }

    [Fact]
    public async Task No_answer_names_an_account_and_none_accepts_one()
    {
        var accountId = Guid.NewGuid();
        using var robert = api.AsUser(accountId);
        var made = await MadeAsync(robert);

        // Sent by a caller who would like to be somebody else, and ignored.
        var body = new { name = "Mine", yourName = "Robert", accountId = Guid.NewGuid(), householdId = Guid.NewGuid() };
        using var created = await robert.PostAsJsonAsync(Households, body, Cancel);

        foreach (var answer in new[]
        {
            await created.Content.ReadAsStringAsync(Cancel),
            await robert.GetStringAsync(Households, Cancel),
            await robert.GetStringAsync($"{Households}/{made.Slug}", Cancel),
        })
        {
            Assert.DoesNotContain(accountId.ToString(), answer, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("accountId", answer, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("householdId", answer, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task A_visitor_and_a_service_are_refused()
    {
        using var visitor = api.Anonymous();
        using var service = api.AsService("recipes");

        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(Households, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.PostAsJsonAsync($"{Invitations}/preview", new { token = "x" }, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await service.GetAsync(Households, Cancel)).StatusCode);
    }

    [Fact]
    public async Task A_dead_invitation_says_so_and_names_nothing()
    {
        using var sam = api.AsUser();
        using var dead = await sam.PostAsJsonAsync($"{Invitations}/preview", new { token = "nonsense" }, Cancel);

        Assert.Equal(HttpStatusCode.NotFound, dead.StatusCode);
        Assert.Equal((HouseholdErrorCodes.InvitationNotFound, "none"), await ProblemAsync(dead));
    }
}

/// <summary>
/// A household's meal plan over HTTP (MP-01, RP.5.8; MP-13, RP.5.9; MP-02, RP.5.10): the routes, the idempotency
/// header, and the week's list built from the plan.
/// </summary>
public sealed class MealPlanApiTests(HouseholdApiFactory api) : IClassFixture<HouseholdApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_weeks_plan_builds_a_list_once_however_often_the_same_press_arrives()
    {
        using var robert = api.AsUser();
        using var stranger = api.AsUser();
        using var made = await robert.PostAsJsonAsync(
            "/api/v1/households", new { name = "Plan Street", yourName = "Robert" }, Cancel);
        var slug = (await made.Content.ReadFromJsonAsync<HouseholdServiceModel>(Json, Cancel))!.Slug;
        var listId = (await robert.GetFromJsonAsync<ShoppingListsServiceModel>(
            $"/api/v1/households/{slug}/shopping-lists", Json, Cancel))!.Lists[0].Id;

        // The Monday of the week the test is in, which is the page's to choose.
        var monday = MealPlanWeek.StartOf(DateOnly.FromDateTime(DateTime.UtcNow)).ToString(MealPlanWeek.Format);
        var plans = $"/api/v1/households/{slug}/meal-plans/{monday}";
        var recipe = api.Recipes.Publish(
            "Traybake", FakeRecipes.Line("480 ml stock", "480 ml", "Stock", unit: "ml"), FakeRecipes.Line("2 onions", "2", "Onion"));

        using var planned = await robert.PostAsJsonAsync(
            $"{plans}/recipes",
            new { date = monday, meal = "dinner", recipeId = recipe.RecipeId, servings = (int?)null, units = (string?)null },
            Cancel);
        Assert.Equal(HttpStatusCode.Created, planned.StatusCode);

        HttpRequestMessage Press() => new(HttpMethod.Post, $"{plans}/shopping-list")
        {
            Content = JsonContent.Create(new { listId }),
            Headers = { { "Idempotency-Key", "build-1" } },
        };

        using var first = await robert.SendAsync(Press(), Cancel);
        using var again = await robert.SendAsync(Press(), Cancel);

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (first.StatusCode, again.StatusCode));
        Assert.True(again.Headers.Contains("Idempotent-Replayed"));
        var built = (await first.Content.ReadFromJsonAsync<BuiltFromPlanServiceModel>(Json, Cancel))!;
        Assert.Equal((2, 0, 1), (built.Added, built.AlreadyThere, built.Recipes));

        // A fresh press adds nothing, because the list already holds what that planned meal asks for.
        using var third = await robert.PostAsJsonAsync($"{plans}/shopping-list", new { listId }, Cancel);
        Assert.Equal(0, (await third.Content.ReadFromJsonAsync<BuiltFromPlanServiceModel>(Json, Cancel))!.Added);
        Assert.Equal(2, (await robert.GetFromJsonAsync<ShoppingListServiceModel>(
            $"/api/v1/households/{slug}/shopping-lists/{listId}", Json, Cancel))!.ToBuy);

        // A list of no household the caller is in: the same answer as a household that is not there.
        using var refused = await robert.PostAsJsonAsync($"{plans}/shopping-list", new { listId = Guid.CreateVersion7() }, Cancel);
        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);

        // And a stranger is told of no plan at all, on either of its writing routes.
        foreach (var response in new[]
        {
            await stranger.GetAsync(plans, Cancel),
            await stranger.PostAsJsonAsync($"{plans}/shopping-list", new { listId }, Cancel),
            await stranger.PutAsJsonAsync($"{plans}/markers", new { date = monday, meal = "dinner", marker = "skipped" }, Cancel),
        })
        {
            using (response)
            {
                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            }
        }
    }
}

/// <summary>A household's shopping list over HTTP (SL-01, RP.5.2): the routes, the idempotency header, the problems.</summary>
public sealed class ShoppingListApiTests(HouseholdApiFactory api) : IClassFixture<HouseholdApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_recipe_goes_on_once_however_often_the_same_press_arrives_and_a_stranger_finds_nothing()
    {
        using var robert = api.AsUser();
        using var stranger = api.AsUser();
        using var made = await robert.PostAsJsonAsync("/api/v1/households", new { name = "List Street", yourName = "Robert" }, Cancel);
        var slug = (await made.Content.ReadFromJsonAsync<HouseholdServiceModel>(Json, Cancel))!.Slug;
        var lists = $"/api/v1/households/{slug}/shopping-lists";
        var listId = (await robert.GetFromJsonAsync<ShoppingListsServiceModel>(lists, Json, Cancel))!.Lists[0].Id;
        var recipe = api.Recipes.Publish("Pancakes", FakeRecipes.Line("2 cups milk", "2 cups", "Milk"), FakeRecipes.Line("2 eggs", "2", "Egg"));
        var body = new { recipeId = recipe.RecipeId, servings = (int?)null, units = (string?)null, lineIds = new[] { recipe.Lines[0].LineId } };

        HttpRequestMessage Press() => new(HttpMethod.Post, $"{lists}/{listId}/recipes")
        {
            Content = JsonContent.Create(body),
            Headers = { { "Idempotency-Key", "press-1" } },
        };

        using var first = await robert.SendAsync(Press(), Cancel);
        using var again = await robert.SendAsync(Press(), Cancel);

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (first.StatusCode, again.StatusCode));
        Assert.True(again.Headers.Contains("Idempotent-Replayed"));
        Assert.Equal(1, (await robert.GetFromJsonAsync<ShoppingListServiceModel>($"{lists}/{listId}", Json, Cancel))!.ToBuy);

        // A stranger is told of no household on any of the seven routes.
        var line = (await robert.GetFromJsonAsync<ShoppingListServiceModel>($"{lists}/{listId}", Json, Cancel))!.Lines[0].Id;
        foreach (var response in new[]
        {
            await stranger.GetAsync(lists, Cancel),
            await stranger.GetAsync($"{lists}/{listId}", Cancel),
            await stranger.PostAsJsonAsync($"{lists}/{listId}/recipes", body, Cancel),
            await stranger.PutAsJsonAsync($"{lists}/{listId}/lines/{line}", new { @checked = true }, Cancel),
            await stranger.DeleteAsync($"{lists}/{listId}/lines/{line}", Cancel),
            await stranger.PostAsJsonAsync($"{lists}/{listId}/lines/check", new { lineIds = new[] { line }, @checked = true }, Cancel),
            await stranger.PostAsJsonAsync($"{lists}/{listId}/lines/remove", new { lineIds = new[] { line } }, Cancel),
        })
        {
            using (response)
            {
                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
                Assert.Equal(HouseholdErrorCodes.NotFound, JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement.GetProperty("code").GetString());
            }
        }
    }

    [Fact]
    public async Task A_recipe_that_changed_says_to_read_it_again_and_recipes_being_down_is_a_503()
    {
        using var robert = api.AsUser();
        using var made = await robert.PostAsJsonAsync("/api/v1/households", new { name = "Changed Street", yourName = "Robert" }, Cancel);
        var slug = (await made.Content.ReadFromJsonAsync<HouseholdServiceModel>(Json, Cancel))!.Slug;
        var lists = $"/api/v1/households/{slug}/shopping-lists";
        var listId = (await robert.GetFromJsonAsync<ShoppingListsServiceModel>(lists, Json, Cancel))!.Lists[0].Id;
        var recipe = api.Recipes.Publish("Soup", FakeRecipes.Line("1 onion", "1", "Onion"));

        using var changed = await robert.PostAsJsonAsync(
            $"{lists}/{listId}/recipes", new { recipeId = recipe.RecipeId, lineIds = new[] { Guid.NewGuid() } }, Cancel);
        var problem = JsonDocument.Parse(await changed.Content.ReadAsStringAsync(Cancel)).RootElement;
        Assert.Equal((HttpStatusCode.Conflict, ShoppingListErrorCodes.RecipeChanged, "reread"),
            (changed.StatusCode, problem.GetProperty("code").GetString(), problem.GetProperty("retry").GetString()));

        using var nothing = await robert.PostAsJsonAsync($"{lists}/{listId}/recipes", new { recipeId = recipe.RecipeId }, Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, nothing.StatusCode);

        api.Recipes.Next = Domain.Gateways.Recipes.RecipeReadStatus.Unavailable;
        try
        {
            using var down = await robert.PostAsJsonAsync(
                $"{lists}/{listId}/recipes", new { recipeId = recipe.RecipeId, lineIds = new[] { recipe.Lines[0].LineId } }, Cancel);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, down.StatusCode);
        }
        finally
        {
            api.Recipes.Next = null;
        }
    }

    [Fact]
    public async Task The_list_reads_one_thing_per_ingredient_and_one_press_ticks_or_takes_off_all_of_it()
    {
        using var robert = api.AsUser();
        using var made = await robert.PostAsJsonAsync("/api/v1/households", new { name = "Merge Street", yourName = "Robert" }, Cancel);
        var slug = (await made.Content.ReadFromJsonAsync<HouseholdServiceModel>(Json, Cancel))!.Slug;
        var lists = $"/api/v1/households/{slug}/shopping-lists";
        var listId = (await robert.GetFromJsonAsync<ShoppingListsServiceModel>(lists, Json, Cancel))!.Lists[0].Id;
        var pancakes = api.Recipes.Publish("Pancakes", FakeRecipes.Line("2 cups milk", "2 cups", "Milk", unit: "cup"));
        var crepes = api.Recipes.Publish("Crepes", FakeRecipes.Line("250 ml milk", "250 ml", "Milk", unit: "ml"));
        foreach (var recipe in new[] { pancakes, crepes })
        {
            using var added = await robert.PostAsJsonAsync(
                $"{lists}/{listId}/recipes", new { recipeId = recipe.RecipeId, lineIds = new[] { recipe.Lines[0].LineId } }, Cancel);
            Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        }

        // On the wire: the items, each entry's total and the lines it was made of, which are what a press sends back.
        var read = JsonDocument.Parse(await robert.GetStringAsync($"{lists}/{listId}", Cancel)).RootElement;
        var entry = read.GetProperty("items").EnumerateArray().Single().GetProperty("entries").EnumerateArray().Single();
        Assert.Equal(("3 cups", false, 1), (entry.GetProperty("amount").GetString(), entry.GetProperty("about").GetBoolean(), read.GetProperty("toBuy").GetInt32()));
        var lineIds = entry.GetProperty("from").EnumerateArray().Select(source => source.GetProperty("lineId").GetGuid()).ToArray();
        Assert.Equal(2, lineIds.Length);

        // The drawer's summary counts what the list shows: one thing, not two lines (PC-428).
        Assert.Equal(1, (await robert.GetFromJsonAsync<ShoppingListsServiceModel>(lists, Json, Cancel))!.Lists[0].ToBuy);

        using var ticked = await robert.PostAsJsonAsync($"{lists}/{listId}/lines/check", new { lineIds, @checked = true }, Cancel);
        var afterTick = (await ticked.Content.ReadFromJsonAsync<ShoppingListServiceModel>(Json, Cancel))!;
        Assert.Equal((HttpStatusCode.OK, 0, 1), (ticked.StatusCode, afterTick.ToBuy, afterTick.Ticked));

        using var empty = await robert.PostAsJsonAsync($"{lists}/{listId}/lines/check", new { lineIds = Array.Empty<Guid>(), @checked = true }, Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);

        using var removed = await robert.PostAsJsonAsync($"{lists}/{listId}/lines/remove", new { lineIds }, Cancel);
        Assert.Equal((HttpStatusCode.OK, 0), (removed.StatusCode, (await removed.Content.ReadFromJsonAsync<ShoppingListServiceModel>(Json, Cancel))!.Items.Count));
    }
}

/// <summary>A household's stores over HTTP (SL-04, RP.5.4): made, reordered against a version, chosen for a list.</summary>
public sealed class StoreApiTests(HouseholdApiFactory api) : IClassFixture<HouseholdApiFactory>
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task A_store_is_made_reordered_and_chosen_and_a_stranger_finds_nothing()
    {
        // Catalog's aisles, read as the service reads them when it starts, so an order can be checked.
        using (var scope = api.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ICatalogCopyFacade>().BackfillAsync(Cancel);
        }

        using var robert = api.AsUser();
        using var stranger = api.AsUser();
        using var made = await robert.PostAsJsonAsync("/api/v1/households", new { name = "Store Street", yourName = "Robert" }, Cancel);
        var slug = (await made.Content.ReadFromJsonAsync<HouseholdServiceModel>(Json, Cancel))!.Slug;
        var stores = $"/api/v1/households/{slug}/stores";
        var lists = $"/api/v1/households/{slug}/shopping-lists";
        var listId = (await robert.GetFromJsonAsync<ShoppingListsServiceModel>(lists, Json, Cancel))!.Lists[0].Id;

        using var created = await robert.PostAsJsonAsync(stores, new { name = "Corner shop" }, Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var store = (await created.Content.ReadFromJsonAsync<StoreServiceModel>(Json, Cancel))!;

        using var taken = await robert.PostAsJsonAsync(stores, new { name = "corner SHOP" }, Cancel);
        var problem = JsonDocument.Parse(await taken.Content.ReadAsStringAsync(Cancel)).RootElement;
        Assert.Equal((HttpStatusCode.Conflict, StoreErrorCodes.NameTaken, "none"),
            (taken.StatusCode, problem.GetProperty("code").GetString(), problem.GetProperty("retry").GetString()));

        using var saved = await robert.PutAsJsonAsync($"{stores}/{store.Id}", new { name = "Corner shop", aisles = new[] { "other" }, version = store.Version }, Cancel);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using var stale = await robert.PutAsJsonAsync($"{stores}/{store.Id}", new { name = "Corner shop", aisles = Array.Empty<string>(), version = store.Version }, Cancel);
        var staleProblem = JsonDocument.Parse(await stale.Content.ReadAsStringAsync(Cancel)).RootElement;
        Assert.Equal((HttpStatusCode.Conflict, StoreErrorCodes.Changed, "reread"),
            (stale.StatusCode, staleProblem.GetProperty("code").GetString(), staleProblem.GetProperty("retry").GetString()));

        using var chosen = await robert.PutAsJsonAsync($"{lists}/{listId}/store", new { storeId = store.Id }, Cancel);
        var read = JsonDocument.Parse(await chosen.Content.ReadAsStringAsync(Cancel)).RootElement;
        Assert.Equal((HttpStatusCode.OK, "Corner shop"), (chosen.StatusCode, read.GetProperty("store").GetProperty("name").GetString()));

        // A stranger is told of no household on any of the five routes.
        foreach (var response in new[]
        {
            await stranger.GetAsync(stores, Cancel),
            await stranger.PostAsJsonAsync(stores, new { name = "Mine" }, Cancel),
            await stranger.PutAsJsonAsync($"{stores}/{store.Id}", new { name = "Mine", aisles = Array.Empty<string>(), version = 2 }, Cancel),
            await stranger.DeleteAsync($"{stores}/{store.Id}", Cancel),
            await stranger.PutAsJsonAsync($"{lists}/{listId}/store", new { storeId = (Guid?)null }, Cancel),
        })
        {
            using (response)
            {
                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
                Assert.Equal(HouseholdErrorCodes.NotFound, JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement.GetProperty("code").GetString());
            }
        }

        using var deleted = await robert.DeleteAsync($"{stores}/{store.Id}", Cancel);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Null((await robert.GetFromJsonAsync<ShoppingListServiceModel>($"{lists}/{listId}", Json, Cancel))!.Store);
    }
}

/// <summary>Named lists over HTTP (SL-05, RP.5.5): made, renamed and deleted, the last one staying.</summary>
public sealed class NamedListApiTests(HouseholdApiFactory api) : IClassFixture<HouseholdApiFactory>
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task A_list_is_made_renamed_and_deleted_the_last_one_stays_and_a_stranger_finds_nothing()
    {
        using var robert = api.AsUser();
        using var stranger = api.AsUser();
        using var made = await robert.PostAsJsonAsync("/api/v1/households", new { name = "List Lane", yourName = "Robert" }, Cancel);
        var slug = (await made.Content.ReadFromJsonAsync<HouseholdServiceModel>(Json, Cancel))!.Slug;
        var lists = $"/api/v1/households/{slug}/shopping-lists";
        var first = (await robert.GetFromJsonAsync<ShoppingListsServiceModel>(lists, Json, Cancel))!.Lists[0];

        using var created = await robert.PostAsJsonAsync(lists, new { name = "Costco" }, Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var costco = (await created.Content.ReadFromJsonAsync<ShoppingListSummaryServiceModel>(Json, Cancel))!;

        using var taken = await robert.PostAsJsonAsync(lists, new { name = "costco" }, Cancel);
        var problem = JsonDocument.Parse(await taken.Content.ReadAsStringAsync(Cancel)).RootElement;
        Assert.Equal((HttpStatusCode.Conflict, ShoppingListErrorCodes.NameTaken, "none"),
            (taken.StatusCode, problem.GetProperty("code").GetString(), problem.GetProperty("retry").GetString()));

        using var renamed = await robert.PutAsJsonAsync($"{lists}/{costco.Id}", new { name = "Costco run" }, Cancel);
        Assert.Equal("Costco run", (await renamed.Content.ReadFromJsonAsync<ShoppingListSummaryServiceModel>(Json, Cancel))!.Name);

        // A stranger is told of no household on any of the three routes.
        foreach (var response in new[]
        {
            await stranger.PostAsJsonAsync(lists, new { name = "Mine" }, Cancel),
            await stranger.PutAsJsonAsync($"{lists}/{costco.Id}", new { name = "Mine" }, Cancel),
            await stranger.DeleteAsync($"{lists}/{costco.Id}", Cancel),
        })
        {
            using (response)
            {
                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            }
        }

        using var deleted = await robert.DeleteAsync($"{lists}/{costco.Id}", Cancel);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using var last = await robert.DeleteAsync($"{lists}/{first.Id}", Cancel);
        var lastProblem = JsonDocument.Parse(await last.Content.ReadAsStringAsync(Cancel)).RootElement;
        Assert.Equal((HttpStatusCode.UnprocessableEntity, ShoppingListErrorCodes.Last),
            (last.StatusCode, lastProblem.GetProperty("code").GetString()));
    }
}

/// <summary>Something typed onto a list (SL-07, RP.5.6), over HTTP.</summary>
public sealed class TypedItemApiTests(HouseholdApiFactory api) : IClassFixture<HouseholdApiFactory>
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Typed_words_are_added_once_per_key_an_unknown_ingredient_is_refused_and_a_stranger_finds_nothing()
    {
        using var robert = api.AsUser();
        using var stranger = api.AsUser();
        using var made = await robert.PostAsJsonAsync("/api/v1/households", new { name = "Typing Lane", yourName = "Robert" }, Cancel);
        var slug = (await made.Content.ReadFromJsonAsync<HouseholdServiceModel>(Json, Cancel))!.Slug;
        var lists = $"/api/v1/households/{slug}/shopping-lists";
        var list = (await robert.GetFromJsonAsync<ShoppingListsServiceModel>(lists, Json, Cancel))!.Lists[0];
        var lines = $"{lists}/{list.Id}/lines";

        using var request = new HttpRequestMessage(HttpMethod.Post, lines) { Content = JsonContent.Create(new { text = "Paper towels" }) };
        request.Headers.Add("Idempotency-Key", "typed-paper-towels");
        using var added = await robert.SendAsync(request, Cancel);
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        var read = (await added.Content.ReadFromJsonAsync<AddedToListServiceModel>(Json, Cancel))!;
        Assert.Equal((1, "Paper towels", "other"), (read.Added, Assert.Single(read.List.Items).Name, read.List.Items[0].Aisle));

        using var again = new HttpRequestMessage(HttpMethod.Post, lines) { Content = JsonContent.Create(new { text = "Paper towels" }) };
        again.Headers.Add("Idempotency-Key", "typed-paper-towels");
        using var replayed = await robert.SendAsync(again, Cancel);
        Assert.Equal(HttpStatusCode.Created, replayed.StatusCode);
        Assert.Single((await robert.GetFromJsonAsync<ShoppingListServiceModel>($"{lists}/{list.Id}", Json, Cancel))!.Lines);

        using var unknown = await robert.PostAsJsonAsync(lines, new { text = "lovage", ingredientKey = "no-such-ingredient" }, Cancel);
        var problem = JsonDocument.Parse(await unknown.Content.ReadAsStringAsync(Cancel)).RootElement;
        Assert.Equal((HttpStatusCode.UnprocessableEntity, ShoppingListErrorCodes.IngredientUnknown),
            (unknown.StatusCode, problem.GetProperty("code").GetString()));

        using var empty = await robert.PostAsJsonAsync(lines, new { text = " " }, Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);

        using var theirs = await stranger.PostAsJsonAsync(lines, new { text = "Dish soap" }, Cancel);
        Assert.Equal(HttpStatusCode.NotFound, theirs.StatusCode);
    }
}

/// <summary>The served OpenAPI document is the reviewed one (<c>.claude/rules/api-contract.md</c>, "Compatibility").</summary>
public sealed class OpenApiContractTests(HouseholdApiFactory api) : IClassFixture<HouseholdApiFactory>
{
    [Fact]
    public async Task The_served_document_matches_the_reviewed_snapshot()
    {
        using var client = api.Anonymous();
        var document = await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Empty(OpenApiContract.Differences(document));
    }
}
