namespace PantryCooks.Identity.Domain.Managers.Accounts;

// ViewModels: HTTP input. Every field is nullable and checked in Business, so a missing field is a field error with
// the operation's own code rather than a framework 400.

public sealed record RegisterAccountViewModel(string? Email, string? Password, string? DisplayName);

public sealed record ConfirmEmailViewModel(string? Email, string? Token);

/// <summary>An address to send a link to: a confirmation sent again, or a password reset.</summary>
public sealed record AccountEmailViewModel(string? Email);

public sealed record CompletePasswordResetViewModel(string? Email, string? Token, string? NewPassword);

public sealed record ChangePasswordViewModel(string? CurrentPassword, string? NewPassword);

// ServiceModels: application output.

/// <summary>
/// The answer to a request whose outcome must not say whether an account exists: registration, a confirmation sent
/// again, a password reset asked for. The same <see cref="Status"/> whatever happened.
/// </summary>
public sealed record AccountRequestAcceptedServiceModel(string Status)
{
    public static readonly AccountRequestAcceptedServiceModel PendingConfirmation = new("pending_confirmation");

    public static readonly AccountRequestAcceptedServiceModel ConfirmationRequested = new("confirmation_requested");

    public static readonly AccountRequestAcceptedServiceModel ResetRequested = new("reset_requested");
}

/// <summary>A finished account change: an address confirmed, a password reset or changed, the account deleted.</summary>
public sealed record AccountChangeServiceModel(string Status)
{
    public static readonly AccountChangeServiceModel EmailConfirmed = new("email_confirmed");

    public static readonly AccountChangeServiceModel PasswordReset = new("password_reset");

    public static readonly AccountChangeServiceModel PasswordChanged = new("password_changed");

    /// <summary>The account and everything Identity held about it are erased (RP.0.8).</summary>
    public static readonly AccountChangeServiceModel AccountDeleted = new("account_deleted");
}

/// <summary>The signed-in person's own account, as they may see it.</summary>
public sealed record AccountServiceModel(string Email, string DisplayName, IReadOnlyList<string> Roles);
