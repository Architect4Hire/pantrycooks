using System.IO.Compression;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Identity.Domain;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.Consent;
using PantryCooks.Identity.Domain.Managers.DataRights;
using PantryCooks.Identity.Tests.Support;

namespace PantryCooks.Identity.Tests.Accounts;

/// <summary>
/// A person's data export (RP.0.8, AC-05), through the facade on a real relational database: an operation that is
/// ready at once, an archive that carries every value the account-data list says it does, and nothing of another
/// account's.
/// </summary>
public sealed class DataExportTests : IAsyncLifetime
{
    private IdentityHost identity = null!;

    public async ValueTask InitializeAsync() => identity = await IdentityHost.CreateAsync();

    public ValueTask DisposeAsync() => identity.DisposeAsync();

    private Task<OperationResult<DataExportServiceModel>> RequestAsync() =>
        identity.DataRights(rights => rights.RequestExportAsync(CancellationToken.None));

    private Task<OperationResult<DataExportArchiveServiceModel>> DownloadAsync(Guid exportId) =>
        identity.DataRights(rights => rights.DownloadAsync(exportId, CancellationToken.None));

    [Fact]
    public async Task An_export_is_ready_at_once_and_kept_for_seven_days()
    {
        identity.Caller.SignedIn(await identity.ConfirmedAccountAsync("sam@example.com"));
        var now = identity.Host.Clock.UtcNow;

        var export = (await RequestAsync()).Value!;

        Assert.Equal((DataExportStatuses.Ready, now, now.AddDays(7)), (export.Status, export.RequestedAt, export.ExpiresAt));
        Assert.Equal(export, (await identity.DataRights(rights => rights.GetExportAsync(export.Id, CancellationToken.None))).Value);
    }

    [Fact]
    public async Task Asking_again_within_the_hour_is_the_same_export_and_after_it_a_new_one()
    {
        identity.Caller.SignedIn(await identity.ConfirmedAccountAsync("sam@example.com"));

        var first = (await RequestAsync()).Value!;
        identity.Host.Clock.Advance(TimeSpan.FromMinutes(59));
        var again = (await RequestAsync()).Value!;
        identity.Host.Clock.Advance(TimeSpan.FromMinutes(2));
        var later = (await RequestAsync()).Value!;

        Assert.Equal(first.Id, again.Id);
        Assert.NotEqual(first.Id, later.Id);
        var listed = (await identity.DataRights(rights => rights.ListExportsAsync(CancellationToken.None))).Value!;
        Assert.Equal([later.Id, first.Id], listed.Select(export => export.Id));
    }

    [Fact]
    public async Task An_expired_export_is_gone_and_is_cleared_when_a_new_one_is_asked_for()
    {
        identity.Caller.SignedIn(await identity.ConfirmedAccountAsync("sam@example.com"));
        var old = (await RequestAsync()).Value!;

        identity.Host.Clock.Advance(TimeSpan.FromDays(7));
        var refused = await DownloadAsync(old.Id);
        var status = (await identity.DataRights(rights => rights.GetExportAsync(old.Id, CancellationToken.None))).Value!.Status;
        await RequestAsync();

        Assert.Equal(DataRightsErrorCodes.ExportExpired, refused.Error!.Code);
        Assert.Equal(410, ProblemResults.StatusFor(refused.Error.Code));
        Assert.Equal(DataExportStatuses.Expired, status);
        Assert.Equal(DataRightsErrorCodes.ExportNotFound, (await DownloadAsync(old.Id)).Error!.Code);
    }

    [Fact]
    public async Task The_archive_carries_every_value_the_account_holds_and_no_secret()
    {
        var accountId = await identity.ConfirmedAccountAsync("Zoë@example.com", name: "Zoë Q");
        await identity.GrantRoleAsync(accountId, PlatformRoles.Moderator);
        await identity.SignedInAgreeingAsync(accountId);
        identity.Host.Clock.Advance(TimeSpan.FromMinutes(5));
        await identity.DecideAsync(ConsentPurposes.Analytics, false, ConsentPurposes.FromBanner);
        await identity.Preferences(preferences => preferences.SaveOwnAsync(
            new(0, ["vegan"], ["sesame", "tree-nuts"], ["cilantro", "olives"], "advanced", "metric", 4), CancellationToken.None));
        var export = (await RequestAsync()).Value!;

        var archive = (await DownloadAsync(export.Id)).Value!;
        var files = Unzip(archive.Content);

        Assert.Equal("pantrycooks-data-2026-12-01.zip", archive.FileName);
        Assert.Equal(
            [AccountDataArchive.ReadmeFile, AccountDataArchive.ManifestFile, IdentityAccountData.AccountFile, IdentityAccountData.PreferencesFile,
             IdentityAccountData.ConsentFile, IdentityAccountData.ExportsFile],
            files.Keys);

        using var account = JsonDocument.Parse(files[IdentityAccountData.AccountFile]);
        Assert.Equal("Zoë@example.com", account.RootElement.GetProperty("email").GetString());
        Assert.Equal("Zoë Q", account.RootElement.GetProperty("displayName").GetString());
        Assert.True(account.RootElement.GetProperty("emailConfirmed").GetBoolean());
        Assert.True(account.RootElement.TryGetProperty("createdAt", out _));
        Assert.Equal([PlatformRoles.Moderator], account.RootElement.GetProperty("roles").EnumerateArray().Select(role => role.GetString()));
        Assert.Contains("Zoë", files[IdentityAccountData.AccountFile], StringComparison.Ordinal);

        using var preferences = JsonDocument.Parse(files[IdentityAccountData.PreferencesFile]);
        var saved = preferences.RootElement;
        Assert.True(saved.GetProperty("saved").GetBoolean());
        Assert.Equal(["vegan"], Strings(saved, "diets"));
        Assert.Equal(["tree-nuts", "sesame"], Strings(saved, "allergens"));
        Assert.Equal(["cilantro", "olives"], Strings(saved, "dislikes"));
        Assert.Equal(("advanced", "metric", 4), (saved.GetProperty("skillLevel").GetString(), saved.GetProperty("unitSystem").GetString(), saved.GetProperty("householdSize").GetInt32()));
        Assert.True(saved.TryGetProperty("updatedAt", out _));

        using var consent = JsonDocument.Parse(files[IdentityAccountData.ConsentFile]);
        var decisions = consent.RootElement.EnumerateArray().ToList();
        Assert.Equal(2, decisions.Count);
        Assert.Equal(
            (ConsentPurposes.Analytics, 1, false, ConsentPurposes.FromBanner),
            (decisions[1].GetProperty("purpose").GetString(), decisions[1].GetProperty("version").GetInt32(),
             decisions[1].GetProperty("granted").GetBoolean(), decisions[1].GetProperty("source").GetString()));
        Assert.True(decisions[1].TryGetProperty("recordedAt", out _));

        using var exports = JsonDocument.Parse(files[IdentityAccountData.ExportsFile]);
        var listed = exports.RootElement.EnumerateArray().Single();
        Assert.Equal(export.ExpiresAt, listed.GetProperty("expiresAt").GetDateTimeOffset());
        Assert.Equal(export.RequestedAt, listed.GetProperty("requestedAt").GetDateTimeOffset());

        // Nothing the list withholds: no internal id, no hash, no stamp.
        var stored = await identity.Host.QueryAsync(context => context.Accounts.AsNoTracking().SingleAsync(row => row.Id == accountId));
        var everything = string.Concat(files.Values);
        foreach (var secret in new[] { accountId.ToString(), stored.ExternalAccountId.ToString(), stored.PasswordHash!, stored.SecurityStamp!, stored.ConcurrencyStamp! })
        {
            Assert.DoesNotContain(secret, everything, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Where each column the account-data list says is exported shows up in the archive: its file and its property.
    /// A column added to a list's exported set without a place here fails the test that reads this.
    /// </summary>
    private static readonly Dictionary<(string Table, string Column), (string File, string Property)> ExportedAt = new()
    {
        [("Accounts", "Email")] = (IdentityAccountData.AccountFile, "email"),
        [("Accounts", "DisplayName")] = (IdentityAccountData.AccountFile, "displayName"),
        [("Accounts", "EmailConfirmed")] = (IdentityAccountData.AccountFile, "emailConfirmed"),
        [("Accounts", "CreatedAt")] = (IdentityAccountData.AccountFile, "createdAt"),
        [("AccountRoles", "RoleId")] = (IdentityAccountData.AccountFile, "roles"),
        [("AccountPreferences", "Diets")] = (IdentityAccountData.PreferencesFile, "diets"),
        [("AccountPreferences", "Allergens")] = (IdentityAccountData.PreferencesFile, "allergens"),
        [("AccountPreferences", "Dislikes")] = (IdentityAccountData.PreferencesFile, "dislikes"),
        [("AccountPreferences", "SkillLevel")] = (IdentityAccountData.PreferencesFile, "skillLevel"),
        [("AccountPreferences", "UnitSystem")] = (IdentityAccountData.PreferencesFile, "unitSystem"),
        [("AccountPreferences", "HouseholdSize")] = (IdentityAccountData.PreferencesFile, "householdSize"),
        [("AccountPreferences", "UpdatedAt")] = (IdentityAccountData.PreferencesFile, "updatedAt"),
        [("ConsentRecords", "Purpose")] = (IdentityAccountData.ConsentFile, "purpose"),
        [("ConsentRecords", "Version")] = (IdentityAccountData.ConsentFile, "version"),
        [("ConsentRecords", "Granted")] = (IdentityAccountData.ConsentFile, "granted"),
        [("ConsentRecords", "Source")] = (IdentityAccountData.ConsentFile, "source"),
        [("ConsentRecords", "RecordedAt")] = (IdentityAccountData.ConsentFile, "recordedAt"),
        [("DataExports", "RequestedAt")] = (IdentityAccountData.ExportsFile, "requestedAt"),
        [("DataExports", "ExpiresAt")] = (IdentityAccountData.ExportsFile, "expiresAt"),
    };

    [Fact]
    public async Task Every_column_the_list_exports_is_in_its_file_with_a_value()
    {
        var declared = IdentityAccountData.Tables
            .Where(table => table.ExportFile is not null)
            .SelectMany(table => table.ExportedColumns.Select(column => (table.Table, column, table.ExportFile!)))
            .ToList();
        Assert.Equal(
            declared.Select(entry => (entry.Table, entry.column)).Order(),
            ExportedAt.Keys.Order());

        var accountId = await identity.ConfirmedAccountAsync("sam@example.com");
        await identity.GrantRoleAsync(accountId, PlatformRoles.Editor);
        await identity.SignedInAgreeingAsync(accountId);
        await identity.Preferences(preferences => preferences.SaveOwnAsync(
            new(0, ["keto"], ["milk"], ["olives"], "beginner", "us", 2), CancellationToken.None));
        var files = Unzip((await DownloadAsync((await RequestAsync()).Value!.Id)).Value!.Content);

        foreach (var (table, column, file) in declared)
        {
            var (expectedFile, property) = ExportedAt[(table, column)];
            Assert.Equal(expectedFile, file);
            using var json = JsonDocument.Parse(files[file]);
            var holder = json.RootElement.ValueKind == JsonValueKind.Array ? json.RootElement.EnumerateArray().First() : json.RootElement;
            Assert.True(holder.TryGetProperty(property, out var value) && value.ValueKind is not JsonValueKind.Null,
                $"{table}.{column} is listed as exported, but {file} has no {property}.");
        }
    }

    [Fact]
    public async Task An_account_that_saved_no_preferences_says_so_in_the_archive()
    {
        identity.Caller.SignedIn(await identity.ConfirmedAccountAsync("sam@example.com"));

        var files = Unzip((await DownloadAsync((await RequestAsync()).Value!.Id)).Value!.Content);

        using var preferences = JsonDocument.Parse(files[IdentityAccountData.PreferencesFile]);
        Assert.False(preferences.RootElement.GetProperty("saved").GetBoolean());
        Assert.Equal("[]", files[IdentityAccountData.ConsentFile].Trim());
    }

    [Fact]
    public async Task Another_accounts_export_is_not_found_and_nobody_without_a_session_has_one()
    {
        var a = await identity.ConfirmedAccountAsync("a@example.com");
        var b = await identity.ConfirmedAccountAsync("b@example.com");
        identity.Caller.SignedIn(a);
        var exportOfA = (await RequestAsync()).Value!;

        identity.Caller.SignedIn(b);
        var readByB = await identity.DataRights(rights => rights.GetExportAsync(exportOfA.Id, CancellationToken.None));
        var downloadedByB = await DownloadAsync(exportOfA.Id);
        var listedForB = (await identity.DataRights(rights => rights.ListExportsAsync(CancellationToken.None))).Value!;

        identity.Caller.Service("household", onBehalfOf: a);
        var downloadedByService = await DownloadAsync(exportOfA.Id);

        Assert.Equal(DataRightsErrorCodes.ExportNotFound, readByB.Error!.Code);
        Assert.Equal(DataRightsErrorCodes.ExportNotFound, downloadedByB.Error!.Code);
        Assert.Empty(listedForB);
        Assert.Equal(AccountErrorCodes.AccountNotFound, downloadedByService.Error!.Code);
    }

    private static List<string> Strings(JsonElement element, string name) =>
        [.. element.GetProperty(name).EnumerateArray().Select(item => item.GetString()!)];

    internal static Dictionary<string, string> Unzip(byte[] content)
    {
        using var zip = new ZipArchive(new MemoryStream(content), ZipArchiveMode.Read);
        return zip.Entries.ToDictionary(entry => entry.FullName, entry =>
        {
            using var reader = new StreamReader(entry.Open());
            return reader.ReadToEnd();
        });
    }
}

/// <summary>
/// Account deletion (RP.0.8, AC-05): confirmed with the password, it erases every row the account-data list says it
/// deletes — checked table by table against that list, so a new table is checked too — leaves a tombstone with
/// nothing personal, and touches no other account.
/// </summary>
public sealed class AccountDeletionTests : IAsyncLifetime
{
    private IdentityHost identity = null!;

    public async ValueTask InitializeAsync() => identity = await IdentityHost.CreateAsync();

    public ValueTask DisposeAsync() => identity.DisposeAsync();

    private const string EmptyJson = "{}";

    private Task<OperationResult<AccountChangeServiceModel>> DeleteAsync(string? password = IdentityHost.Password) =>
        identity.DataRights(rights => rights.DeleteAccountAsync(new DeleteAccountViewModel(password), CancellationToken.None));

    /// <summary>An account with a row in every table it can have one in, transport tables included.</summary>
    private async Task<Guid> FullAccountAsync(string email)
    {
        var accountId = await identity.ConfirmedAccountAsync(email);
        await identity.GrantRoleAsync(accountId, PlatformRoles.Editor);
        await identity.SignedInAgreeingAsync(accountId);
        await identity.DecideAsync(ConsentPurposes.Analytics, true, ConsentPurposes.FromBanner);
        Assert.True((await identity.Preferences(preferences => preferences.SaveOwnAsync(
            new(0, ["vegan"], ["sesame"], ["olives"], null, "us", null), CancellationToken.None))).Succeeded);
        Assert.True((await identity.DataRights(rights => rights.RequestExportAsync(CancellationToken.None))).Succeeded);
        await identity.RecordFunnelEventAsync(accountId);

        await identity.Host.QueryAsync(context => context.Database.ExecuteSqlAsync($"""
            INSERT INTO "IdempotencyRecords" ("Id", "AccountId", "HouseholdId", "Operation", "Key", "FingerprintHash", "ResultJson", "CreatedAt", "ExpiresAt")
            VALUES ({Guid.NewGuid()}, {accountId.ToString()}, {Guid.Empty}, 'test', {Guid.NewGuid().ToString()}, {new byte[32]}, {EmptyJson}, 0, 0)
            """));
        foreach (var status in new[] { 0, 2 })
        {
            await identity.Host.QueryAsync(context => context.Database.ExecuteSqlAsync($"""
                INSERT INTO "OutboxMessages" ("Id", "EventType", "Destination", "Body", "CorrelationId", "AccountId", "OccurredAt", "Status", "Attempts", "AvailableAt")
                VALUES ({Guid.NewGuid()}, 'Identity.Test.v1', 'identity-events', {EmptyJson}, 'c', {accountId.ToString()}, 0, {status}, 0, 0)
                """));
        }

        return accountId;
    }

    /// <summary>
    /// How many rows still name the account, for every table the list says deletion empties of it. A table added
    /// to the list as deleted without a way to count it here fails the test that uses this.
    /// </summary>
    private Task<Dictionary<string, int>> RowsAboutAsync(Guid accountId) =>
        identity.Host.QueryAsync(async context =>
        {
            var id = accountId.ToString();
            var counts = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["Accounts"] = await context.Accounts.CountAsync(row => row.Id == accountId),
                ["AccountRoles"] = await context.AccountRoles.CountAsync(row => row.UserId == accountId),
                ["AccountPreferences"] = await context.AccountPreferences.IgnoreQueryFilters().CountAsync(row => row.AccountId == accountId),
                ["ConsentRecords"] = await context.ConsentRecords.IgnoreQueryFilters().CountAsync(row => row.AccountId == accountId),
                ["DataExports"] = await context.DataExports.IgnoreQueryFilters().CountAsync(row => row.AccountId == accountId),
                ["AnalyticsEvents"] = await context.Database
                    .SqlQuery<int>($"""SELECT COUNT(*) AS "Value" FROM "AnalyticsEvents" WHERE "AccountId" = {accountId}""").SingleAsync(),
                ["IdempotencyRecords"] = await context.Database
                    .SqlQuery<int>($"""SELECT COUNT(*) AS "Value" FROM "IdempotencyRecords" WHERE "AccountId" = {id}""").SingleAsync(),

                // The list deletes sent messages; one not yet sent is left to go.
                ["OutboxMessages"] = await context.Database
                    .SqlQuery<int>($"""SELECT COUNT(*) AS "Value" FROM "OutboxMessages" WHERE "AccountId" = {id} AND "Status" = 2""").SingleAsync(),
            };
            return counts;
        });

    [Fact]
    public async Task Every_table_the_list_deletes_from_is_checked()
    {
        var deleted = IdentityAccountData.Tables.Where(table => table.Erasure == AccountErasure.Delete).Select(table => table.Table);

        Assert.Equal(deleted.Order(StringComparer.Ordinal), (await RowsAboutAsync(Guid.NewGuid())).Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Deletion_erases_every_row_the_list_names_and_leaves_a_tombstone_with_nothing_personal()
    {
        var accountId = await FullAccountAsync("sam@example.com");
        var before = await RowsAboutAsync(accountId);
        Assert.All(before, table => Assert.True(table.Value > 0, $"{table.Key} had no row to erase; the test proves nothing about it."));

        var deleted = await DeleteAsync();

        Assert.Equal(AccountChangeServiceModel.AccountDeleted, deleted.Value);
        Assert.All(await RowsAboutAsync(accountId), table => Assert.True(table.Value == 0, $"{table.Key} still holds {table.Value} row(s) about the account."));

        var tombstone = await identity.Host.QueryAsync(context => context.AccountDeletions.SingleAsync());
        Assert.Equal((accountId, identity.Host.Clock.UtcNow), (tombstone.AccountId, tombstone.RequestedAt));

        // Not complete: Media still holds the account's pictures, and says so with its own event (PC-53).
        Assert.Null(tombstone.CompletedAt);
        Assert.Equal(
            [nameof(AccountDeletion.AccountId), nameof(AccountDeletion.CompletedAt), nameof(AccountDeletion.RequestedAt)],
            typeof(AccountDeletion).GetProperties().Select(property => property.Name).Order(StringComparer.Ordinal));

        // The unsent messages are left to be sent: the erasure's own event, the registration nobody has sent yet
        // (RP.5.1, whose consumer refuses it after the erasure), and the one FullAccountAsync wrote.
        Assert.Equal(3, await identity.Host.QueryAsync(context => context.Database
            .SqlQuery<int>($"""SELECT COUNT(*) AS "Value" FROM "OutboxMessages" WHERE "Status" = 0""").SingleAsync()));
    }

    [Fact]
    public async Task After_deletion_the_session_ends_the_account_is_gone_and_the_address_is_free()
    {
        var accountId = await FullAccountAsync("sam@example.com");
        var session = (await identity.SignInAsync("sam@example.com")).Value!;
        identity.Caller.SignedIn(accountId);

        await DeleteAsync();

        Assert.Equal(AccountErrorCodes.SessionInvalid, (await identity.ValidateAsync(session)).Error!.Code);
        Assert.Equal(AccountErrorCodes.SignInFailed, (await identity.SignInAsync("sam@example.com")).Error!.Code);
        identity.Caller.SignedIn(accountId);
        Assert.Equal(AccountErrorCodes.AccountNotFound, (await identity.Preferences(preferences => preferences.GetOwnAsync(CancellationToken.None))).Error!.Code);
        Assert.Equal(AccountErrorCodes.AccountNotFound, (await DeleteAsync()).Error!.Code);

        var again = await identity.ConfirmedAccountAsync("sam@example.com");
        Assert.NotEqual(accountId, again);
    }

    [Theory]
    [InlineData(null, "Enter your password")]
    [InlineData("", "Enter your password")]
    [InlineData("not the password", "not right")]
    public async Task Without_the_right_password_nothing_is_deleted(string? password, string said)
    {
        var accountId = await FullAccountAsync("sam@example.com");
        var before = await RowsAboutAsync(accountId);

        var refused = await DeleteAsync(password);

        Assert.Equal(DataRightsErrorCodes.DeletionInvalid, refused.Error!.Code);
        Assert.Contains(said, refused.Error.FieldErrors["currentPassword"].Single(), StringComparison.Ordinal);
        Assert.Equal(before, await RowsAboutAsync(accountId));
        Assert.Equal(0, await identity.Host.QueryAsync(context => context.AccountDeletions.CountAsync()));
    }

    [Fact]
    public async Task A_wrong_password_counts_toward_lockout_and_a_locked_account_is_not_deleted()
    {
        var accountId = await identity.ConfirmedAccountAsync("sam@example.com");
        identity.Caller.SignedIn(accountId);

        for (var attempt = 0; attempt < AccountPolicy.MaxFailedSignInAttempts; attempt++)
        {
            await DeleteAsync("not the password");
        }

        var withRightPassword = await DeleteAsync();

        Assert.Equal(DataRightsErrorCodes.DeletionInvalid, withRightPassword.Error!.Code);
        Assert.Equal(1, await identity.Host.QueryAsync(context => context.Accounts.CountAsync(row => row.Id == accountId)));
        await identity.Host.InScopeAsync(async provider =>
        {
            var users = provider.GetRequiredService<UserManager<Account>>();
            Assert.True(await users.IsLockedOutAsync((await users.FindByIdAsync(accountId.ToString()))!));
        });
    }

    [Fact]
    public async Task A_service_acting_for_the_account_cannot_delete_it()
    {
        var accountId = await identity.ConfirmedAccountAsync("sam@example.com");
        identity.Caller.Service("household", onBehalfOf: accountId);

        Assert.Equal(AccountErrorCodes.AccountNotFound, (await DeleteAsync()).Error!.Code);
        Assert.Equal(1, await identity.Host.QueryAsync(context => context.Accounts.CountAsync()));
    }

    [Fact]
    public async Task Deleting_one_account_leaves_every_row_of_another()
    {
        var a = await FullAccountAsync("a@example.com");
        var b = await FullAccountAsync("b@example.com");
        var bBefore = await RowsAboutAsync(b);

        identity.Caller.SignedIn(a);
        await DeleteAsync();

        Assert.Equal(bBefore, await RowsAboutAsync(b));
        identity.Caller.SignedIn(b);
        var preferences = (await identity.Preferences(p => p.GetOwnAsync(CancellationToken.None))).Value!;
        Assert.Equal(["sesame"], preferences.Allergens);
    }
}
