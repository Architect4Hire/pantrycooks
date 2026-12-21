using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using PantryCooks.BuildingBlocks.Mail;
using PantryCooks.Identity.Domain.Managers.Accounts;

namespace PantryCooks.Identity.Domain.Gateways.Smtp;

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
    public async Task<bool> SendAsync(AccountMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        using var mime = AccountMessageComposer.Compose(message, options.Value);

        try
        {
            await endpoint.SendAsync(mime, cancellationToken).ConfigureAwait(false);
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
