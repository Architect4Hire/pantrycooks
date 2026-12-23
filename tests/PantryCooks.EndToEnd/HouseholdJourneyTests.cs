using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aspire.Hosting.Testing;

namespace PantryCooks.EndToEnd;

/// <summary>
/// A household across the real stack (AC-02, RP.5.1): an account's registration reaches Household over the Service Bus
/// emulator and gives it a personal household; one person invites another by an email Mailpit receives; both are in the
/// household; and when the owner deletes their account the household is the other person's.
/// </summary>
[Collection(AppHostCollection.Name)]
public sealed partial class HouseholdJourneyTests(AppHostFixture app)
{
    private const string Households = "/api/v1/households";

    private const string Invitations = "/api/v1/me/household-invitations";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_people_share_a_household_and_it_outlives_its_owners_account()
    {
        using var robert = new Browser(app);
        using var sam = new Browser(app);
        await Journeys.SignedUpAndInAsync(app, robert);
        var samsAddress = await Journeys.SignedUpAndInAsync(app, sam);

        // ---- Everybody has one of their own ------------------------------------------------------------------------
        var own = Assert.Single((await robert.GetAsync<JsonElement>(Households)).GetProperty("households").EnumerateArray());
        Assert.Equal("personal", own.GetProperty("kind").GetString());

        // ---- One to share, and an invitation by email ----------------------------------------------------------------
        using var made = await robert.PostAsync(Households, new { name = "Journey Street", yourName = "Robert" });
        Assert.Equal(HttpStatusCode.Created, made.StatusCode);
        var home = $"{Households}/{(await BodyAsync(made)).GetProperty("slug").GetString()}";

        using var invited = await robert.PostAsync($"{home}/invitations", new { email = samsAddress });
        Assert.Equal(HttpStatusCode.Created, invited.StatusCode);
        Assert.True((await BodyAsync(invited)).GetProperty("emailed").GetBoolean());
        var token = await TokenFromEmailAsync(samsAddress);

        // ---- Nothing of it is Sam's until Sam joins -------------------------------------------------------------------
        Assert.Equal(HttpStatusCode.NotFound, (await sam.Client.GetAsync(home, Cancel)).StatusCode);
        using (var joined = await sam.PostAsync($"{Invitations}/accept", new { token, yourName = "Sam" }))
        {
            Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        }

        Assert.Equal(["Robert", "Sam"], await NamesAsync(sam, home));
        Assert.Equal(["Robert", "Sam"], await NamesAsync(robert, home));

        // ---- The owner's account goes, and the household stays ----------------------------------------------------------
        using (var deleted = await robert.PostAsync("/api/v1/account/deletions", new { currentPassword = Journeys.Password }))
        {
            Assert.True(deleted.IsSuccessStatusCode, $"The deletion answered {deleted.StatusCode}.");
        }

        for (var tries = 0; (await NamesAsync(sam, home)).Count > 1; tries++)
        {
            Assert.True(tries < 60, "Household never erased the owner.");
            await Task.Delay(TimeSpan.FromSeconds(1), Cancel);
        }

        Assert.Equal("owner", (await sam.GetAsync<JsonElement>(home)).GetProperty("role").GetString());
    }

    private static async Task<List<string?>> NamesAsync(Browser browser, string home) =>
        [.. (await browser.GetAsync<JsonElement>(home)).GetProperty("members").EnumerateArray()
            .Select(member => member.GetProperty("name").GetString())];

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Journeys.Json, Cancel);

    /// <summary>The invitation Mailpit holds for an address. Sent before the request answered, so it is there already.</summary>
    private async Task<string> TokenFromEmailAsync(string to)
    {
        using var mail = new HttpClient { BaseAddress = app.App.GetEndpoint("mail", "http") };
        var search = await mail.GetFromJsonAsync<JsonElement>($"/api/v1/search?query={Uri.EscapeDataString($"to:\"{to}\"")}", Cancel);
        foreach (var message in search.GetProperty("messages").EnumerateArray())
        {
            var full = await mail.GetFromJsonAsync<JsonElement>($"/api/v1/message/{message.GetProperty("ID").GetString()}", Cancel);
            if (InvitationLink().Match(full.GetProperty("Text").GetString() ?? string.Empty) is { Success: true } link)
            {
                return Uri.UnescapeDataString(link.Groups["token"].Value);
            }
        }

        throw new InvalidOperationException($"No invitation reached Mailpit for {to}.");
    }

    [GeneratedRegex(@"/app/households/join#token=(?<token>\S+)")]
    private static partial Regex InvitationLink();
}
