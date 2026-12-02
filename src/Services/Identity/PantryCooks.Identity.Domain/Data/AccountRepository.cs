using System.Buffers.Text;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PantryCooks.Identity.Domain.Managers.Accounts;

namespace PantryCooks.Identity.Domain.Data;

/// <summary>
/// Accounts through ASP.NET Core Identity's <see cref="UserManager{TUser}"/>, which owns hashing, lockout, the
/// security stamp and the token providers. Copied from CreatorPantry's <c>UserRepository</c>, keyed by
/// <see cref="Guid"/>. Logs carry the account id and never an email address, password or token.
/// </summary>
internal interface IAccountRepository
{
    Task<AccountCreationResult> CreateAsync(NewAccount account, string password, CancellationToken cancellationToken);

    Task<AccountRecord?> FindByEmailAsync(string email, CancellationToken cancellationToken);

    Task<SessionAccountRecord?> FindSessionAccountAsync(Guid accountId, CancellationToken cancellationToken);

    Task<string> GenerateEmailConfirmationTokenAsync(Guid accountId, CancellationToken cancellationToken);

    Task<EmailConfirmationStatus> ConfirmEmailAsync(Guid accountId, string encodedToken, CancellationToken cancellationToken);

    Task<string> GeneratePasswordResetTokenAsync(Guid accountId, CancellationToken cancellationToken);

    Task<PasswordUpdateResult> ResetPasswordAsync(Guid accountId, string encodedToken, string newPassword, CancellationToken cancellationToken);

    Task<PasswordUpdateResult> ChangePasswordAsync(Guid accountId, string currentPassword, string newPassword, CancellationToken cancellationToken);

    Task<CredentialCheckResult> CheckCredentialsAsync(string email, string password, CancellationToken cancellationToken);

    /// <summary>
    /// Whether this is the signed-in account's own password, for an operation that needs proof the person at the
    /// keyboard owns it (deleting the account). A wrong one counts toward lockout, exactly as a password change's
    /// does, so a session left open on someone else's screen cannot be used to guess it.
    /// </summary>
    Task<bool> CheckOwnPasswordAsync(Guid accountId, string password, CancellationToken cancellationToken);

    /// <summary>
    /// Records that a link of this kind is being sent now, unless one was sent within <paramref name="cooldown"/>;
    /// false when it was, and nothing should be sent.
    /// </summary>
    Task<bool> TryReserveLinkAsync(Guid accountId, LinkKind kind, DateTimeOffset now, TimeSpan cooldown, CancellationToken cancellationToken);

    /// <summary>Gives back a reservation whose email could not be sent, so the person can ask again at once.</summary>
    Task ReleaseLinkAsync(Guid accountId, LinkKind kind, CancellationToken cancellationToken);
}

internal enum LinkKind
{
    Confirmation,
    Reset,
}

internal sealed class AccountRepository(UserManager<Account> accounts, ILogger<AccountRepository> logger) : IAccountRepository
{
    private static readonly string[] DuplicateCodes =
        [nameof(IdentityErrorDescriber.DuplicateUserName), nameof(IdentityErrorDescriber.DuplicateEmail)];

    public async Task<AccountCreationResult> CreateAsync(NewAccount account, string password, CancellationToken cancellationToken)
    {
        // UserManager takes no cancellation token; stop before the write starts instead.
        cancellationToken.ThrowIfCancellationRequested();

        var entity = new Account
        {
            Id = account.AccountId,
            UserName = account.Email,
            Email = account.Email,
            DisplayName = account.DisplayName,
            CreatedAt = account.CreatedAt,
        };

        IdentityResult result;
        try
        {
            // Identity validates the password before the user, so a duplicate address is only ever reported for a
            // password that would otherwise have been accepted.
            result = await accounts.CreateAsync(entity, password).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // A registration racing this one for the same address won the unique index.
            if (await accounts.FindByEmailAsync(account.Email).ConfigureAwait(false) is null)
            {
                throw;
            }

            logger.LogInformation("Registration lost a race with an existing account.");
            return AccountCreationResult.Duplicate;
        }

        if (result.Succeeded)
        {
            logger.LogInformation("Created account {AccountId}.", entity.Id);
            return AccountCreationResult.Created;
        }

        if (result.Errors.Any(error => DuplicateCodes.Contains(error.Code)))
        {
            logger.LogInformation("Registration asked for an address that already has an account.");
            return AccountCreationResult.Duplicate;
        }

        var passwordErrors = PasswordErrors(result);
        return passwordErrors.Count > 0
            ? new AccountCreationResult(AccountCreationStatus.InvalidPassword, passwordErrors)
            : new AccountCreationResult(AccountCreationStatus.InvalidEmail, [.. result.Errors.Select(error => error.Description)]);
    }

    public async Task<AccountRecord?> FindByEmailAsync(string email, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var account = (await accounts.FindByEmailAsync(email).ConfigureAwait(false)).Living();
        return account is null ? null : new AccountRecord(account.Id, account.Email!, account.DisplayName, account.EmailConfirmed);
    }

    public async Task<SessionAccountRecord?> FindSessionAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var account = (await accounts.FindByIdAsync(accountId.ToString()).ConfigureAwait(false)).Living();
        return account is null ? null : await ToSessionAccountAsync(account).ConfigureAwait(false);
    }

    public async Task<string> GenerateEmailConfirmationTokenAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var account = await RequireAsync(accountId, cancellationToken).ConfigureAwait(false);
        return Encode(await accounts.GenerateEmailConfirmationTokenAsync(account).ConfigureAwait(false));
    }

    public async Task<EmailConfirmationStatus> ConfirmEmailAsync(Guid accountId, string encodedToken, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var account = (await accounts.FindByIdAsync(accountId.ToString()).ConfigureAwait(false)).Living();
        if (account is null)
        {
            return EmailConfirmationStatus.NotFound;
        }

        if (!TryDecode(encodedToken, out var token))
        {
            return EmailConfirmationStatus.InvalidToken;
        }

        var result = await accounts.ConfirmEmailAsync(account, token).ConfigureAwait(false);
        if (result.Succeeded)
        {
            logger.LogInformation("Email confirmed for account {AccountId}.", account.Id);
            return EmailConfirmationStatus.Succeeded;
        }

        logger.LogInformation("Email confirmation refused for account {AccountId}: {ErrorCodes}.",
            account.Id, string.Join(",", result.Errors.Select(error => error.Code)));
        return EmailConfirmationStatus.InvalidToken;
    }

    public async Task<string> GeneratePasswordResetTokenAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var account = await RequireAsync(accountId, cancellationToken).ConfigureAwait(false);
        return Encode(await accounts.GeneratePasswordResetTokenAsync(account).ConfigureAwait(false));
    }

    public async Task<PasswordUpdateResult> ResetPasswordAsync(
        Guid accountId, string encodedToken, string newPassword, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var account = (await accounts.FindByIdAsync(accountId.ToString()).ConfigureAwait(false)).Living();
        if (account is null)
        {
            return PasswordUpdateResult.Of(PasswordUpdateStatus.NotFound);
        }

        if (!TryDecode(encodedToken, out var token))
        {
            return PasswordUpdateResult.Of(PasswordUpdateStatus.InvalidToken);
        }

        // Identity checks the token before the new password. Success rotates the security stamp, which spends this
        // token and every other one outstanding, and ends every session signed in under the old stamp.
        var result = await accounts.ResetPasswordAsync(account, token, newPassword).ConfigureAwait(false);
        if (result.Succeeded)
        {
            // A reset proves the person reads the address, and a locked account is unlocked by it.
            await accounts.SetLockoutEndDateAsync(account, null).ConfigureAwait(false);
            await accounts.ResetAccessFailedCountAsync(account).ConfigureAwait(false);
            logger.LogInformation("Password reset for account {AccountId}.", account.Id);
            return PasswordUpdateResult.Of(PasswordUpdateStatus.Succeeded);
        }

        var passwordErrors = PasswordErrors(result);
        if (passwordErrors.Count > 0)
        {
            return new PasswordUpdateResult(PasswordUpdateStatus.InvalidPassword, passwordErrors);
        }

        logger.LogInformation("Password reset refused for account {AccountId}: {ErrorCodes}.",
            account.Id, string.Join(",", result.Errors.Select(error => error.Code)));
        return PasswordUpdateResult.Of(PasswordUpdateStatus.InvalidToken);
    }

    public async Task<PasswordUpdateResult> ChangePasswordAsync(
        Guid accountId, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var account = (await accounts.FindByIdAsync(accountId.ToString()).ConfigureAwait(false)).Living();
        if (account is null)
        {
            return PasswordUpdateResult.Of(PasswordUpdateStatus.NotFound);
        }

        // A wrong current password counts toward lockout like a wrong sign-in (RP.0.5 review), so a session left open
        // cannot be used to guess it; a locked account gets the same answer as a wrong password.
        if (await accounts.IsLockedOutAsync(account).ConfigureAwait(false))
        {
            accounts.PasswordHasher.VerifyHashedPassword(account, account.PasswordHash ?? string.Empty, currentPassword);
            return PasswordUpdateResult.Of(PasswordUpdateStatus.IncorrectCurrentPassword);
        }

        var result = await accounts.ChangePasswordAsync(account, currentPassword, newPassword).ConfigureAwait(false);
        if (result.Succeeded)
        {
            logger.LogInformation("Password changed for account {AccountId}.", account.Id);
            return PasswordUpdateResult.Of(PasswordUpdateStatus.Succeeded);
        }

        if (result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.PasswordMismatch)))
        {
            await accounts.AccessFailedAsync(account).ConfigureAwait(false);
            return PasswordUpdateResult.Of(PasswordUpdateStatus.IncorrectCurrentPassword);
        }

        var passwordErrors = PasswordErrors(result);
        if (passwordErrors.Count > 0)
        {
            return new PasswordUpdateResult(PasswordUpdateStatus.InvalidPassword, passwordErrors);
        }

        throw new InvalidOperationException(
            $"Password change failed: {string.Join(",", result.Errors.Select(error => error.Code))}.");
    }

    public async Task<CredentialCheckResult> CheckCredentialsAsync(string email, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var account = (await accounts.FindByEmailAsync(email).ConfigureAwait(false)).Living();
        if (account is null)
        {
            // Spend a hash so an unknown address takes as long as a wrong password.
            accounts.PasswordHasher.HashPassword(new Account(), password);
            return CredentialCheckResult.Of(CredentialCheckStatus.Invalid);
        }

        if (await accounts.IsLockedOutAsync(account).ConfigureAwait(false))
        {
            // The same cost as a real check, and no lockout side effect.
            accounts.PasswordHasher.VerifyHashedPassword(account, account.PasswordHash ?? string.Empty, password);
            logger.LogInformation("Sign-in refused for locked account {AccountId}.", account.Id);
            return CredentialCheckResult.Of(CredentialCheckStatus.LockedOut);
        }

        if (!await accounts.CheckPasswordAsync(account, password).ConfigureAwait(false))
        {
            await accounts.AccessFailedAsync(account).ConfigureAwait(false);
            logger.LogInformation("Wrong password for account {AccountId}.", account.Id);
            return CredentialCheckResult.Of(CredentialCheckStatus.Invalid);
        }

        if (await accounts.GetAccessFailedCountAsync(account).ConfigureAwait(false) > 0)
        {
            await accounts.ResetAccessFailedCountAsync(account).ConfigureAwait(false);
        }

        if (!account.EmailConfirmed)
        {
            return CredentialCheckResult.Of(CredentialCheckStatus.EmailUnconfirmed);
        }

        logger.LogInformation("Verified credentials for account {AccountId}.", account.Id);
        return new CredentialCheckResult(CredentialCheckStatus.Succeeded, await ToSessionAccountAsync(account).ConfigureAwait(false));
    }

    public async Task<bool> CheckOwnPasswordAsync(Guid accountId, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var account = (await accounts.FindByIdAsync(accountId.ToString()).ConfigureAwait(false)).Living();
        if (account is null)
        {
            return false;
        }

        if (await accounts.IsLockedOutAsync(account).ConfigureAwait(false))
        {
            // The same cost as a real check, and no lockout side effect.
            accounts.PasswordHasher.VerifyHashedPassword(account, account.PasswordHash ?? string.Empty, password);
            logger.LogInformation("Password re-check refused for locked account {AccountId}.", account.Id);
            return false;
        }

        if (!await accounts.CheckPasswordAsync(account, password).ConfigureAwait(false))
        {
            await accounts.AccessFailedAsync(account).ConfigureAwait(false);
            logger.LogInformation("Wrong password re-check for account {AccountId}.", account.Id);
            return false;
        }

        if (await accounts.GetAccessFailedCountAsync(account).ConfigureAwait(false) > 0)
        {
            await accounts.ResetAccessFailedCountAsync(account).ConfigureAwait(false);
        }

        return true;
    }

    public async Task<bool> TryReserveLinkAsync(
        Guid accountId, LinkKind kind, DateTimeOffset now, TimeSpan cooldown, CancellationToken cancellationToken)
    {
        var account = await RequireAsync(accountId, cancellationToken).ConfigureAwait(false);
        var last = kind == LinkKind.Confirmation ? account.ConfirmationLinkSentAt : account.ResetLinkSentAt;
        if (last is { } sent && now - sent < cooldown)
        {
            logger.LogInformation("{Kind} link for account {AccountId} not sent: one went out within the cooldown.", kind, account.Id);
            return false;
        }

        SetLinkSentAt(account, kind, now);

        // The account's concurrency stamp makes two requests racing for one reservation one success and one failure,
        // which is the answer the cooldown wants.
        return (await accounts.UpdateAsync(account).ConfigureAwait(false)).Succeeded;
    }

    public async Task ReleaseLinkAsync(Guid accountId, LinkKind kind, CancellationToken cancellationToken)
    {
        var account = await RequireAsync(accountId, cancellationToken).ConfigureAwait(false);
        SetLinkSentAt(account, kind, null);
        await accounts.UpdateAsync(account).ConfigureAwait(false);
    }

    private static void SetLinkSentAt(Account account, LinkKind kind, DateTimeOffset? at)
    {
        if (kind == LinkKind.Confirmation)
        {
            account.ConfirmationLinkSentAt = at;
        }
        else
        {
            account.ResetLinkSentAt = at;
        }
    }

    private async Task<SessionAccountRecord> ToSessionAccountAsync(Account account) =>
        new(account.Id,
            account.Email!,
            account.DisplayName,
            [.. (await accounts.GetRolesAsync(account).ConfigureAwait(false)).Order(StringComparer.Ordinal)],
            await accounts.GetSecurityStampAsync(account).ConfigureAwait(false),
            CanSignIn: account.EmailConfirmed && !await accounts.IsLockedOutAsync(account).ConfigureAwait(false));

    private async Task<Account> RequireAsync(Guid accountId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return (await accounts.FindByIdAsync(accountId.ToString()).ConfigureAwait(false)).Living()
            ?? throw new InvalidOperationException($"Account {accountId} does not exist.");
    }

    /// <summary>Identity's tokens are standard Base64; a link carries them URL-safe.</summary>
    private static string Encode(string token) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(token));

    private static bool TryDecode(string encodedToken, out string token)
    {
        token = string.Empty;
        if (string.IsNullOrEmpty(encodedToken) || !Base64Url.IsValid(encodedToken))
        {
            return false;
        }

        token = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(encodedToken));
        return true;
    }

    private static List<string> PasswordErrors(IdentityResult result) =>
        [.. result.Errors
            .Where(error => error.Code.StartsWith("Password", StringComparison.Ordinal)
                && error.Code != nameof(IdentityErrorDescriber.PasswordMismatch))
            .Select(error => error.Description)];
}
