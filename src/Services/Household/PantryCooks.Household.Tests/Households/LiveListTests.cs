using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Domain.Managers.Realtime;
using PantryCooks.Household.Domain.Managers.ShoppingLists;
using PantryCooks.Household.Tests.Support;

namespace PantryCooks.Household.Tests.Households;

/// <summary>
/// A household's lists in real time (SL-06, NF-05, RP.5.7), over the hub a browser connects to: what reaches the other
/// members' pages, how long it takes, what another household's page is told, and what two people ticking one line at
/// once leave behind.
/// </summary>
/// <remarks>
/// Each test gets its own host, rather than sharing one through <c>IClassFixture</c>: a live connection holds a request
/// open, and the test host's in-memory SQLite is a single connection, which a second host's request then finds locked.
/// A fresh host a test is the cost of exercising the real socket.
/// </remarks>
public sealed class LiveListTests : IAsyncDisposable
{
    private readonly HouseholdApiFactory api = HouseholdApiFactory.OnDisk();

    private const string Households = "/api/v1/households";

    /// <summary>The restriction: a change reaches the other devices in under two seconds.</summary>
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(2);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>A shared household with two people in it, and the list it makes the first time anybody asks.</summary>
    private async Task<(string Slug, Guid Owner, Guid Member, Guid ListId, HttpClient Theirs, HttpClient Mine)> ShareAsync(
        string name)
    {
        var owner = Guid.NewGuid();
        var member = Guid.NewGuid();
        var theirs = api.AsUser(owner);
        var mine = api.AsUser(member);

        using var created = await theirs.PostAsJsonAsync(Households, new { name, yourName = "Robert" }, Cancel);
        var made = (await created.Content.ReadFromJsonAsync<HouseholdServiceModel>(Json, Cancel))!;

        using var invited = await theirs.PostAsJsonAsync($"{Households}/{made.Slug}/invitations", new { }, Cancel);
        var invitation = (await invited.Content.ReadFromJsonAsync<InvitationMadeServiceModel>(Json, Cancel))!;
        using var accepted = await mine.PostAsJsonAsync(
            "/api/v1/me/household-invitations/accept",
            new { token = HouseholdHost.TokenOf(invitation.Link!), yourName = "Sam" },
            Cancel);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

        using var lists = await theirs.GetAsync($"{Households}/{made.Slug}/shopping-lists", Cancel);
        var all = (await lists.Content.ReadFromJsonAsync<ShoppingListsServiceModel>(Json, Cancel))!;
        return (made.Slug, owner, member, all.Lists[0].Id, theirs, mine);
    }

    private static Task<HttpResponseMessage> TypeAsync(HttpClient client, string slug, Guid listId, string text) =>
        client.PostAsJsonAsync($"{Households}/{slug}/shopping-lists/{listId}/lines", new { text }, Cancel);

    private static async Task<ShoppingListServiceModel> ReadAsync(HttpClient client, string slug, Guid listId)
    {
        using var read = await client.GetAsync($"{Households}/{slug}/shopping-lists/{listId}", Cancel);
        return (await read.Content.ReadFromJsonAsync<ShoppingListServiceModel>(Json, Cancel))!;
    }

    /// <summary>A household <paramref name="owner"/> makes and <paramref name="joiner"/> joins under <paramref name="asName"/>.</summary>
    private async Task<(string Slug, Guid ListId)> JoinedAsync(HttpClient owner, HttpClient joiner, string name, string asName)
    {
        using var created = await owner.PostAsJsonAsync(Households, new { name, yourName = "Owner" }, Cancel);
        var made = (await created.Content.ReadFromJsonAsync<HouseholdServiceModel>(Json, Cancel))!;

        using var invited = await owner.PostAsJsonAsync($"{Households}/{made.Slug}/invitations", new { }, Cancel);
        var invitation = (await invited.Content.ReadFromJsonAsync<InvitationMadeServiceModel>(Json, Cancel))!;
        using var accepted = await joiner.PostAsJsonAsync(
            "/api/v1/me/household-invitations/accept",
            new { token = HouseholdHost.TokenOf(invitation.Link!), yourName = asName },
            Cancel);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

        using var lists = await joiner.GetAsync($"{Households}/{made.Slug}/shopping-lists", Cancel);
        var all = (await lists.Content.ReadFromJsonAsync<ShoppingListsServiceModel>(Json, Cancel))!;
        return (made.Slug, all.Lists[0].Id);
    }

    [Fact]
    public async Task A_change_reaches_the_other_members_page_in_under_two_seconds_and_says_who_made_it()
    {
        var (slug, _, member, listId, theirs, mine) = await ShareAsync("The Quick Felkins");
        using var _theirs = theirs;
        using var _mine = mine;
        await using var samsPage = await LivePage.OpenAsync(api, slug, member, Cancel);

        var sentAt = Stopwatch.GetTimestamp();
        using var added = await TypeAsync(theirs, slug, listId, "paper towels");
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);

        var (notice, took) = await samsPage.NextAsync(sentAt, Budget, Cancel);

        // The notice says which list and who, and carries no part of the list itself.
        Assert.Equal((HouseholdChangeKinds.List, listId, "Robert"), (notice.Change, notice.ListId, notice.By));
        Assert.True(took < Budget, $"A change took {took.TotalMilliseconds:F0} ms to reach the other page.");
        TestContext.Current.TestOutputHelper?.WriteLine($"Reached the other page in {took.TotalMilliseconds:F0} ms.");

        // On the console as well, so a run reports the figure the budget was met by and not only that it was met.
        Console.WriteLine($"RP.5.7 latency: a change reached the other member's page in {took.TotalMilliseconds:F0} ms (budget {Budget.TotalSeconds:F0} s).");
    }

    [Fact]
    public async Task Another_household_is_told_nothing_at_all()
    {
        var mine = await ShareAsync("The Watching Felkins");
        var others = await ShareAsync("The Other Felkins");
        using var _ours = mine.Theirs;
        using var _oursToo = mine.Mine;
        using var _theirs = others.Theirs;
        using var _theirsToo = others.Mine;

        // A page open on each household, and every change made in one of them.
        await using var ourPage = await LivePage.OpenAsync(api, mine.Slug, mine.Member, Cancel);
        await using var theirPage = await LivePage.OpenAsync(api, others.Slug, others.Member, Cancel);

        var sentAt = Stopwatch.GetTimestamp();
        using var added = await TypeAsync(mine.Theirs, mine.Slug, mine.ListId, "dish soap");
        using var listMade = await mine.Theirs.PostAsJsonAsync($"{Households}/{mine.Slug}/shopping-lists", new { name = "Costco" }, Cancel);
        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (added.StatusCode, listMade.StatusCode));

        // Ours hears both; theirs hears neither, in the whole budget the first had to arrive in.
        Assert.Equal(HouseholdChangeKinds.List, (await ourPage.NextAsync(sentAt, Budget, Cancel)).Notice.Change);
        Assert.True(await theirPage.SilentAsync(Budget, Cancel), "Another household's page was told about a change.");
    }

    [Fact]
    public async Task A_page_of_somebody_who_is_not_in_the_household_is_refused_its_connection()
    {
        var (slug, _, _, _, theirs, mine) = await ShareAsync("The Closed Felkins");
        using var _theirs = theirs;
        using var _mine = mine;

        // A stranger's own account, and a household nobody has: refused alike, because a refusal says nothing either way.
        Assert.True(await LivePage.RefusedAsync(api, slug, Guid.NewGuid(), Cancel));
        Assert.True(await LivePage.RefusedAsync(api, "bcdfghjkmnpq", Guid.NewGuid(), Cancel));
    }

    [Fact]
    public async Task Two_members_ticking_one_line_at_once_leave_it_ticked_once()
    {
        var (slug, _, _, listId, theirs, mine) = await ShareAsync("The Busy Felkins");
        using var _theirs = theirs;
        using var _mine = mine;

        using var added = await TypeAsync(theirs, slug, listId, "milk");
        var list = (await added.Content.ReadFromJsonAsync<AddedToListServiceModel>(Json, Cancel))!.List;
        var lineId = list.Lines[0].Id;
        var lines = $"{Households}/{slug}/shopping-lists/{listId}/lines";

        // Two phones in one shop, both ticking the same line at the same moment. The database is what makes it one
        // tick: `CheckedAt = CheckedAt ?? now` in one arithmetic UPDATE (ShoppingListDataLayer), so the second press
        // never overwrites the first, whichever order the two land in.
        var both = await Task.WhenAll(
            theirs.PostAsJsonAsync($"{lines}/check", new { lineIds = new[] { lineId }, @checked = true }, Cancel),
            mine.PostAsJsonAsync($"{lines}/check", new { lineIds = new[] { lineId }, @checked = true }, Cancel));
        foreach (var answer in both)
        {
            Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
            answer.Dispose();
        }

        using var read = await theirs.GetAsync($"{Households}/{slug}/shopping-lists/{listId}", Cancel);
        var after = (await read.Content.ReadFromJsonAsync<ShoppingListServiceModel>(Json, Cancel))!;

        // Ticked once, counted once, and the second press changed nothing it could be told apart by.
        Assert.Equal((1, 0), (after.Ticked, after.ToBuy));
        Assert.True(after.Lines.Single().Checked);
        Assert.Single(after.Items.SelectMany(item => item.Entries));
    }

    [Fact]
    public async Task A_page_of_somebody_removed_from_the_household_stops_being_told_anything()
    {
        var (slug, _, member, listId, theirs, mine) = await ShareAsync("The Changed Felkins");
        using var _theirs = theirs;
        using var _mine = mine;
        await using var samsPage = await LivePage.OpenAsync(api, slug, member, Cancel);

        // While Sam is in it, Sam's page is told.
        var sentAt = Stopwatch.GetTimestamp();
        using var first = await TypeAsync(theirs, slug, listId, "paper towels");
        Assert.Equal(HouseholdChangeKinds.List, (await samsPage.NextAsync(sentAt, Budget, Cancel)).Notice.Change);

        using var left = await mine.PostAsync($"{Households}/{slug}/leave", null, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);

        // A notice names a member by the name they chose here, so a page that has left must stop being told — and not
        // be trusted to hang up on itself. The connection is closed by the household's own check.
        Assert.True(
            await samsPage.ClosedAsync(TimeSpan.FromSeconds(20), Cancel),
            "A page that left the household was left connected to it.");

        using var after = await TypeAsync(theirs, slug, listId, "dish soap");
        Assert.Equal(HttpStatusCode.Created, after.StatusCode);
        Assert.True(await samsPage.SilentAsync(Budget, Cancel), "A page that left the household was still told of a change.");
    }

    [Fact]
    public async Task A_name_on_a_line_is_the_one_chosen_in_that_household_and_nowhere_else()
    {
        // One account in two households, under a different name in each: a line says the name of the household it is in.
        var account = Guid.NewGuid();
        var owner = Guid.NewGuid();
        using var theirs = api.AsUser(owner);
        using var both = api.AsUser(account);

        var first = await JoinedAsync(theirs, both, "The First Felkins", "Robert");
        var second = await JoinedAsync(theirs, both, "The Second Felkins", "Bob");

        using var here = await TypeAsync(both, first.Slug, first.ListId, "paper towels");
        using var there = await TypeAsync(both, second.Slug, second.ListId, "dish soap");
        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (here.StatusCode, there.StatusCode));

        Assert.Equal("Robert", (await ReadAsync(both, first.Slug, first.ListId)).Lines.Single().AddedBy);
        Assert.Equal("Bob", (await ReadAsync(both, second.Slug, second.ListId)).Lines.Single().AddedBy);
    }

    [Fact]
    public async Task A_line_says_who_put_it_on_the_list_by_the_name_they_chose_here()
    {
        var (slug, _, _, listId, theirs, mine) = await ShareAsync("The Named Felkins");
        using var _theirs = theirs;
        using var _mine = mine;

        using var hers = await TypeAsync(theirs, slug, listId, "paper towels");
        using var his = await TypeAsync(mine, slug, listId, "dish soap");
        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (hers.StatusCode, his.StatusCode));

        using var read = await theirs.GetAsync($"{Households}/{slug}/shopping-lists/{listId}", Cancel);
        var list = (await read.Content.ReadFromJsonAsync<ShoppingListServiceModel>(Json, Cancel))!;

        // The names they chose here, and nothing that could be an account id.
        Assert.Equal(["Robert", "Sam"], list.Lines.Select(line => line.AddedBy));
        Assert.Equal(
            ["Robert", "Sam"],
            list.Items.SelectMany(item => item.Entries).SelectMany(entry => entry.From).Select(source => source.AddedBy));
        Assert.DoesNotContain("accountId", await read.Content.ReadAsStringAsync(Cancel), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_line_loses_its_name_when_whoever_added_it_leaves_the_household()
    {
        var (slug, _, _, listId, theirs, mine) = await ShareAsync("The Parting Felkins");
        using var _theirs = theirs;
        using var _mine = mine;

        using var added = await TypeAsync(mine, slug, listId, "dish soap");
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);

        using var left = await mine.PostAsync($"{Households}/{slug}/leave", null, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);

        using var read = await theirs.GetAsync($"{Households}/{slug}/shopping-lists/{listId}", Cancel);
        var list = (await read.Content.ReadFromJsonAsync<ShoppingListServiceModel>(Json, Cancel))!;

        // The line stays for the people still here, and says nothing about somebody who is gone.
        Assert.Equal("dish soap", list.Lines.Single().Label);
        Assert.Null(list.Lines.Single().AddedBy);
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }
}
