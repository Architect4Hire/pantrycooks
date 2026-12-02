using System.Data.Common;
using System.Globalization;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using PantryCooks.Identity.Domain.Managers.Accounts;

namespace PantryCooks.Identity.Domain.Gateways.Smtp;

/// <summary>
/// Where the mail server is: read from the <c>mail</c> connection string,
/// <c>Endpoint=smtp://host:port[;Username=…;Password=…]</c> (<c>smtps://</c> for TLS from the first byte). Locally it
/// is Mailpit, which the AppHost runs and which takes any message and keeps it to be read (PC-33).
/// </summary>
internal sealed record SmtpEndpoint(string Host, int Port, bool TlsOnConnect, string? Username, string? Password)
{
    public static SmtpEndpoint? Parse(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return null;
        }

        var parts = new DbConnectionStringBuilder { ConnectionString = connectionString };
        if (!parts.TryGetValue("Endpoint", out var endpoint)
            || !Uri.TryCreate(Convert.ToString(endpoint, CultureInfo.InvariantCulture), UriKind.Absolute, out var uri)
            || uri.Scheme is not ("smtp" or "smtps"))
        {
            return null;
        }

        return new SmtpEndpoint(
            uri.Host,
            uri.IsDefaultPort ? (uri.Scheme == "smtps" ? 465 : 25) : uri.Port,
            uri.Scheme == "smtps",
            parts.TryGetValue("Username", out var username) ? Convert.ToString(username, CultureInfo.InvariantCulture) : null,
            parts.TryGetValue("Password", out var password) ? Convert.ToString(password, CultureInfo.InvariantCulture) : null);
    }

    /// <summary>
    /// How the connection is secured. With credentials, TLS is required - from the first byte for <c>smtps</c>, by
    /// STARTTLS otherwise - so a password never crosses an unencrypted connection, and a server that offers no TLS is
    /// refused (RP.0.5 review). Without credentials (Mailpit) TLS is used when the server offers it.
    /// </summary>
    public SecureSocketOptions SocketOptions =>
        TlsOnConnect ? SecureSocketOptions.SslOnConnect
        : !string.IsNullOrEmpty(Username) ? SecureSocketOptions.StartTls
        : SecureSocketOptions.StartTlsWhenAvailable;

    /// <summary>Never the password.</summary>
    public override string ToString() => $"{Host}:{Port.ToString(CultureInfo.InvariantCulture)}";
}

/// <summary>
/// Account email over SMTP, with MailKit. One connection per message: account email is rare and each message
/// matters on its own. A failure is logged by its type alone and reported as not sent, never thrown, so a mail
/// server that is down never fails a registration (the person asks for the link again).
/// </summary>
internal sealed class SmtpAccountMessageGateway(
    SmtpEndpoint endpoint,
    IOptions<AccountMessageOptions> options,
    ILogger<SmtpAccountMessageGateway> logger) : IAccountMessageTransport
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public async Task<bool> SendAsync(AccountMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        using var mime = AccountMessageComposer.Compose(message, options.Value);
        using var client = new SmtpClient { Timeout = (int)Timeout.TotalMilliseconds };

        try
        {
            await client.ConnectAsync(endpoint.Host, endpoint.Port, endpoint.SocketOptions, cancellationToken).ConfigureAwait(false);

            if (!string.IsNullOrEmpty(endpoint.Username))
            {
                await client.AuthenticateAsync(endpoint.Username, endpoint.Password ?? string.Empty, cancellationToken)
                    .ConfigureAwait(false);
            }

            await client.SendAsync(mime, cancellationToken).ConfigureAwait(false);
            await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);

            logger.LogInformation("Sent {Kind} email to account {AccountId}.", message.Kind, message.AccountId);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // The type only: a provider's message can echo an address back.
            logger.LogWarning("Could not send {Kind} email to account {AccountId}: {ExceptionType}.",
                message.Kind, message.AccountId, exception.GetType().Name);
            return false;
        }
    }
}

/// <summary>The words of each account email, in plain text. The token travels in the link's fragment only.</summary>
internal static class AccountMessageComposer
{
    public static MimeMessage Compose(AccountMessage message, AccountMessageOptions options)
    {
        var (subject, body) = message.Kind switch
        {
            AccountMessageKind.EmailConfirmation => (
                "Confirm your PantryCooks email address",
                $"""
                Hi {message.DisplayName},

                Confirm your email address to finish setting up your PantryCooks account:

                {Link(options, AccountMessageOptions.ConfirmEmailPath, message)}

                The link works for {Hours()}. If you did not sign up, you can ignore this email.
                """),

            AccountMessageKind.PasswordReset => (
                "Reset your PantryCooks password",
                $"""
                Hi {message.DisplayName},

                Someone asked to reset the password for your PantryCooks account. Choose a new one here:

                {Link(options, AccountMessageOptions.ResetPasswordPath, message)}

                The link works once, for {Hours()}. If you did not ask, you can ignore this email: your password
                has not changed.
                """),

            AccountMessageKind.PasswordChanged => (
                "Your PantryCooks password was changed",
                $"""
                Hi {message.DisplayName},

                The password for your PantryCooks account was just changed, and every device signed in to it has been
                signed out.

                If this was not you, reset your password straight away from the sign-in page.
                """),

            AccountMessageKind.AccountDeleted => (
                "Your PantryCooks account has been deleted",
                $"""
                Hi {message.DisplayName},

                Your PantryCooks account has been deleted, as you asked. Everything it held — your preferences,
                your diets and allergens, your privacy choices and any data export you had asked for — has been
                erased, and every device signed in to it has been signed out.

                This email address is free again: you can sign up with it whenever you like, and it will be a new
                account.

                If this was not you, sign up again with this address and then reply to this email: it is the last
                one this account will ever be sent.
                """),

            _ => throw new ArgumentOutOfRangeException(nameof(message), message.Kind, "Unknown account message kind."),
        };

        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(options.FromName, options.FromAddress));
        mime.To.Add(new MailboxAddress(message.DisplayName, message.Email));
        mime.Subject = subject;
        mime.Body = new TextPart("plain") { Text = body };
        return mime;
    }

    /// <summary>
    /// <c>{origin}/app/account/confirm-email#email=…&amp;token=…</c>: the page reads the fragment, which the browser
    /// never sends to a server.
    /// </summary>
    internal static string Link(AccountMessageOptions options, string path, AccountMessage message)
    {
        var origin = options.LinkBaseUrl!.GetLeftPart(UriPartial.Authority);
        return $"{origin}/{path}#email={Uri.EscapeDataString(message.Email)}&token={Uri.EscapeDataString(message.Token!)}";
    }

    private static string Hours() =>
        AccountPolicy.TokenLifetime.TotalHours == 1
            ? "one hour"
            : $"{AccountPolicy.TokenLifetime.TotalHours.ToString(CultureInfo.InvariantCulture)} hours";
}
