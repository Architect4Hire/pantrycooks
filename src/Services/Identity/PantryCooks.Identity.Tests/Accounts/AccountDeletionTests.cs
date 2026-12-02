using Microsoft.EntityFrameworkCore;
using PantryCooks.Identity.Domain.Gateways;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.DataRights;
using PantryCooks.Identity.Domain.Managers.Preferences;
using PantryCooks.Identity.Tests.Support;

namespace PantryCooks.Identity.Tests.Accounts;

/// <summary>
/// Deleting an account (AC-05): that it needs the account's own password, that every row it owns goes, that the
/// row left behind holds nothing but its id so the id is never reissued, that the address is free again, and
/// that another account is untouched.
/// </summary>
public sealed class AccountDeletionTests : IAsyncLifetime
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
                new ConsentDecisionViewModel("marketing-email", false),
            ],
            "banner");

    /// <summary>An account with something in every table it owns.</summary>
    private async Task<Guid> FurnishedAccountAsync(string email)
    {
        var accountId = await host.ConfirmedAccountAsync(email);
        await host.GrantRoleAsync(accountId, PlatformRoles.Moderator);
        Assert.True((await host.SavePreferencesAsync(accountId, Preferences())).Succeeded);
        Assert.True((await host.SaveConsentAsync(accountId, Consent())).Succeeded);
        Assert.True((await host.RequestExportAsync(accountId)).Succeeded);
        return accountId;
    }

    private Task<(int Preferences, int Consent, int Exports, int Roles)> RowsAsync(Guid accountId) =>
        host.Host.QueryAsync(async context => (
            await context.AccountPreferences.CountAsync(row => row.AccountId == accountId),
            await context.AccountConsentDecisions.CountAsync(row => row.AccountId == accountId),
            await context.AccountExports.CountAsync(row => row.AccountId == accountId),
            await context.AccountRoles.CountAsync(row => row.UserId == accountId)));

    [Fact]
    public async Task Deleting_erases_every_row_the_account_owns()
    {
        var accountId = await FurnishedAccountAsync("sam@example.com");
        Assert.Equal((1, 3, 1, 1), await RowsAsync(accountId));

        var deleted = await host.DeleteAccountAsync(accountId);

        Assert.True(deleted.Succeeded);
        Assert.Equal(AccountDeletedServiceModel.Deleted, deleted.Value.Status);
        Assert.Equal((0, 0, 0, 0), await RowsAsync(accountId));

        // The answer lists what was erased, from the server's own map, so the list the person confirmed is the
        // list that was acted on.
        Assert.Equal(
            [.. AccountDataMap.Deleted.Select(group => group.Table)],
            [.. deleted.Value.Erased.Select(group => group.Name)]);
        Assert.Equal("tombstoned", deleted.Value.Erased.Single(group => group.Name == "Accounts").Disposition);
    }

    [Fact]
    public async Task The_row_that_stays_holds_its_id_and_nothing_else()
    {
        var accountId = await FurnishedAccountAsync("sam@example.com");

        Assert.True((await host.DeleteAccountAsync(accountId)).Succeeded);

        // Read without Living(): the tombstone is exactly what no other read may see. Identity holds no global
        // query filter, so this needs no IgnoreQueryFilters, which tenancy.md prohibits outside its exemptions.
        var tombstone = await host.Host.QueryAsync(context => context.Accounts
            .AsNoTracking()
            .SingleAsync(account => account.Id == accountId));

        // The id stays, because it is the account's Pantry family subject and must never be given to another
        // person (PC-40). Everything that said who the person was is gone.
        Assert.Equal(accountId, tombstone.Id);
        Assert.NotNull(tombstone.DeletedAt);
        Assert.Null(tombstone.Email);
        Assert.Null(tombstone.NormalizedEmail);
        Assert.Null(tombstone.UserName);
        Assert.Null(tombstone.NormalizedUserName);
        Assert.Null(tombstone.PasswordHash);
        Assert.Null(tombstone.PhoneNumber);
        Assert.Equal(string.Empty, tombstone.DisplayName);
        Assert.False(tombstone.EmailConfirmed);
        Assert.Null(tombstone.ConfirmationLinkSentAt);
        Assert.Null(tombstone.ResetLinkSentAt);

        // When the person joined is their data too. The column is required, so it is overwritten rather than
        // cleared, and the only instant the row still carries is the deletion's own.
        Assert.Equal(DateTimeOffset.UnixEpoch, tombstone.CreatedAt);
    }

    [Fact]
    public async Task A_deleted_account_can_no_longer_be_read_signed_in_to_or_acted_for()
    {
        var accountId = await FurnishedAccountAsync("sam@example.com");
        var session = (await host.SignInAsync("sam@example.com")).Value!;

        Assert.True((await host.DeleteAccountAsync(accountId)).Succeeded);

        // The session the person held ends: the gateway revalidates and the stamp no longer holds.
        Assert.False((await host.ValidateAsync(session)).Succeeded);

        // The password no longer signs anything in, and the address is unknown again.
        Assert.False((await host.SignInAsync("sam@example.com")).Succeeded);

        // Nothing reads a tombstone as an account.
        Assert.False((await host.Accounts(accounts => accounts.GetOwnAccountAsync(CancellationToken.None))).Succeeded);
        Assert.False((await host.ReadPreferencesAsync(accountId)).Succeeded);
        Assert.False((await host.ReadConsentAsync(accountId)).Succeeded);
        Assert.False((await host.RequestExportAsync(accountId)).Succeeded);
        Assert.False((await host.DeleteAccountAsync(accountId)).Succeeded);
    }

    [Fact]
    public async Task The_address_is_free_again_and_signing_up_with_it_makes_a_new_account()
    {
        var accountId = await FurnishedAccountAsync("sam@example.com");
        Assert.True((await host.DeleteAccountAsync(accountId)).Succeeded);

        var reused = await host.ConfirmedAccountAsync("sam@example.com", name: "Sam again");

        // A new account with a new id: an erased id is never issued to another person, and the person who signs
        // up with the address is not the one who left.
        Assert.NotEqual(accountId, reused);
        Assert.True((await host.SignInAsync("sam@example.com")).Succeeded);
        Assert.Equal((0, 0, 0, 0), await RowsAsync(reused));
    }

    [Fact]
    public async Task A_second_account_may_be_deleted_too()
    {
        var sam = await FurnishedAccountAsync("sam@example.com");
        var ada = await FurnishedAccountAsync("ada@example.com");

        Assert.True((await host.DeleteAccountAsync(sam)).Succeeded);

        // Two tombstones, both with no user name and no address: the unique indexes on those columns are filtered,
        // so the second deletion is not refused by the first (RP.0.6's loose end).
        Assert.True((await host.DeleteAccountAsync(ada)).Succeeded);
        Assert.Equal(2, await host.Host.QueryAsync(context =>
            context.Accounts.CountAsync(account => account.DeletedAt != null)));
    }

    [Fact]
    public async Task Deleting_one_account_leaves_the_other_untouched()
    {
        var sam = await FurnishedAccountAsync("sam@example.com");
        var ada = await FurnishedAccountAsync("ada@example.com");

        Assert.True((await host.DeleteAccountAsync(sam)).Succeeded);

        Assert.Equal((1, 3, 1, 1), await RowsAsync(ada));
        Assert.True((await host.ReadPreferencesAsync(ada)).Succeeded);
        Assert.True((await host.ReadConsentAsync(ada)).Succeeded);
        Assert.True((await host.SignInAsync("ada@example.com")).Succeeded);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not the password")]
    public async Task Without_the_accounts_own_password_nothing_is_erased(string? password)
    {
        var accountId = await FurnishedAccountAsync("sam@example.com");

        var refused = await host.DeleteAccountAsync(accountId, password);

        Assert.False(refused.Succeeded);
        Assert.Equal(DataRightsErrorCodes.DeletionInvalid, refused.Error.Code);
        Assert.Contains("currentPassword", refused.Error.FieldErrors);
        Assert.Equal((1, 3, 1, 1), await RowsAsync(accountId));
        Assert.True((await host.SignInAsync("sam@example.com")).Succeeded);
    }

    [Fact]
    public async Task Wrong_passwords_count_toward_lockout_so_an_open_session_cannot_be_used_to_guess_one()
    {
        var accountId = await FurnishedAccountAsync("sam@example.com");

        for (var attempt = 0; attempt < AccountPolicy.MaxFailedSignInAttempts; attempt++)
        {
            Assert.False((await host.DeleteAccountAsync(accountId, "not the password")).Succeeded);
        }

        // Locked: the right password is refused too, and the account is still there.
        Assert.False((await host.DeleteAccountAsync(accountId)).Succeeded);
        Assert.False((await host.SignInAsync("sam@example.com")).Succeeded);
        Assert.Equal((1, 3, 1, 1), await RowsAsync(accountId));
    }

    [Fact]
    public async Task The_person_is_told_at_the_address_the_account_had()
    {
        var accountId = await FurnishedAccountAsync("sam@example.com");

        Assert.True((await host.DeleteAccountAsync(accountId)).Succeeded);

        var notice = host.Messages.Last(AccountMessageKind.AccountDeleted, "sam@example.com");
        Assert.Equal(accountId, notice.AccountId);
        Assert.Null(notice.Token);
    }

    [Fact]
    public async Task A_mail_server_that_is_down_does_not_undo_the_deletion()
    {
        var accountId = await FurnishedAccountAsync("sam@example.com");
        host.Messages.Refuse = true;

        var deleted = await host.DeleteAccountAsync(accountId);

        // The person asked, and has been told it is final: an email nobody could send must not bring it back.
        Assert.True(deleted.Succeeded);
        Assert.Equal((0, 0, 0, 0), await RowsAsync(accountId));
        Assert.Equal(0, host.Messages.Count(AccountMessageKind.AccountDeleted, "sam@example.com"));
    }

    [Fact]
    public async Task Nothing_is_published_about_the_deletion_yet()
    {
        var accountId = await FurnishedAccountAsync("sam@example.com");

        Assert.True((await host.DeleteAccountAsync(accountId)).Succeeded);

        // AccountDeletionRequested belongs to the choreography in .claude/rules/tenancy.md, and there is no
        // service to choreograph with: the emulator refuses a topic with no subscription (PC-18). The first
        // service that stores account data adds the event, its subscription and this expectation's opposite.
        Assert.Empty(await host.Host.OutboxAsync());
    }

    [Fact]
    public async Task A_caller_that_is_not_a_signed_in_person_deletes_nothing()
    {
        var accountId = await FurnishedAccountAsync("sam@example.com");

        host.Caller.Service("search", onBehalfOf: accountId);
        var asService = await host.DataRights(dataRights =>
            dataRights.DeleteOwnAccountAsync(new DeleteAccountViewModel(IdentityHost.Password), CancellationToken.None));

        Assert.False(asService.Succeeded);
        Assert.Equal("account.not_found", asService.Error.Code);
        Assert.Equal((1, 3, 1, 1), await RowsAsync(accountId));
    }
}
