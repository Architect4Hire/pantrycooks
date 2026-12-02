using Microsoft.EntityFrameworkCore;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain.Gateways;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Tests.Support;

namespace PantryCooks.Identity.Tests.Accounts;

/// <summary>
/// Sign-up, email confirmation and sign-in (AC-01), through the facades on a real relational database. Every answer
/// that could say whether an address has an account says nothing.
/// </summary>
public sealed class SignUpAndSignInTests : IAsyncLifetime
{
    private IdentityHost identity = null!;

    public async ValueTask InitializeAsync() => identity = await IdentityHost.CreateAsync();

    public ValueTask DisposeAsync() => identity.DisposeAsync();

    [Fact]
    public async Task Signing_up_creates_an_unconfirmed_account_and_emails_it_a_confirmation_link()
    {
        var registered = await identity.RegisterAsync("  sam@example.com ", name: "  Sam  ");

        Assert.Equal(AccountRequestAcceptedServiceModel.PendingConfirmation, registered.Value);
        var link = identity.Messages.Last(AccountMessageKind.EmailConfirmation, "sam@example.com");
        Assert.False(string.IsNullOrEmpty(link.Token));
        Assert.Equal("Sam", link.DisplayName);

        var account = await identity.Host.QueryAsync(context => context.Accounts.SingleAsync());
        Assert.Equal("sam@example.com", account.Email);
        Assert.False(account.EmailConfirmed);
        Assert.Equal(link.AccountId, account.Id);
        Assert.NotEqual(IdentityHost.Password, account.PasswordHash);
    }

    [Fact]
    public async Task Signing_up_with_an_address_that_has_an_account_answers_the_same_and_sends_nothing()
    {
        await identity.ConfirmedAccountAsync("sam@example.com");

        var again = await identity.RegisterAsync("SAM@example.com", "a different password");

        Assert.Equal(AccountRequestAcceptedServiceModel.PendingConfirmation, again.Value);
        Assert.Equal(1, identity.Messages.Count(AccountMessageKind.EmailConfirmation, "sam@example.com"));
        Assert.Equal(1, await identity.Host.QueryAsync(context => context.Accounts.CountAsync()));
    }

    [Theory]
    [InlineData("not-an-address", IdentityHost.Password, "Sam", "email")]
    [InlineData("", IdentityHost.Password, "Sam", "email")]
    [InlineData("sam@example.com", "too short", "Sam", "password")]
    [InlineData("sam@example.com", IdentityHost.Password, "   ", "displayName")]
    public async Task A_sign_up_that_is_not_valid_says_which_field_and_creates_nothing(
        string email, string password, string name, string field)
    {
        var refused = await identity.RegisterAsync(email, password, name);

        Assert.Equal(AccountErrorCodes.RegistrationInvalid, refused.Error!.Code);
        Assert.True(refused.Error.FieldErrors.ContainsKey(field));
        Assert.Empty(identity.Messages.Sent);
        Assert.Equal(0, await identity.Host.QueryAsync(context => context.Accounts.CountAsync()));
    }

    [Fact]
    public async Task A_password_longer_than_the_limit_is_refused()
    {
        var refused = await identity.RegisterAsync("sam@example.com", new string('x', AccountPolicy.PasswordMaxLength + 1));

        Assert.Equal(AccountErrorCodes.RegistrationInvalid, refused.Error!.Code);
        Assert.True(refused.Error.FieldErrors.ContainsKey("password"));
    }

    [Fact]
    public async Task A_mail_server_that_is_down_does_not_fail_sign_up_and_another_link_can_be_asked_for()
    {
        identity.Messages.Refuse = true;
        Assert.True((await identity.RegisterAsync("sam@example.com")).Succeeded);
        Assert.Empty(identity.Messages.Sent);

        identity.Messages.Refuse = false;
        var resent = await identity.Accounts(accounts =>
            accounts.ResendConfirmationAsync(new AccountEmailViewModel("sam@example.com"), CancellationToken.None));

        Assert.Equal(AccountRequestAcceptedServiceModel.ConfirmationRequested, resent.Value);
        Assert.True((await identity.ConfirmAsync("sam@example.com")).Succeeded);
    }

    [Fact]
    public async Task Another_confirmation_link_goes_only_to_an_unconfirmed_account_and_the_answer_is_always_the_same()
    {
        await identity.ConfirmedAccountAsync("confirmed@example.com");

        foreach (var email in new[] { "confirmed@example.com", "nobody@example.com" })
        {
            var answer = await identity.Accounts(accounts =>
                accounts.ResendConfirmationAsync(new AccountEmailViewModel(email), CancellationToken.None));
            Assert.Equal(AccountRequestAcceptedServiceModel.ConfirmationRequested, answer.Value);
        }

        Assert.Equal(1, identity.Messages.Count(AccountMessageKind.EmailConfirmation, "confirmed@example.com"));
        Assert.Equal(0, identity.Messages.Count(AccountMessageKind.EmailConfirmation, "nobody@example.com"));
    }

    [Fact]
    public async Task A_confirmed_account_signs_in_with_its_password_and_gets_its_session_account()
    {
        var accountId = await identity.ConfirmedAccountAsync("sam@example.com", name: "Sam");

        var session = await identity.SignInAsync("Sam@Example.com");

        Assert.True(session.Succeeded);
        Assert.Equal(accountId, session.Value.AccountId);
        Assert.Equal("Sam", session.Value.DisplayName);
        Assert.Empty(session.Value.Roles);
        Assert.False(string.IsNullOrEmpty(session.Value.SecurityStamp));
    }

    [Fact]
    public async Task An_unknown_address_and_a_wrong_password_get_one_answer()
    {
        await identity.ConfirmedAccountAsync("sam@example.com");

        var unknown = await identity.SignInAsync("nobody@example.com");
        var wrong = await identity.SignInAsync("sam@example.com", "not the password at all");

        Assert.Equal(AccountErrorCodes.SignInFailed, unknown.Error!.Code);
        Assert.Equal(unknown.Error, wrong.Error);
    }

    [Fact]
    public async Task An_unconfirmed_address_is_said_only_after_the_right_password()
    {
        await identity.RegisterAsync("sam@example.com");

        Assert.Equal(AccountErrorCodes.SignInFailed, (await identity.SignInAsync("sam@example.com", "a wrong password!")).Error!.Code);
        Assert.Equal(AccountErrorCodes.SignInEmailUnconfirmed, (await identity.SignInAsync("sam@example.com")).Error!.Code);
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_and_the_right_one_then_gets_the_same_answer()
    {
        await identity.ConfirmedAccountAsync("sam@example.com");

        for (var attempt = 0; attempt < AccountPolicy.MaxFailedSignInAttempts; attempt++)
        {
            await identity.SignInAsync("sam@example.com", "not the password at all");
        }

        var locked = await identity.SignInAsync("sam@example.com");

        Assert.Equal(AccountErrorCodes.SignInFailed, locked.Error!.Code);
    }

    [Fact]
    public async Task A_confirmation_link_with_the_wrong_token_or_for_another_address_is_refused_alike()
    {
        await identity.RegisterAsync("sam@example.com");
        await identity.RegisterAsync("alex@example.com");
        var samsToken = identity.Messages.Last(AccountMessageKind.EmailConfirmation, "sam@example.com").Token;

        var wrongToken = await identity.ConfirmAsync("sam@example.com", "bm90LWEtdG9rZW4");
        var notBase64 = await identity.ConfirmAsync("sam@example.com", "not a token!");
        var someoneElses = await identity.ConfirmAsync("alex@example.com", samsToken);
        var unknown = await identity.ConfirmAsync("nobody@example.com", samsToken);

        foreach (var refused in new[] { wrongToken, notBase64, someoneElses, unknown })
        {
            Assert.Equal(AccountErrorCodes.EmailConfirmationInvalidToken, refused.Error!.Code);
        }

        Assert.Equal(AccountErrorCodes.SignInEmailUnconfirmed, (await identity.SignInAsync("alex@example.com")).Error!.Code);
    }

    [Fact]
    public async Task A_session_check_returns_the_account_while_its_stamp_holds_and_its_roles_as_they_are_now()
    {
        var accountId = await identity.ConfirmedAccountAsync("sam@example.com");
        var session = (await identity.SignInAsync("sam@example.com")).Value!;

        await identity.GrantRoleAsync(accountId, PlatformRoles.Moderator);
        var checkedNow = await identity.ValidateAsync(session);

        Assert.True(checkedNow.Succeeded);
        Assert.Equal([PlatformRoles.Moderator], checkedNow.Value.Roles);
    }

    [Fact]
    public async Task A_session_with_a_stamp_that_is_not_the_accounts_is_refused()
    {
        await identity.ConfirmedAccountAsync("sam@example.com");
        var session = (await identity.SignInAsync("sam@example.com")).Value!;

        var forged = await identity.ValidateAsync(session with { SecurityStamp = "not-the-stamp" });
        var noAccount = await identity.ValidateAsync(session with { AccountId = Guid.NewGuid() });

        Assert.Equal(AccountErrorCodes.SessionInvalid, forged.Error!.Code);
        Assert.Equal(AccountErrorCodes.SessionInvalid, noAccount.Error!.Code);
    }

    [Fact]
    public async Task Only_the_gateway_may_check_a_password_or_a_session()
    {
        await identity.ConfirmedAccountAsync("sam@example.com");
        var session = (await identity.SignInAsync("sam@example.com")).Value!;
        var request = new VerifyCredentialsRequest("sam@example.com", IdentityHost.Password);

        identity.Caller.Service("recipes");
        var anotherService = await identity.Sessions(sessions => sessions.VerifyCredentialsAsync(request, CancellationToken.None));
        identity.Caller.Service(IdentityService.SessionCaller, onBehalfOf: session.AccountId);
        var onBehalfOfSomeone = await identity.Sessions(sessions => sessions.VerifyCredentialsAsync(request, CancellationToken.None));
        identity.Caller.SignedIn(session.AccountId);
        var aUser = await identity.Sessions(sessions =>
            sessions.ValidateSessionAsync(new ValidateSessionRequest(session.AccountId, session.SecurityStamp), CancellationToken.None));

        foreach (var refused in new[] { anotherService, onBehalfOfSomeone, aUser })
        {
            Assert.Equal(AccountErrorCodes.SessionCallerNotFound, refused.Error!.Code);
        }
    }
}

/// <summary>Forgotten and changed passwords: a reset link, a change, and the sessions each one ends.</summary>
public sealed class PasswordTests : IAsyncLifetime
{
    private const string NewPassword = "a brand new passphrase";

    private IdentityHost identity = null!;

    public async ValueTask InitializeAsync() => identity = await IdentityHost.CreateAsync();

    public ValueTask DisposeAsync() => identity.DisposeAsync();

    private Task<BuildingBlocks.Results.OperationResult<AccountRequestAcceptedServiceModel>> RequestResetAsync(string email) =>
        identity.Accounts(accounts => accounts.RequestPasswordResetAsync(new AccountEmailViewModel(email), CancellationToken.None));

    private Task<BuildingBlocks.Results.OperationResult<AccountChangeServiceModel>> ResetAsync(string email, string? token, string password = NewPassword) =>
        identity.Accounts(accounts => accounts.CompletePasswordResetAsync(
            new CompletePasswordResetViewModel(email, token, password), CancellationToken.None));

    [Fact]
    public async Task A_reset_link_goes_only_to_a_confirmed_address_and_the_answer_is_always_the_same()
    {
        await identity.ConfirmedAccountAsync("confirmed@example.com");
        await identity.RegisterAsync("unconfirmed@example.com");

        foreach (var email in new[] { "confirmed@example.com", "unconfirmed@example.com", "nobody@example.com" })
        {
            Assert.Equal(AccountRequestAcceptedServiceModel.ResetRequested, (await RequestResetAsync(email)).Value);
        }

        Assert.Equal(1, identity.Messages.Count(AccountMessageKind.PasswordReset, "confirmed@example.com"));
        Assert.Equal(0, identity.Messages.Count(AccountMessageKind.PasswordReset, "unconfirmed@example.com"));
        Assert.Equal(0, identity.Messages.Count(AccountMessageKind.PasswordReset, "nobody@example.com"));
    }

    [Fact]
    public async Task A_reset_sets_the_new_password_ends_every_session_and_says_so_by_email()
    {
        await identity.ConfirmedAccountAsync("sam@example.com");
        var session = (await identity.SignInAsync("sam@example.com")).Value!;
        await RequestResetAsync("sam@example.com");
        var token = identity.Messages.Last(AccountMessageKind.PasswordReset, "sam@example.com").Token;

        Assert.Equal(AccountChangeServiceModel.PasswordReset, (await ResetAsync("sam@example.com", token)).Value);

        Assert.Equal(AccountErrorCodes.SignInFailed, (await identity.SignInAsync("sam@example.com")).Error!.Code);
        Assert.True((await identity.SignInAsync("sam@example.com", NewPassword)).Succeeded);
        Assert.Equal(AccountErrorCodes.SessionInvalid, (await identity.ValidateAsync(session)).Error!.Code);
        Assert.Equal(1, identity.Messages.Count(AccountMessageKind.PasswordChanged, "sam@example.com"));
    }

    [Fact]
    public async Task A_reset_link_works_once()
    {
        await identity.ConfirmedAccountAsync("sam@example.com");
        await RequestResetAsync("sam@example.com");
        var token = identity.Messages.Last(AccountMessageKind.PasswordReset, "sam@example.com").Token;

        Assert.True((await ResetAsync("sam@example.com", token)).Succeeded);
        var again = await ResetAsync("sam@example.com", token, "yet another passphrase");

        Assert.Equal(AccountErrorCodes.PasswordResetInvalidToken, again.Error!.Code);
        Assert.True((await identity.SignInAsync("sam@example.com", NewPassword)).Succeeded);
    }

    [Fact]
    public async Task A_reset_unlocks_a_locked_account()
    {
        await identity.ConfirmedAccountAsync("sam@example.com");
        for (var attempt = 0; attempt < AccountPolicy.MaxFailedSignInAttempts; attempt++)
        {
            await identity.SignInAsync("sam@example.com", "not the password at all");
        }

        await RequestResetAsync("sam@example.com");
        await ResetAsync("sam@example.com", identity.Messages.Last(AccountMessageKind.PasswordReset, "sam@example.com").Token);

        Assert.True((await identity.SignInAsync("sam@example.com", NewPassword)).Succeeded);
    }

    [Fact]
    public async Task A_new_password_that_is_too_short_is_refused_before_the_token_is_spent()
    {
        await identity.ConfirmedAccountAsync("sam@example.com");
        await RequestResetAsync("sam@example.com");
        var token = identity.Messages.Last(AccountMessageKind.PasswordReset, "sam@example.com").Token;

        var refused = await ResetAsync("sam@example.com", token, "short");

        Assert.Equal(AccountErrorCodes.PasswordResetInvalid, refused.Error!.Code);
        Assert.True(refused.Error.FieldErrors.ContainsKey("newPassword"));
        Assert.True((await ResetAsync("sam@example.com", token)).Succeeded);
    }

    [Fact]
    public async Task A_changed_password_needs_the_current_one_and_ends_every_session()
    {
        var accountId = await identity.ConfirmedAccountAsync("sam@example.com");
        var session = (await identity.SignInAsync("sam@example.com")).Value!;
        identity.Caller.SignedIn(accountId);

        var wrongCurrent = await identity.Accounts(accounts => accounts.ChangePasswordAsync(
            new ChangePasswordViewModel("not my password at all", NewPassword), CancellationToken.None));
        Assert.Equal(AccountErrorCodes.PasswordChangeInvalid, wrongCurrent.Error!.Code);
        Assert.True(wrongCurrent.Error.FieldErrors.ContainsKey("currentPassword"));

        identity.Caller.SignedIn(accountId);
        var changed = await identity.Accounts(accounts => accounts.ChangePasswordAsync(
            new ChangePasswordViewModel(IdentityHost.Password, NewPassword), CancellationToken.None));

        Assert.Equal(AccountChangeServiceModel.PasswordChanged, changed.Value);
        Assert.Equal(AccountErrorCodes.SessionInvalid, (await identity.ValidateAsync(session)).Error!.Code);
        Assert.True((await identity.SignInAsync("sam@example.com", NewPassword)).Succeeded);
        Assert.Equal(1, identity.Messages.Count(AccountMessageKind.PasswordChanged, "sam@example.com"));
    }
}

/// <summary>
/// Two accounts (<c>.claude/rules/tenancy.md</c>, "Required tests"): each reads and changes only its own, and one
/// account's link, password or change never reaches the other.
/// </summary>
public sealed class TwoAccountTests : IAsyncLifetime
{
    private IdentityHost identity = null!;

    public async ValueTask InitializeAsync() => identity = await IdentityHost.CreateAsync();

    public ValueTask DisposeAsync() => identity.DisposeAsync();

    [Fact]
    public async Task Each_account_reads_only_its_own()
    {
        var a = await identity.ConfirmedAccountAsync("a@example.com", name: "Account A");
        var b = await identity.ConfirmedAccountAsync("b@example.com", name: "Account B");

        identity.Caller.SignedIn(a);
        var readByA = await identity.Accounts(accounts => accounts.GetOwnAccountAsync(CancellationToken.None));
        identity.Caller.SignedIn(b);
        var readByB = await identity.Accounts(accounts => accounts.GetOwnAccountAsync(CancellationToken.None));

        Assert.Equal(("a@example.com", "Account A"), (readByA.Value!.Email, readByA.Value.DisplayName));
        Assert.Equal(("b@example.com", "Account B"), (readByB.Value!.Email, readByB.Value.DisplayName));
    }

    [Fact]
    public async Task Without_a_signed_in_account_there_is_no_own_account()
    {
        await identity.ConfirmedAccountAsync("a@example.com");

        identity.Caller.Anonymous();
        var anonymous = await identity.Accounts(accounts => accounts.GetOwnAccountAsync(CancellationToken.None));
        identity.Caller.Service("recipes", onBehalfOf: Guid.NewGuid());
        var aService = await identity.Accounts(accounts => accounts.GetOwnAccountAsync(CancellationToken.None));

        Assert.Equal(AccountErrorCodes.AccountNotFound, anonymous.Error!.Code);
        Assert.Equal(AccountErrorCodes.AccountNotFound, aService.Error!.Code);
    }

    [Fact]
    public async Task Changing_one_accounts_password_leaves_the_others_password_and_session_alone()
    {
        var a = await identity.ConfirmedAccountAsync("a@example.com");
        await identity.ConfirmedAccountAsync("b@example.com");
        var sessionB = (await identity.SignInAsync("b@example.com")).Value!;

        identity.Caller.SignedIn(a);
        await identity.Accounts(accounts => accounts.ChangePasswordAsync(
            new ChangePasswordViewModel(IdentityHost.Password, "a brand new passphrase"), CancellationToken.None));

        Assert.True((await identity.ValidateAsync(sessionB)).Succeeded);
        Assert.True((await identity.SignInAsync("b@example.com")).Succeeded);
    }

    [Fact]
    public async Task One_accounts_reset_link_does_not_reset_the_other()
    {
        await identity.ConfirmedAccountAsync("a@example.com");
        await identity.ConfirmedAccountAsync("b@example.com");
        await identity.Accounts(accounts => accounts.RequestPasswordResetAsync(new AccountEmailViewModel("a@example.com"), CancellationToken.None));
        var aToken = identity.Messages.Last(AccountMessageKind.PasswordReset, "a@example.com").Token;

        var refused = await identity.Accounts(accounts => accounts.CompletePasswordResetAsync(
            new CompletePasswordResetViewModel("b@example.com", aToken, "taken over at last"), CancellationToken.None));

        Assert.Equal(AccountErrorCodes.PasswordResetInvalidToken, refused.Error!.Code);
        Assert.True((await identity.SignInAsync("b@example.com")).Succeeded);
    }
}
