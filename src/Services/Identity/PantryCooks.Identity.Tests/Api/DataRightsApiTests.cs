using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PantryCooks.Identity.Domain.Gateways;
using PantryCooks.Identity.Domain.Managers.DataRights;
using PantryCooks.Identity.Tests.Support;

namespace PantryCooks.Identity.Tests.Api;

/// <summary>
/// The consent, export and deletion routes over HTTP: which token each takes, what a refusal looks like, that
/// the account is the token's and never the request's, that no answer is cached, and that nothing sensitive
/// escapes into a log (NF-09, AC-05).
/// </summary>
public sealed class DataRightsApiTests(IdentityApiFactory api) : IClassFixture<IdentityApiFactory>
{
    private const string ConsentRoute = "/api/v1/me/consent";
    private const string ExportsRoute = "/api/v1/me/exports";
    private const string DeletionsRoute = "/api/v1/account/deletions";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static object ConsentBody(bool analytics = false, bool advertising = false, bool marketing = false) => new
    {
        decisions = new[]
        {
            new { purpose = "analytics", granted = analytics },
            new { purpose = "advertising", granted = advertising },
            new { purpose = "marketing-email", granted = marketing },
        },
        source = "banner",
    };

    private async Task<(Guid AccountId, string Email)> ConfirmedAccountAsync()
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        using var anonymous = api.Anonymous();
        using var registered = await anonymous.PostAsJsonAsync("/api/v1/account/registrations",
            new { email, password = IdentityHost.Password, displayName = "Sam" }, Cancel);
        Assert.Equal(HttpStatusCode.Accepted, registered.StatusCode);

        var link = api.Messages.Last(AccountMessageKind.EmailConfirmation, email);
        using var confirmed = await anonymous.PostAsJsonAsync("/api/v1/account/email-confirmations",
            new { email, token = link.Token }, Cancel);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        return (link.AccountId, email);
    }

    private static async Task<T> BodyOf<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(Json, TestContext.Current.CancellationToken))!;

    [Fact]
    public async Task A_signed_in_account_reads_its_consent_saves_it_and_reads_it_back()
    {
        var (accountId, _) = await ConfirmedAccountAsync();
        using var user = api.AsUser(accountId);

        using var before = await user.GetAsync(ConsentRoute, Cancel);
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        Assert.False((await BodyOf<ConsentServiceModel>(before)).Answered);

        using var saved = await user.PutAsJsonAsync(ConsentRoute, ConsentBody(analytics: true), Cancel);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.True((await BodyOf<ConsentServiceModel>(saved)).Answered);

        using var after = await user.GetAsync(ConsentRoute, Cancel);
        var consent = await BodyOf<ConsentServiceModel>(after);
        Assert.True(consent.Decisions.Single(decision => decision.Purpose == "analytics").Granted);
        Assert.False(consent.Decisions.Single(decision => decision.Purpose == "advertising").Granted);
    }

    [Fact]
    public async Task An_export_is_asked_for_read_and_downloaded_as_a_zip()
    {
        var (accountId, _) = await ConfirmedAccountAsync();
        using var user = api.AsUser(accountId);

        using var asked = await user.PostAsJsonAsync(ExportsRoute, new { }, Cancel);
        Assert.Equal(HttpStatusCode.Accepted, asked.StatusCode);
        var export = await BodyOf<AccountExportServiceModel>(asked);
        Assert.Equal(AccountExportServiceModel.Ready, export.Status);

        // 202 with an operation resource, and the Location header points at it.
        Assert.Equal($"{ExportsRoute}/{export.ExportId}", asked.Headers.Location!.AbsolutePath);

        using var read = await user.GetAsync($"{ExportsRoute}/{export.ExportId}", Cancel);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        using var archive = await user.GetAsync($"{ExportsRoute}/{export.ExportId}/archive", Cancel);
        Assert.Equal(HttpStatusCode.OK, archive.StatusCode);
        Assert.Equal(AccountExportArchiveServiceModel.MediaType, archive.Content.Headers.ContentType!.MediaType);
        Assert.Equal(export.FileName, archive.Content.Headers.ContentDisposition!.FileNameStar);

        // A ZIP, by its own first bytes.
        var bytes = await archive.Content.ReadAsByteArrayAsync(Cancel);
        Assert.Equal<byte[]>([0x50, 0x4B], [.. bytes.Take(2)]);
    }

    [Fact]
    public async Task Every_answer_is_no_store_and_carries_no_account_id()
    {
        var (accountId, _) = await ConfirmedAccountAsync();
        using var user = api.AsUser(accountId);

        using var consent = await user.GetAsync(ConsentRoute, Cancel);
        using var asked = await user.PostAsJsonAsync(ExportsRoute, new { }, Cancel);
        var export = await BodyOf<AccountExportServiceModel>(asked);
        using var archive = await user.GetAsync($"{ExportsRoute}/{export.ExportId}/archive", Cancel);

        foreach (var response in new[] { consent, asked, archive })
        {
            Assert.True(response.Headers.CacheControl!.NoStore);
        }

        // PC-42: the account's id reaches no response a browser reads.
        var bodies = string.Join(
            "\n",
            await consent.Content.ReadAsStringAsync(Cancel),
            await asked.Content.ReadAsStringAsync(Cancel));
        Assert.DoesNotContain(accountId.ToString("D"), bodies, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(accountId.ToString("N"), bodies, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Every_route_needs_a_user_token_of_this_persons_own()
    {
        var (accountId, _) = await ConfirmedAccountAsync();
        using var anonymous = api.Anonymous();
        using var service = api.AsService("search", accountId);

        foreach (var client in new[] { anonymous, service })
        {
            using var consent = await client.GetAsync(ConsentRoute, Cancel);
            using var exports = await client.PostAsJsonAsync(ExportsRoute, new { }, Cancel);
            using var deletion = await client.PostAsJsonAsync(DeletionsRoute, new { currentPassword = IdentityHost.Password }, Cancel);

            Assert.All(
                new[] { consent, exports, deletion },
                response => Assert.Contains(
                    response.StatusCode,
                    new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden, HttpStatusCode.NotFound }));
        }
    }

    [Fact]
    public async Task One_accounts_export_is_not_the_others_over_http()
    {
        var (sam, _) = await ConfirmedAccountAsync();
        var (ada, _) = await ConfirmedAccountAsync();
        using var samsClient = api.AsUser(sam);
        using var adasClient = api.AsUser(ada);

        using var asked = await samsClient.PostAsJsonAsync(ExportsRoute, new { }, Cancel);
        var export = await BodyOf<AccountExportServiceModel>(asked);

        using var read = await adasClient.GetAsync($"{ExportsRoute}/{export.ExportId}", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);

        using var archive = await adasClient.GetAsync($"{ExportsRoute}/{export.ExportId}/archive", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, archive.StatusCode);
    }

    [Fact]
    public async Task A_refusal_carries_its_code_and_says_nothing_about_the_server()
    {
        var (accountId, email) = await ConfirmedAccountAsync();
        using var user = api.AsUser(accountId);

        using var incomplete = await user.PutAsJsonAsync(ConsentRoute, new
        {
            decisions = new[] { new { purpose = "analytics", granted = true } },
            source = "banner",
        }, Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, incomplete.StatusCode);
        var consentBody = await incomplete.Content.ReadAsStringAsync(Cancel);
        Assert.Contains(DataRightsErrorCodes.ConsentInvalid, consentBody, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", consentBody, StringComparison.Ordinal);

        using var wrongPassword = await user.PostAsJsonAsync(DeletionsRoute, new { currentPassword = "not it" }, Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, wrongPassword.StatusCode);
        var deletionBody = await wrongPassword.Content.ReadAsStringAsync(Cancel);
        Assert.Contains(DataRightsErrorCodes.DeletionInvalid, deletionBody, StringComparison.Ordinal);
        Assert.DoesNotContain(email, deletionBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(IdentityHost.Password, deletionBody, StringComparison.Ordinal);

        using var unknownExport = await user.GetAsync($"{ExportsRoute}/{Guid.NewGuid():D}", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, unknownExport.StatusCode);
        Assert.Contains(DataRightsErrorCodes.ExportNotFound,
            await unknownExport.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deleting_over_http_ends_the_account_and_every_route_about_it()
    {
        var (accountId, email) = await ConfirmedAccountAsync();
        using var user = api.AsUser(accountId);
        Assert.Equal(HttpStatusCode.OK, (await user.PutAsJsonAsync(ConsentRoute, ConsentBody(analytics: true), Cancel)).StatusCode);

        using var deleted = await user.PostAsJsonAsync(DeletionsRoute, new { currentPassword = IdentityHost.Password }, Cancel);

        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        var answer = await BodyOf<AccountDeletedServiceModel>(deleted);
        Assert.Equal(AccountDeletedServiceModel.Deleted, answer.Status);
        Assert.Equal(AccountDataMap.Deleted.Count, answer.Erased.Count);
        Assert.Equal(1, api.Messages.Count(AccountMessageKind.AccountDeleted, email));

        // The token the browser still holds names an account that no longer exists.
        using var consent = await user.GetAsync(ConsentRoute, Cancel);
        Assert.Equal(HttpStatusCode.NotFound, consent.StatusCode);
        using var account = await user.GetAsync("/api/v1/account", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, account.StatusCode);
    }

    /// <summary>
    /// A privacy choice, a diet and an allergen never reach a log (NF-09) — including the archive's contents,
    /// which is everything about one person in one file.
    /// </summary>
    [Fact]
    public async Task Nothing_about_what_a_person_chose_or_downloaded_reaches_a_log()
    {
        var (accountId, email) = await ConfirmedAccountAsync();
        using var user = api.AsUser(accountId);

        // A value no other part of the system could have written, so a hit is this request's.
        const string Dislike = "zz-sensitive-export-marker";

        Assert.Equal(HttpStatusCode.OK, (await user.PutAsJsonAsync("/api/v1/me/preferences", new
        {
            diets = new[] { "pescatarian" },
            allergens = new[] { "molluscs" },
            dislikes = new[] { Dislike },
            units = "metric",
            skill = "confident",
            version = string.Empty,
        }, Cancel)).StatusCode);

        api.Logs.Clear();

        Assert.Equal(HttpStatusCode.OK, (await user.PutAsJsonAsync(ConsentRoute, ConsentBody(analytics: true), Cancel)).StatusCode);
        using var asked = await user.PostAsJsonAsync(ExportsRoute, new { }, Cancel);
        var export = await BodyOf<AccountExportServiceModel>(asked);
        using var archive = await user.GetAsync($"{ExportsRoute}/{export.ExportId}/archive", Cancel);
        Assert.Equal(HttpStatusCode.OK, archive.StatusCode);

        using var refused = await user.PutAsJsonAsync(ConsentRoute, new
        {
            decisions = new[] { new { purpose = "zz-sensitive-purpose-marker", granted = true } },
            source = "banner",
        }, Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        var logged = api.Logs.Text;
        Assert.NotEqual(string.Empty, logged);

        foreach (var sensitive in new[] { Dislike, "pescatarian", "molluscs", "zz-sensitive-purpose-marker", email })
        {
            Assert.DoesNotContain(sensitive, logged, StringComparison.OrdinalIgnoreCase);
        }
    }
}
