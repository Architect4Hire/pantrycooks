using System.ComponentModel.DataAnnotations;

namespace PantryCooks.Identity.Domain.Gateways;

public enum AccountMessageKind
{
    EmailConfirmation,
    PasswordReset,
    PasswordChanged,

    /// <summary>The account has been deleted. The last email it will ever be sent.</summary>
    AccountDeleted,
}

/// <summary>
/// An account-security email to one person. It may carry a secret token, so <see cref="ToString"/> leaves out the
/// token and the address; never log either property on its own.
/// </summary>
public sealed class AccountMessage
{
    private AccountMessage(AccountMessageKind kind, Guid accountId, string email, string displayName, string? token)
    {
        Kind = kind;
        AccountId = accountId;
        Email = email;
        DisplayName = displayName;
        Token = token;
    }

    public AccountMessageKind Kind { get; }

    public Guid AccountId { get; }

    public string Email { get; }

    public string DisplayName { get; }

    /// <summary>
    /// The URL-safe token, for a confirmation or a reset. The adapter puts it in the link's fragment, so it never
    /// reaches a server log or a <c>Referer</c> header.
    /// </summary>
    public string? Token { get; }

    public static AccountMessage EmailConfirmation(Guid accountId, string email, string displayName, string token) =>
        new(AccountMessageKind.EmailConfirmation, accountId, email, displayName, token);

    public static AccountMessage PasswordReset(Guid accountId, string email, string displayName, string token) =>
        new(AccountMessageKind.PasswordReset, accountId, email, displayName, token);

    public static AccountMessage PasswordChanged(Guid accountId, string email, string displayName) =>
        new(AccountMessageKind.PasswordChanged, accountId, email, displayName, null);

    /// <summary>
    /// Sent after the account has been erased, to the address it had: the person is told, at the address that was
    /// on the account, that it is gone. Nothing is kept in order to send it — the address is read before the
    /// erasure and held only for the length of the call.
    /// </summary>
    public static AccountMessage AccountDeleted(Guid accountId, string email, string displayName) =>
        new(AccountMessageKind.AccountDeleted, accountId, email, displayName, null);

    public override string ToString() => $"AccountMessage {{ Kind = {Kind}, AccountId = {AccountId} }}";
}

/// <summary>
/// Sends account-security email. An application-owned gateway: it queues the message and returns
/// (<see cref="AccountMessageQueue"/>), and the transport behind the queue is SMTP today (Mailpit locally, PC-33) and
/// a command to the Notifications service when that service exists.
/// </summary>
public interface IAccountMessageGateway
{
    /// <summary>True when the message was accepted for sending; false when it could not be, never a throw.</summary>
    Task<bool> SendAsync(AccountMessage message, CancellationToken cancellationToken);
}

/// <summary>How account email is addressed and where its links lead (section <c>AccountMessages</c>).</summary>
public sealed class AccountMessageOptions
{
    public const string SectionName = "AccountMessages";

    /// <summary>The Aspire resource, and connection string, of the mail server: <c>Endpoint=smtp://host:port</c>.</summary>
    public const string ConnectionName = "mail";

    /// <summary>
    /// The site's public origin, where links in the email lead: the gateway's own address. The AppHost gives the
    /// local one; a deployment gives the public hostname.
    /// </summary>
    [Required]
    public Uri? LinkBaseUrl { get; set; }

    [Required]
    [EmailAddress]
    public string FromAddress { get; set; } = "no-reply@pantrycooks.local";

    [Required]
    public string FromName { get; set; } = "PantryCooks";

    /// <summary>The signed-in app's paths the links open, relative to <see cref="LinkBaseUrl"/>.</summary>
    public const string ConfirmEmailPath = "app/account/confirm-email";

    public const string ResetPasswordPath = "app/account/reset-password";
}
