using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain.Gateways;
using PantryCooks.Identity.Domain.Managers.Accounts;

namespace PantryCooks.Identity.Domain.Data;

/// <summary>
/// Composes the account repository and the email gateway. Identity's <c>UserManager</c> commits each change itself,
/// and an email follows the change it is about: an email that cannot be sent never undoes it. Creating an account is
/// the one change made inside a transaction of this layer's own, because other services are told of it (RP.5.1).
/// </summary>
internal interface IAccountDataLayer
{
    /// <summary>
    /// Creates the account and, in the same transaction, publishes <c>Identity.AccountRegistered.v1</c>. An account
    /// that was not created announces nothing.
    /// </summary>
    Task<AccountCreationResult> CreateAsync(NewAccount account, string password, CancellationToken cancellationToken);

    Task<AccountRecord?> FindByEmailAsync(string email, CancellationToken cancellationToken);

    Task<SessionAccountRecord?> FindSessionAccountAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Makes a confirmation token and emails the link, unless one went out within the cooldown. False when nothing
    /// was sent.
    /// </summary>
    Task<bool> SendEmailConfirmationAsync(AccountRecord account, CancellationToken cancellationToken);

    /// <summary>Makes a reset token and emails the link, unless one went out within the cooldown. False when nothing was sent.</summary>
    Task<bool> SendPasswordResetAsync(AccountRecord account, CancellationToken cancellationToken);

    Task<bool> SendPasswordChangedNoticeAsync(AccountRecord account, CancellationToken cancellationToken);

    Task<EmailConfirmationStatus> ConfirmEmailAsync(Guid accountId, string token, CancellationToken cancellationToken);

    Task<PasswordUpdateResult> ResetPasswordAsync(Guid accountId, string token, string newPassword, CancellationToken cancellationToken);

    Task<PasswordUpdateResult> ChangePasswordAsync(Guid accountId, string currentPassword, string newPassword, CancellationToken cancellationToken);

    Task<CredentialCheckResult> CheckCredentialsAsync(string email, string password, CancellationToken cancellationToken);
}

internal sealed class AccountDataLayer(
    IdentityDbContext context,
    IAccountRepository accounts,
    IAccountMessageGateway messages,
    IIdentityTransactions transactions,
    IOutbox outbox,
    IClock clock) : IAccountDataLayer
{
    public async Task<AccountCreationResult> CreateAsync(NewAccount account, string password, CancellationToken cancellationToken)
    {
        var created = AccountCreationResult.Duplicate;
        await transactions.RunAsync(async ct =>
        {
            created = await accounts.CreateAsync(account, password, ct).ConfigureAwait(false);
            if (created.Status is not AccountCreationStatus.Created)
            {
                return false;
            }

            outbox.Enqueue(new AccountRegisteredV1(account.AccountId.ToString(), account.CreatedAt));
            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return created;
    }

    public Task<AccountRecord?> FindByEmailAsync(string email, CancellationToken cancellationToken) =>
        accounts.FindByEmailAsync(email, cancellationToken);

    public Task<SessionAccountRecord?> FindSessionAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        accounts.FindSessionAccountAsync(accountId, cancellationToken);

    public Task<bool> SendEmailConfirmationAsync(AccountRecord account, CancellationToken cancellationToken) =>
        SendLinkAsync(account.AccountId, LinkKind.Confirmation, async () => AccountMessage.EmailConfirmation(
            account.AccountId, account.Email, account.DisplayName,
            await accounts.GenerateEmailConfirmationTokenAsync(account.AccountId, cancellationToken).ConfigureAwait(false)),
            cancellationToken);

    public Task<bool> SendPasswordResetAsync(AccountRecord account, CancellationToken cancellationToken) =>
        SendLinkAsync(account.AccountId, LinkKind.Reset, async () => AccountMessage.PasswordReset(
            account.AccountId, account.Email, account.DisplayName,
            await accounts.GeneratePasswordResetTokenAsync(account.AccountId, cancellationToken).ConfigureAwait(false)),
            cancellationToken);

    /// <summary>Reserves the cooldown, then sends; a message that could not be accepted gives the reservation back.</summary>
    private async Task<bool> SendLinkAsync(
        Guid accountId, LinkKind kind, Func<Task<AccountMessage>> compose, CancellationToken cancellationToken)
    {
        if (!await accounts.TryReserveLinkAsync(accountId, kind, clock.UtcNow, AccountPolicy.LinkCooldown, cancellationToken)
            .ConfigureAwait(false))
        {
            return false;
        }

        // The token is made after the reservation: a reset token is bound to the security stamp, which the
        // reservation's update does not change.
        if (await messages.SendAsync(await compose().ConfigureAwait(false), cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        await accounts.ReleaseLinkAsync(accountId, kind, cancellationToken).ConfigureAwait(false);
        return false;
    }

    public Task<bool> SendPasswordChangedNoticeAsync(AccountRecord account, CancellationToken cancellationToken) =>
        messages.SendAsync(AccountMessage.PasswordChanged(account.AccountId, account.Email, account.DisplayName), cancellationToken);

    public Task<EmailConfirmationStatus> ConfirmEmailAsync(Guid accountId, string token, CancellationToken cancellationToken) =>
        accounts.ConfirmEmailAsync(accountId, token, cancellationToken);

    public Task<PasswordUpdateResult> ResetPasswordAsync(
        Guid accountId, string token, string newPassword, CancellationToken cancellationToken) =>
        accounts.ResetPasswordAsync(accountId, token, newPassword, cancellationToken);

    public Task<PasswordUpdateResult> ChangePasswordAsync(
        Guid accountId, string currentPassword, string newPassword, CancellationToken cancellationToken) =>
        accounts.ChangePasswordAsync(accountId, currentPassword, newPassword, cancellationToken);

    public Task<CredentialCheckResult> CheckCredentialsAsync(string email, string password, CancellationToken cancellationToken) =>
        accounts.CheckCredentialsAsync(email, password, cancellationToken);
}
