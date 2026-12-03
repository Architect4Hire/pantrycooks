namespace PantryCooks.Identity.Domain.Managers.Accounts;

// What the layers below the facade pass each other. None of these leaves the service.

internal sealed record NewAccount(Guid AccountId, Guid ExternalAccountId, string Email, string DisplayName, DateTimeOffset CreatedAt);

/// <summary>An account as the flows that send it a link need it.</summary>
internal sealed record AccountRecord(Guid AccountId, string Email, string DisplayName, bool EmailConfirmed);

/// <summary>An account as a session needs it, and whether it may hold one at all.</summary>
/// <param name="AnalyticsConsentVersion">The wording version its <c>analytics</c> answer was given to, if any.</param>
/// <param name="AnalyticsConsentGranted">That answer. Business decides whether it counts now (RP.0.11).</param>
internal sealed record SessionAccountRecord(
    Guid AccountId,
    string Email,
    string DisplayName,
    IReadOnlyList<string> Roles,
    string SecurityStamp,
    bool CanSignIn,
    int? AnalyticsConsentVersion = null,
    bool AnalyticsConsentGranted = false);

internal enum AccountCreationStatus
{
    Created,
    Duplicate,
    InvalidPassword,
    InvalidEmail,
}

internal sealed record AccountCreationResult(AccountCreationStatus Status, IReadOnlyList<string> Errors)
{
    public static readonly AccountCreationResult Created = new(AccountCreationStatus.Created, []);

    public static readonly AccountCreationResult Duplicate = new(AccountCreationStatus.Duplicate, []);
}

internal enum PasswordUpdateStatus
{
    Succeeded,
    NotFound,
    InvalidToken,
    InvalidPassword,
    IncorrectCurrentPassword,
}

internal sealed record PasswordUpdateResult(PasswordUpdateStatus Status, IReadOnlyList<string> Errors)
{
    public static PasswordUpdateResult Of(PasswordUpdateStatus status) => new(status, []);
}

internal enum EmailConfirmationStatus
{
    Succeeded,
    NotFound,
    InvalidToken,
}

internal enum PasswordCheckStatus
{
    Succeeded,
    Incorrect,
    NotFound,
}

internal enum CredentialCheckStatus
{
    Succeeded,
    Invalid,
    LockedOut,
    EmailUnconfirmed,
}

internal sealed record CredentialCheckResult(CredentialCheckStatus Status, SessionAccountRecord? Account)
{
    public static CredentialCheckResult Of(CredentialCheckStatus status) => new(status, null);
}
