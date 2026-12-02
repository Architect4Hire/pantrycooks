namespace PantryCooks.Identity.Domain.Managers.Accounts;

/// <summary>
/// Account limits shared by validation and ASP.NET Core Identity's options. Passwords follow NIST SP 800-63B: a
/// length range and no composition rules (CreatorPantry's policy, copied).
/// </summary>
public static class AccountPolicy
{
    public const int PasswordMinLength = 12;
    public const int PasswordMaxLength = 128;

    /// <summary>Identity's column length for the email and the user name, which is the email.</summary>
    public const int EmailMaxLength = 256;

    public const int DisplayNameMaxLength = 100;

    /// <summary>Wrong passwords in a row before the account is locked for <see cref="LockoutDuration"/>.</summary>
    public const int MaxFailedSignInAttempts = 5;

    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How long an email-confirmation or password-reset link works. Both use Identity's Data Protection token
    /// provider, so they share one lifespan. A reset link is single-use: redeeming it rotates the security stamp.
    /// </summary>
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(1);

    /// <summary>
    /// The least time between two links of one kind to one account, however many addresses ask (RP.0.5 review), so
    /// a person's inbox cannot be flooded from many places. A request inside it gets the usual answer and sends nothing.
    /// </summary>
    public static readonly TimeSpan LinkCooldown = TimeSpan.FromMinutes(1);
}

/// <summary>
/// Stable error codes for account operations (<c>.claude/rules/api-contract.md</c>, "Shapes"). A client branches on
/// them, so renaming one is a breaking change.
/// </summary>
public static class AccountErrorCodes
{
    public const string RegistrationInvalid = "account.registration.invalid";

    /// <summary>An unknown email, a wrong, expired or used token: deliberately indistinguishable.</summary>
    public const string EmailConfirmationInvalidToken = "account.email_confirmation.invalid_token";

    /// <summary>The request itself is malformed: no email, or not an address.</summary>
    public const string EmailRequestInvalid = "account.email_request.invalid";

    /// <summary>The new password does not meet the policy.</summary>
    public const string PasswordResetInvalid = "account.password_reset.invalid";

    /// <summary>An unknown email, a wrong, expired or used token: deliberately indistinguishable.</summary>
    public const string PasswordResetInvalidToken = "account.password_reset.invalid_token";

    public const string PasswordChangeInvalid = "account.password_change.invalid";

    /// <summary>The signed-in caller's account no longer exists.</summary>
    public const string AccountNotFound = "account.not_found";

    /// <summary>No email or no password at all.</summary>
    public const string SignInInvalidRequest = "account.signin.invalid_request";

    /// <summary>An unknown email, a wrong password or a locked account: deliberately indistinguishable.</summary>
    public const string SignInFailed = "account.signin.failed";

    /// <summary>Said only after the right password, which proves the person owns the address.</summary>
    public const string SignInEmailUnconfirmed = "account.signin.email_unconfirmed";

    /// <summary>The session's account is gone, locked, or its security stamp changed (a password change or reset).</summary>
    public const string SessionInvalid = "account.session.invalid";

    /// <summary>
    /// An internal session route called by anything but the gateway. A 404: the route does not exist for that caller.
    /// </summary>
    public const string SessionCallerNotFound = "account.session_route.not_found";
}
