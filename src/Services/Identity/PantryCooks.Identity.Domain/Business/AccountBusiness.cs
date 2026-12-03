using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain.Data;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.Consent;

namespace PantryCooks.Identity.Domain.Business;

/// <summary>
/// The account rules: what a valid sign-up is, which requests send email, and the answers that must not say whether
/// an address has an account (CreatorPantry's <c>AuthBusiness</c>, copied and keyed by account id).
/// </summary>
internal interface IAccountBusiness
{
    Task<OperationResult<AccountRequestAcceptedServiceModel>> RegisterAsync(RegisterAccountViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AccountRequestAcceptedServiceModel>> ResendConfirmationAsync(AccountEmailViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AccountChangeServiceModel>> ConfirmEmailAsync(ConfirmEmailViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AccountRequestAcceptedServiceModel>> RequestPasswordResetAsync(AccountEmailViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AccountChangeServiceModel>> CompletePasswordResetAsync(CompletePasswordResetViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AccountChangeServiceModel>> ChangePasswordAsync(Guid accountId, ChangePasswordViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AccountServiceModel>> GetAccountAsync(Guid accountId, CancellationToken cancellationToken);

    Task<OperationResult<SessionAccount>> VerifyCredentialsAsync(VerifyCredentialsRequest input, CancellationToken cancellationToken);

    Task<OperationResult<SessionAccount>> ValidateSessionAsync(ValidateSessionRequest input, CancellationToken cancellationToken);
}

internal sealed class AccountBusiness(IAccountDataLayer data, IClock clock, ILogger<AccountBusiness> logger) : IAccountBusiness
{
    private const string InvalidRequestMessage = "Check the highlighted fields.";
    private const string InvalidConfirmationMessage = "This confirmation link is invalid or has expired.";
    private const string InvalidResetMessage = "This reset link is invalid or has expired.";

    public async Task<OperationResult<AccountRequestAcceptedServiceModel>> RegisterAsync(
        RegisterAccountViewModel input, CancellationToken cancellationToken)
    {
        var email = input.Email?.Trim() ?? string.Empty;
        var displayName = input.DisplayName?.Trim() ?? string.Empty;
        var password = input.Password ?? string.Empty;

        var errors = new List<(string Field, string Message)>();
        AddEmailError(errors, email);
        AddPasswordError(errors, "password", password);
        AddDisplayNameError(errors, displayName);
        if (errors.Count > 0)
        {
            return Invalid(AccountErrorCodes.RegistrationInvalid, errors);
        }

        var now = clock.UtcNow;
        // The external id is random (version 4), not time-ordered like the AccountId: it will be handed to another
        // Pantry product, and says nothing about when the account was made or which other ids are near it (PC-40).
        var account = new NewAccount(Guid.CreateVersion7(now), Guid.NewGuid(), email, displayName, now);
        var created = await data.CreateAsync(account, password, cancellationToken).ConfigureAwait(false);

        switch (created.Status)
        {
            case AccountCreationStatus.Created:
                // Only a new account is sent a link: a duplicate would send a token for someone else's account.
                if (!await data.SendEmailConfirmationAsync(
                    new AccountRecord(account.AccountId, email, displayName, EmailConfirmed: false), cancellationToken).ConfigureAwait(false))
                {
                    logger.LogWarning("Account {AccountId} was created but its confirmation email was not sent.", account.AccountId);
                }

                return AccountRequestAcceptedServiceModel.PendingConfirmation;

            // The same answer either way: registration never says whether an address already has an account.
            case AccountCreationStatus.Duplicate:
                return AccountRequestAcceptedServiceModel.PendingConfirmation;

            case AccountCreationStatus.InvalidPassword:
                return Invalid(AccountErrorCodes.RegistrationInvalid, created.Errors.Select(error => ("password", error)));

            case AccountCreationStatus.InvalidEmail:
                return Invalid(AccountErrorCodes.RegistrationInvalid, created.Errors.Select(error => ("email", error)));

            default:
                throw new InvalidOperationException($"Unhandled account creation status {created.Status}.");
        }
    }

    public async Task<OperationResult<AccountRequestAcceptedServiceModel>> ResendConfirmationAsync(
        AccountEmailViewModel input, CancellationToken cancellationToken)
    {
        var email = input.Email?.Trim() ?? string.Empty;
        if (EmailError(email) is { } error)
        {
            return Invalid(AccountErrorCodes.EmailRequestInvalid, [("email", error)]);
        }

        // Only an unconfirmed account is sent another link; everyone gets the same answer.
        if (await data.FindByEmailAsync(email, cancellationToken).ConfigureAwait(false) is { EmailConfirmed: false } account)
        {
            await data.SendEmailConfirmationAsync(account, cancellationToken).ConfigureAwait(false);
        }

        return AccountRequestAcceptedServiceModel.ConfirmationRequested;
    }

    public async Task<OperationResult<AccountChangeServiceModel>> ConfirmEmailAsync(
        ConfirmEmailViewModel input, CancellationToken cancellationToken)
    {
        var account = await FindForTokenAsync(input.Email, cancellationToken).ConfigureAwait(false);
        if (account is null || string.IsNullOrEmpty(input.Token))
        {
            return OperationError.Of(AccountErrorCodes.EmailConfirmationInvalidToken, InvalidConfirmationMessage);
        }

        return await data.ConfirmEmailAsync(account.AccountId, input.Token, cancellationToken).ConfigureAwait(false) switch
        {
            EmailConfirmationStatus.Succeeded => AccountChangeServiceModel.EmailConfirmed,
            _ => OperationError.Of(AccountErrorCodes.EmailConfirmationInvalidToken, InvalidConfirmationMessage),
        };
    }

    public async Task<OperationResult<AccountRequestAcceptedServiceModel>> RequestPasswordResetAsync(
        AccountEmailViewModel input, CancellationToken cancellationToken)
    {
        var email = input.Email?.Trim() ?? string.Empty;
        if (EmailError(email) is { } error)
        {
            return Invalid(AccountErrorCodes.EmailRequestInvalid, [("email", error)]);
        }

        // Only a confirmed address is sent a reset link; everyone gets the same answer.
        if (await data.FindByEmailAsync(email, cancellationToken).ConfigureAwait(false) is { EmailConfirmed: true } account)
        {
            await data.SendPasswordResetAsync(account, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            logger.LogInformation("Password reset asked for an unknown or unconfirmed address; nothing sent.");
        }

        return AccountRequestAcceptedServiceModel.ResetRequested;
    }

    public async Task<OperationResult<AccountChangeServiceModel>> CompletePasswordResetAsync(
        CompletePasswordResetViewModel input, CancellationToken cancellationToken)
    {
        var newPassword = input.NewPassword ?? string.Empty;
        if (PasswordError(newPassword) is { } passwordError)
        {
            return Invalid(AccountErrorCodes.PasswordResetInvalid, [("newPassword", passwordError)]);
        }

        var account = await FindForTokenAsync(input.Email, cancellationToken).ConfigureAwait(false);
        if (account is null || string.IsNullOrEmpty(input.Token))
        {
            return OperationError.Of(AccountErrorCodes.PasswordResetInvalidToken, InvalidResetMessage);
        }

        var result = await data.ResetPasswordAsync(account.AccountId, input.Token, newPassword, cancellationToken).ConfigureAwait(false);
        switch (result.Status)
        {
            case PasswordUpdateStatus.Succeeded:
                await data.SendPasswordChangedNoticeAsync(account, cancellationToken).ConfigureAwait(false);
                return AccountChangeServiceModel.PasswordReset;

            case PasswordUpdateStatus.InvalidPassword:
                return Invalid(AccountErrorCodes.PasswordResetInvalid, result.Errors.Select(error => ("newPassword", error)));

            case PasswordUpdateStatus.InvalidToken:
            case PasswordUpdateStatus.NotFound:
                return OperationError.Of(AccountErrorCodes.PasswordResetInvalidToken, InvalidResetMessage);

            default:
                throw new InvalidOperationException($"Unhandled password reset status {result.Status}.");
        }
    }

    public async Task<OperationResult<AccountChangeServiceModel>> ChangePasswordAsync(
        Guid accountId, ChangePasswordViewModel input, CancellationToken cancellationToken)
    {
        var errors = new List<(string Field, string Message)>();
        if (string.IsNullOrEmpty(input.CurrentPassword))
        {
            errors.Add(("currentPassword", "Enter your current password."));
        }

        AddPasswordError(errors, "newPassword", input.NewPassword ?? string.Empty);
        if (errors.Count > 0)
        {
            return Invalid(AccountErrorCodes.PasswordChangeInvalid, errors);
        }

        var result = await data.ChangePasswordAsync(accountId, input.CurrentPassword!, input.NewPassword!, cancellationToken)
            .ConfigureAwait(false);

        switch (result.Status)
        {
            case PasswordUpdateStatus.Succeeded:
                if (await data.FindSessionAccountAsync(accountId, cancellationToken).ConfigureAwait(false) is { } account)
                {
                    await data.SendPasswordChangedNoticeAsync(
                        new AccountRecord(account.AccountId, account.Email, account.DisplayName, EmailConfirmed: true),
                        cancellationToken).ConfigureAwait(false);
                }

                return AccountChangeServiceModel.PasswordChanged;

            case PasswordUpdateStatus.IncorrectCurrentPassword:
                return Invalid(AccountErrorCodes.PasswordChangeInvalid, [("currentPassword", "Your current password is not right.")]);

            case PasswordUpdateStatus.InvalidPassword:
                return Invalid(AccountErrorCodes.PasswordChangeInvalid, result.Errors.Select(error => ("newPassword", error)));

            case PasswordUpdateStatus.NotFound:
                return OperationError.Of(AccountErrorCodes.AccountNotFound, "This account no longer exists.");

            default:
                throw new InvalidOperationException($"Unhandled password change status {result.Status}.");
        }
    }

    public async Task<OperationResult<AccountServiceModel>> GetAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        await data.FindSessionAccountAsync(accountId, cancellationToken).ConfigureAwait(false) is { } account
            ? new AccountServiceModel(account.Email, account.DisplayName, account.Roles)
            : OperationError.Of(AccountErrorCodes.AccountNotFound, "This account no longer exists.");

    public async Task<OperationResult<SessionAccount>> VerifyCredentialsAsync(
        VerifyCredentialsRequest input, CancellationToken cancellationToken)
    {
        var email = input.Email?.Trim() ?? string.Empty;
        if (email.Length == 0 || string.IsNullOrEmpty(input.Password))
        {
            return OperationError.Of(AccountErrorCodes.SignInInvalidRequest, "Enter your email address and password.");
        }

        var result = await data.CheckCredentialsAsync(email, input.Password, cancellationToken).ConfigureAwait(false);
        return result.Status switch
        {
            CredentialCheckStatus.Succeeded => ToSessionAccount(result.Account!),

            // An unknown address, a wrong password and a locked account share one answer, so none reveals an account.
            CredentialCheckStatus.Invalid or CredentialCheckStatus.LockedOut => OperationError.Of(
                AccountErrorCodes.SignInFailed,
                "That email and password did not match. Check them, or wait a few minutes and try again."),

            CredentialCheckStatus.EmailUnconfirmed => OperationError.Of(
                AccountErrorCodes.SignInEmailUnconfirmed, "Confirm your email address before you sign in."),

            _ => throw new InvalidOperationException($"Unhandled credential check status {result.Status}."),
        };
    }

    public async Task<OperationResult<SessionAccount>> ValidateSessionAsync(
        ValidateSessionRequest input, CancellationToken cancellationToken)
    {
        var account = await data.FindSessionAccountAsync(input.AccountId, cancellationToken).ConfigureAwait(false);

        // A changed security stamp is a password changed or reset; a locked or unconfirmed account keeps no session.
        return account is { CanSignIn: true } && StampsMatch(account.SecurityStamp, input.SecurityStamp ?? string.Empty)
            ? ToSessionAccount(account)
            : OperationError.Of(AccountErrorCodes.SessionInvalid, "The session is no longer valid.");
    }

    private async Task<AccountRecord?> FindForTokenAsync(string? email, CancellationToken cancellationToken)
    {
        var trimmed = email?.Trim() ?? string.Empty;
        return EmailError(trimmed) is null
            ? await data.FindByEmailAsync(trimmed, cancellationToken).ConfigureAwait(false)
            : null;
    }

    /// <summary>
    /// The session as the gateway keeps it, with the account's answer to <c>analytics</c> — yes only if it was yes
    /// to the wording shown today. The gateway stamps it on the user tokens it mints, so no service needs a consent
    /// projection or a call of its own (RP.0.11).
    /// </summary>
    private static SessionAccount ToSessionAccount(SessionAccountRecord account) =>
        new(account.AccountId,
            account.DisplayName,
            account.Roles,
            account.SecurityStamp,
            ConsentPurposes.IsGrantedNow(
                ConsentPurposes.Analytics, account.AnalyticsConsentVersion, account.AnalyticsConsentGranted));

    private static bool StampsMatch(string current, string presented) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(current), Encoding.UTF8.GetBytes(presented));

    private static void AddEmailError(List<(string, string)> errors, string email)
    {
        if (EmailError(email) is { } error)
        {
            errors.Add(("email", error));
        }
    }

    private static void AddPasswordError(List<(string, string)> errors, string field, string password)
    {
        if (PasswordError(password) is { } error)
        {
            errors.Add((field, error));
        }
    }

    private static void AddDisplayNameError(List<(string, string)> errors, string displayName)
    {
        if (displayName.Length == 0)
        {
            errors.Add(("displayName", "Enter the name to greet you by."));
        }
        else if (displayName.Length > AccountPolicy.DisplayNameMaxLength)
        {
            errors.Add(("displayName", $"Use at most {AccountPolicy.DisplayNameMaxLength} characters."));
        }
        // Control characters, and format characters such as a right-to-left override, which would let a name read one
        // way and be another in an email (RP.0.5 review).
        else if (displayName.Any(character => char.IsControl(character)
            || char.GetUnicodeCategory(character) == System.Globalization.UnicodeCategory.Format))
        {
            errors.Add(("displayName", "Use letters, numbers, spaces and punctuation only."));
        }
    }

    private static string? EmailError(string email) =>
        email.Length == 0 ? "Enter your email address."
        : email.Length > AccountPolicy.EmailMaxLength ? $"Use at most {AccountPolicy.EmailMaxLength} characters."
        : !MailAddress.TryCreate(email, out var address) || !string.Equals(address.Address, email, StringComparison.Ordinal)
            ? "Enter an email address like name@example.com."
        : null;

    private static string? PasswordError(string password) =>
        password.Length < AccountPolicy.PasswordMinLength
            ? $"Use at least {AccountPolicy.PasswordMinLength} characters."
        : password.Length > AccountPolicy.PasswordMaxLength
            ? $"Use at most {AccountPolicy.PasswordMaxLength} characters."
        : null;

    private static OperationError Invalid(string code, IEnumerable<(string Field, string Message)> errors) =>
        new(code, InvalidRequestMessage, errors
            .GroupBy(error => error.Field, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Message).ToArray(), StringComparer.Ordinal));
}
