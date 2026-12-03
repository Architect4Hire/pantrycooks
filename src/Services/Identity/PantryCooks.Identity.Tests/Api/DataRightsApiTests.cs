using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.Consent;
using PantryCooks.Identity.Domain.Managers.DataRights;
using PantryCooks.Identity.Tests.Accounts;
using PantryCooks.Identity.Tests.Support;

namespace PantryCooks.Identity.Tests.Api;

/// <summary>
/// The consent, export and deletion routes over HTTP (RP.0.8): which token each takes, the status and shape of each
/// answer, that an archive is never cached, and that nothing an archive carries reaches a log.
/// </summary>
public sealed class DataRightsApiTests(IdentityApiFactory api) : IClassFixture<IdentityApiFactory>
{
    private const string Exports = "/api/v1/me/data-exports";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<JsonDocument> ProblemAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));

    [Fact]
    public async Task Anyone_may_read_the_consent_policy()
    {
        using var anonymous = api.Anonymous();

        using var answered = await anonymous.GetAsync("/api/v1/account/consent-policy", Cancel);

        Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
        var policy = (await answered.Content.ReadFromJsonAsync<ConsentPolicyServiceModel>(Json, Cancel))!;
        Assert.Equal([ConsentPurposes.Analytics, ConsentPurposes.SensitivePreferences], policy.Purposes.Select(purpose => purpose.Key));
    }

    [Fact]
    public async Task A_person_records_and_reads_their_consent_and_older_wording_is_a_409_to_read_again()
    {
        using var user = api.AsUser(await api.ConfirmedAccountAsync());

        using var recorded = await user.PutAsJsonAsync("/api/v1/me/consent",
            new { source = "banner", decisions = new[] { new { purpose = "analytics", version = 1, granted = true } } }, Cancel);
        using var outdated = await user.PutAsJsonAsync("/api/v1/me/consent",
            new { source = "banner", decisions = new[] { new { purpose = "analytics", version = 0, granted = false } } }, Cancel);
        using var read = await user.GetAsync("/api/v1/me/consent", Cancel);

        Assert.Equal(HttpStatusCode.OK, recorded.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, outdated.StatusCode);
        using var problem = await ProblemAsync(outdated);
        Assert.Equal((ConsentErrorCodes.Outdated, "reread"), (problem.RootElement.GetProperty("code").GetString(), problem.RootElement.GetProperty("retry").GetString()));
        var consent = (await read.Content.ReadFromJsonAsync<ConsentServiceModel>(Json, Cancel))!;
        Assert.Equal(
            [ConsentStates.Granted, ConsentStates.Unset],
            consent.Purposes.Select(state => state.State));
    }

    [Fact]
    public async Task A_visitor_and_a_service_are_refused_every_personal_route()
    {
        var accountId = await api.ConfirmedAccountAsync();
        using var anonymous = api.Anonymous();
        using var service = api.AsService("household", onBehalfOf: accountId);

        foreach (var client in new[] { anonymous, service })
        {
            using var consent = await client.GetAsync("/api/v1/me/consent", Cancel);
            using var export = await client.PostAsync(Exports, null, Cancel);
            using var deletion = await client.PostAsJsonAsync("/api/v1/account/deletions", new { currentPassword = IdentityHost.Password }, Cancel);

            var expected = client == anonymous ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden;
            Assert.Equal((expected, expected, expected), (consent.StatusCode, export.StatusCode, deletion.StatusCode));
        }
    }

    [Fact]
    public async Task An_export_is_accepted_as_an_operation_and_its_archive_is_a_zip_that_is_never_cached()
    {
        using var user = api.AsUser(await api.ConfirmedAccountAsync());

        using var accepted = await user.PostAsync(Exports, null, Cancel);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var export = (await accepted.Content.ReadFromJsonAsync<DataExportServiceModel>(Json, Cancel))!;
        Assert.Equal($"{Exports}/{export.Id}", accepted.Headers.Location!.AbsolutePath);
        Assert.Equal(DataExportStatuses.Ready, export.Status);

        using var archive = await user.GetAsync($"{Exports}/{export.Id}/archive", Cancel);

        Assert.Equal(HttpStatusCode.OK, archive.StatusCode);
        Assert.Equal("application/zip", archive.Content.Headers.ContentType!.MediaType);
        Assert.Equal("attachment", archive.Content.Headers.ContentDisposition!.DispositionType);
        Assert.StartsWith("pantrycooks-data-", archive.Content.Headers.ContentDisposition.FileNameStar ?? archive.Content.Headers.ContentDisposition.FileName, StringComparison.Ordinal);
        Assert.True(archive.Headers.CacheControl!.NoStore);
        Assert.Contains(IdentityAccountData.AccountFile, DataExportTests.Unzip(await archive.Content.ReadAsByteArrayAsync(Cancel)).Keys);
    }

    [Fact]
    public async Task Another_accounts_export_and_an_unknown_one_are_both_404()
    {
        using var asA = api.AsUser(await api.ConfirmedAccountAsync());
        using var asB = api.AsUser(await api.ConfirmedAccountAsync());
        using var accepted = await asA.PostAsync(Exports, null, Cancel);
        var export = (await accepted.Content.ReadFromJsonAsync<DataExportServiceModel>(Json, Cancel))!;

        using var byB = await asB.GetAsync($"{Exports}/{export.Id}/archive", Cancel);
        using var unknown = await asA.GetAsync($"{Exports}/{Guid.NewGuid()}/archive", Cancel);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (byB.StatusCode, unknown.StatusCode));
        using var problemForB = await ProblemAsync(byB);
        using var problemForUnknown = await ProblemAsync(unknown);
        Assert.Equal(problemForUnknown.RootElement.GetProperty("code").GetString(), problemForB.RootElement.GetProperty("code").GetString());
        Assert.Equal(problemForUnknown.RootElement.GetProperty("title").GetString(), problemForB.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Deletion_needs_the_password_then_erases_the_account()
    {
        var accountId = await api.ConfirmedAccountAsync();
        using var user = api.AsUser(accountId);

        using var refused = await user.PostAsJsonAsync("/api/v1/account/deletions", new { currentPassword = "not the password" }, Cancel);
        using var deleted = await user.PostAsJsonAsync("/api/v1/account/deletions", new { currentPassword = IdentityHost.Password }, Cancel);
        using var afterwards = await user.GetAsync("/api/v1/account", Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        using var problem = await ProblemAsync(refused);
        Assert.Equal(DataRightsErrorCodes.DeletionInvalid, problem.RootElement.GetProperty("code").GetString());
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("currentPassword", out _));

        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Equal("account_deleted", (await deleted.Content.ReadFromJsonAsync<AccountChangeServiceModel>(Json, Cancel))!.Status);
        Assert.Equal(HttpStatusCode.NotFound, afterwards.StatusCode);
        Assert.Contains(AccountErrorCodes.AccountNotFound, await afterwards.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nothing_an_archive_carries_or_a_withdrawal_erases_reaches_a_log()
    {
        var dislike = $"zz-dislike-{Guid.NewGuid():N}";
        string[] watched = [dislike, "crustacean-shellfish", "pescatarian", ConsentPurposes.SensitivePreferences];

        var accountId = await api.ConfirmedAccountAsync();
        await api.DecideAsync(accountId, ConsentPurposes.SensitivePreferences, true, ConsentPurposes.FromPreferences);
        using var user = api.AsUser(accountId);
        using var saved = await user.PutAsJsonAsync("/api/v1/me/preferences",
            new { version = 0, diets = new[] { "pescatarian" }, allergens = new[] { "crustacean-shellfish" }, dislikes = new[] { dislike }, unitSystem = "us" }, Cancel);
        using var accepted = await user.PostAsync(Exports, null, Cancel);
        var export = (await accepted.Content.ReadFromJsonAsync<DataExportServiceModel>(Json, Cancel))!;
        using var archive = await user.GetAsync($"{Exports}/{export.Id}/archive", Cancel);
        await api.DecideAsync(accountId, ConsentPurposes.SensitivePreferences, false);

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Contains(dislike, string.Concat(DataExportTests.Unzip(await archive.Content.ReadAsByteArrayAsync(Cancel)).Values), StringComparison.Ordinal);
        var logs = api.Logs.Entries;
        Assert.Contains(logs, entry => entry.Contains("Built the archive", StringComparison.Ordinal));
        Assert.Contains(logs, entry => entry.Contains("consent decision", StringComparison.Ordinal));
        foreach (var value in watched)
        {
            Assert.DoesNotContain(logs, entry => entry.Contains(value, StringComparison.OrdinalIgnoreCase));
        }
    }
}
