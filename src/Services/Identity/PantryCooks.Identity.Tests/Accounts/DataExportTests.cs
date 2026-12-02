using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PantryCooks.Identity.Domain.Managers.DataRights;
using PantryCooks.Identity.Domain.Managers.Preferences;
using PantryCooks.Identity.Tests.Support;

namespace PantryCooks.Identity.Tests.Accounts;

/// <summary>
/// The data export (AC-05): that it carries everything the account owns and nothing of anyone else's, that it is
/// built from the live rows at download, that it never carries the account's id, and that one account cannot
/// reach another's.
/// </summary>
public sealed class DataExportTests : IAsyncLifetime
{
    private IdentityHost host = null!;

    public async ValueTask InitializeAsync() => host = await IdentityHost.CreateAsync();

    public async ValueTask DisposeAsync() => await host.DisposeAsync();

    private static SavePreferencesViewModel Preferences() =>
        new(["vegetarian"], ["peanuts"], ["coriander"], "metric", "confident", 4, "Jewel-Osco", null);

    private static SaveConsentViewModel Consent() =>
        new(
            [
                new ConsentDecisionViewModel("analytics", true),
                new ConsentDecisionViewModel("advertising", false),
                new ConsentDecisionViewModel("marketing-email", true),
            ],
            "settings");

    /// <summary>The archive's entries, as a person opening the ZIP would see them.</summary>
    private static Dictionary<string, string> Entries(byte[] bytes)
    {
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        return archive.Entries.ToDictionary(
            entry => entry.FullName,
            entry =>
            {
                using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
                return reader.ReadToEnd();
            },
            StringComparer.Ordinal);
    }

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement;

    [Fact]
    public async Task A_request_answers_with_an_operation_resource_that_says_what_the_archive_will_hold()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");

        var asked = await host.RequestExportAsync(accountId);

        Assert.True(asked.Succeeded);
        var export = asked.Value;
        Assert.Equal(AccountExportServiceModel.Ready, export.Status);
        Assert.Equal(host.Host.Clock.UtcNow, export.RequestedAt);
        Assert.Equal(host.Host.Clock.UtcNow, export.ReadyAt);
        Assert.Equal(host.Host.Clock.UtcNow + DataRightsPolicy.ExportLifetime, export.ExpiresAt);
        Assert.Equal(0, export.Downloads);
        Assert.EndsWith(".zip", export.FileName, StringComparison.Ordinal);

        // What it holds is the server's own list, so the page cannot describe an export the archive does not match.
        Assert.Equal(
            [.. AccountDataMap.Exported.Select(group => group.Table)],
            [.. export.Contents.Select(group => group.Name)]);
        Assert.All(export.Contents, group => Assert.NotNull(group.File));

        var read = await host.ReadExportAsync(accountId, export.ExportId);
        Assert.True(read.Succeeded);
        Assert.Equal(export.ExportId, read.Value.ExportId);
    }

    [Fact]
    public async Task The_archive_holds_the_account_its_preferences_and_its_consent()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com", name: "Sam");
        await host.GrantRoleAsync(accountId, PantryCooks.Identity.Domain.Managers.Accounts.PlatformRoles.Editor);
        Assert.True((await host.SavePreferencesAsync(accountId, Preferences())).Succeeded);
        Assert.True((await host.SaveConsentAsync(accountId, Consent())).Succeeded);
        var export = (await host.RequestExportAsync(accountId)).Value!;

        var downloaded = await host.DownloadExportAsync(accountId, export.ExportId);

        Assert.True(downloaded.Succeeded);
        Assert.Equal(export.FileName, downloaded.Value.FileName);
        var entries = Entries(downloaded.Value.Bytes);

        // Every file the map promises, and nothing else.
        Assert.Equal<string[]>(
            [
                AccountDataMap.ReadmeFile, AccountDataMap.ManifestFile, AccountDataMap.AccountFile,
                AccountDataMap.PreferencesFile, AccountDataMap.ConsentFile,
            ],
            [.. entries.Keys]);

        var account = Json(entries[AccountDataMap.AccountFile]);
        Assert.Equal("sam@example.com", account.GetProperty("email").GetString());
        Assert.Equal("Sam", account.GetProperty("displayName").GetString());
        Assert.True(account.GetProperty("emailConfirmed").GetBoolean());
        Assert.Equal<string[]>(["Editor"], [.. account.GetProperty("platformRoles").EnumerateArray().Select(role => role.GetString()!)]);

        var preferences = Json(entries[AccountDataMap.PreferencesFile]);
        Assert.True(preferences.GetProperty("saved").GetBoolean());
        Assert.Equal<string[]>(["peanuts"], [.. preferences.GetProperty("allergens").EnumerateArray().Select(value => value.GetString()!)]);
        Assert.Equal("metric", preferences.GetProperty("units").GetString());
        Assert.Equal(4, preferences.GetProperty("householdSize").GetInt32());

        var consent = Json(entries[AccountDataMap.ConsentFile]);
        Assert.Equal(ConsentVocabulary.PolicyVersion, consent.GetProperty("currentPolicyVersion").GetInt32());
        Assert.Equal(3, consent.GetProperty("decisions").GetArrayLength());

        var manifest = Json(entries[AccountDataMap.ManifestFile]);
        Assert.Equal(export.ExportId, manifest.GetProperty("exportId").GetString());
        Assert.Equal(AccountDataMap.Exported.Count, manifest.GetProperty("contents").GetArrayLength());
    }

    [Fact]
    public async Task The_archive_never_carries_the_accounts_own_identifier_or_any_credential()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");
        Assert.True((await host.SavePreferencesAsync(accountId, Preferences())).Succeeded);
        var export = (await host.RequestExportAsync(accountId)).Value!;

        var bytes = (await host.DownloadExportAsync(accountId, export.ExportId)).Value!.Bytes;
        var text = string.Join("\n", Entries(bytes).Values);

        // The id is the account's Pantry family subject (PC-40), and PC-42 keeps it out of everything that
        // reaches a browser. An export is a response to a browser.
        Assert.DoesNotContain(accountId.ToString("D"), text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(accountId.ToString("N"), text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("passwordHash", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(IdentityHost.Password, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_account_that_has_saved_nothing_gets_an_archive_that_says_so()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");
        var export = (await host.RequestExportAsync(accountId)).Value!;

        var entries = Entries((await host.DownloadExportAsync(accountId, export.ExportId)).Value!.Bytes);

        // Not invented defaults: "you have not saved any" is a different fact from "you chose US units".
        var preferences = Json(entries[AccountDataMap.PreferencesFile]);
        Assert.False(preferences.GetProperty("saved").GetBoolean());
        Assert.Null(preferences.GetProperty("units").GetString());
        Assert.Empty(preferences.GetProperty("allergens").EnumerateArray());
        Assert.Empty(Json(entries[AccountDataMap.ConsentFile]).GetProperty("decisions").EnumerateArray());
    }

    [Fact]
    public async Task The_archive_is_built_at_download_so_it_holds_what_is_stored_then()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");
        var export = (await host.RequestExportAsync(accountId)).Value!;

        // Saved after the request and before the download.
        Assert.True((await host.SavePreferencesAsync(accountId, Preferences())).Succeeded);

        var entries = Entries((await host.DownloadExportAsync(accountId, export.ExportId)).Value!.Bytes);
        Assert.True(Json(entries[AccountDataMap.PreferencesFile]).GetProperty("saved").GetBoolean());
    }

    [Fact]
    public async Task Each_download_is_counted()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");
        var export = (await host.RequestExportAsync(accountId)).Value!;

        Assert.True((await host.DownloadExportAsync(accountId, export.ExportId)).Succeeded);
        Assert.True((await host.DownloadExportAsync(accountId, export.ExportId)).Succeeded);

        Assert.Equal(2, (await host.ReadExportAsync(accountId, export.ExportId)).Value!.Downloads);
    }

    [Fact]
    public async Task An_expired_export_can_still_be_read_but_no_longer_downloaded()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");
        var export = (await host.RequestExportAsync(accountId)).Value!;

        host.Host.Clock.Advance(DataRightsPolicy.ExportLifetime + TimeSpan.FromMinutes(1));

        // Readable, because that is how the page explains why the download stopped working.
        var read = await host.ReadExportAsync(accountId, export.ExportId);
        Assert.True(read.Succeeded);
        Assert.Equal(AccountExportServiceModel.Expired, read.Value.Status);

        var downloaded = await host.DownloadExportAsync(accountId, export.ExportId);
        Assert.False(downloaded.Succeeded);
        Assert.Equal(DataRightsErrorCodes.ExportGone, downloaded.Error.Code);
    }

    [Fact]
    public async Task Expired_requests_are_cleared_away_when_the_next_one_is_made()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");
        await host.RequestExportAsync(accountId);

        host.Host.Clock.Advance(DataRightsPolicy.ExportLifetime + TimeSpan.FromMinutes(1));
        await host.RequestExportAsync(accountId);

        Assert.Equal(1, await host.Host.QueryAsync(context =>
            context.AccountExports.CountAsync(export => export.AccountId == accountId)));
    }

    [Fact]
    public async Task An_account_may_ask_for_only_so_many_exports_in_a_day()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");

        for (var asked = 0; asked < DataRightsPolicy.MaxExportsPerWindow; asked++)
        {
            Assert.True((await host.RequestExportAsync(accountId)).Succeeded);
        }

        var refused = await host.RequestExportAsync(accountId);
        Assert.False(refused.Succeeded);
        Assert.Equal(DataRightsErrorCodes.ExportExhausted, refused.Error.Code);

        // The refusal carries the caller's own figures and when the allowance resolves, and nothing else.
        Assert.Equal(DataRightsPolicy.MaxExportsPerWindow, Assert.Contains("used", refused.Error.Extensions!));
        Assert.Equal(DataRightsPolicy.MaxExportsPerWindow, Assert.Contains("limit", refused.Error.Extensions!));
        Assert.Contains("resetsAt", refused.Error.Extensions!);

        host.Host.Clock.Advance(DataRightsPolicy.ExportWindow + TimeSpan.FromMinutes(1));
        Assert.True((await host.RequestExportAsync(accountId)).Succeeded);
    }

    [Fact]
    public async Task The_allowance_resolves_one_window_after_the_oldest_request_not_one_window_from_now()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");
        var first = host.Host.Clock.UtcNow;

        Assert.True((await host.RequestExportAsync(accountId)).Succeeded);

        // The rest an hour later, so "when does this free up?" has two different answers and only one is right.
        host.Host.Clock.Advance(TimeSpan.FromHours(1));
        for (var asked = 1; asked < DataRightsPolicy.MaxExportsPerWindow; asked++)
        {
            Assert.True((await host.RequestExportAsync(accountId)).Succeeded);
        }

        var refused = await host.RequestExportAsync(accountId);

        Assert.False(refused.Succeeded);

        // A slot frees as each request falls out of the window: the oldest one's, not the newest one's.
        Assert.Equal(
            first + DataRightsPolicy.ExportWindow,
            Assert.Contains("resetsAt", refused.Error.Extensions!));
    }

    [Fact]
    public async Task One_accounts_export_is_never_the_others_to_read_or_download()
    {
        var sam = await host.ConfirmedAccountAsync("sam@example.com");
        var ada = await host.ConfirmedAccountAsync("ada@example.com");
        Assert.True((await host.SavePreferencesAsync(sam, Preferences())).Succeeded);
        var samsExport = (await host.RequestExportAsync(sam)).Value!;

        var read = await host.ReadExportAsync(ada, samsExport.ExportId);
        Assert.False(read.Succeeded);
        Assert.Equal(DataRightsErrorCodes.ExportNotFound, read.Error.Code);

        var downloaded = await host.DownloadExportAsync(ada, samsExport.ExportId);
        Assert.False(downloaded.Succeeded);
        Assert.Equal(DataRightsErrorCodes.ExportNotFound, downloaded.Error.Code);

        // Ada's own export holds Ada's data and none of Sam's.
        var adasExport = (await host.RequestExportAsync(ada)).Value!;
        var entries = Entries((await host.DownloadExportAsync(ada, adasExport.ExportId)).Value!.Bytes);
        var text = string.Join("\n", entries.Values);
        Assert.Contains("ada@example.com", text, StringComparison.Ordinal);
        Assert.DoesNotContain("sam@example.com", text, StringComparison.Ordinal);
        Assert.DoesNotContain("peanuts", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unreadable_export_id_is_not_found_rather_than_a_bad_request()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");

        var read = await host.ReadExportAsync(accountId, "not-an-id");

        Assert.False(read.Succeeded);
        Assert.Equal(DataRightsErrorCodes.ExportNotFound, read.Error.Code);
    }

    [Fact]
    public async Task A_caller_that_is_not_a_signed_in_person_gets_no_export()
    {
        host.Caller.Anonymous();
        var asked = await host.DataRights(dataRights => dataRights.RequestOwnExportAsync(CancellationToken.None));

        Assert.False(asked.Succeeded);
        Assert.Equal("account.not_found", asked.Error.Code);
    }
}
