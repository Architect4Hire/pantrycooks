using System.Data.Common;
using System.Globalization;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace PantryCooks.BuildingBlocks.Mail;

/// <summary>
/// Where the mail server is: read from the <c>mail</c> connection string,
/// <c>Endpoint=smtp://host:port[;Username=…;Password=…]</c> (<c>smtps://</c> for TLS from the first byte). Locally it
/// is Mailpit, which the AppHost runs and which takes any message and keeps it to be read (PC-33).
/// </summary>
public sealed record SmtpEndpoint(string Host, int Port, bool TlsOnConnect, string? Username, string? Password)
{
    /// <summary>The Aspire resource, and connection string, of the mail server.</summary>
    public const string ConnectionName = "mail";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How the connection is secured. With credentials, TLS is required - from the first byte for <c>smtps</c>, by
    /// STARTTLS otherwise - so a password never crosses an unencrypted connection, and a server that offers no TLS is
    /// refused (RP.0.5 review). Without credentials (Mailpit) TLS is used when the server offers it.
    /// </summary>
    public SecureSocketOptions SocketOptions =>
        TlsOnConnect ? SecureSocketOptions.SslOnConnect
        : !string.IsNullOrEmpty(Username) ? SecureSocketOptions.StartTls
        : SecureSocketOptions.StartTlsWhenAvailable;

    /// <summary>The endpoint a connection string names, or null when it names none: "not configured", never a throw.</summary>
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
    /// Sends one message on a connection of its own, or throws. The caller logs a failure by its type alone: a mail
    /// server's own words can repeat an address back.
    /// </summary>
    public async Task SendAsync(MimeMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        using var client = new SmtpClient { Timeout = (int)Timeout.TotalMilliseconds };
        await client.ConnectAsync(Host, Port, SocketOptions, cancellationToken).ConfigureAwait(false);

        if (!string.IsNullOrEmpty(Username))
        {
            await client.AuthenticateAsync(Username, Password ?? string.Empty, cancellationToken).ConfigureAwait(false);
        }

        await client.SendAsync(message, cancellationToken).ConfigureAwait(false);
        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Never the password.</summary>
    public override string ToString() => $"{Host}:{Port.ToString(CultureInfo.InvariantCulture)}";
}
