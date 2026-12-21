using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using PantryCooks.BuildingBlocks.Mail;

namespace PantryCooks.Household.Domain.Gateways.Mail;

/// <summary>How an invitation is addressed and where its link leads (section <c>InvitationMail</c>).</summary>
public sealed class InvitationMailOptions
{
    public const string SectionName = "InvitationMail";

    /// <summary>The site's public origin, which is the gateway's: the AppHost gives the local one.</summary>
    [Required]
    public Uri? LinkBaseUrl { get; set; }

    [Required]
    [EmailAddress]
    public string FromAddress { get; set; } = "no-reply@pantrycooks.local";

    [Required]
    public string FromName { get; set; } = "PantryCooks";

    /// <summary>The signed-in app's page an invitation opens, relative to <see cref="LinkBaseUrl"/>.</summary>
    public const string JoinPath = "app/households/join";
}

/// <summary>
/// One invitation to one address. It carries the link, so <see cref="ToString"/> leaves out the link and the address;
/// never log either property on its own.
/// </summary>
/// <param name="InvitedBy">What the owner is called in the household.</param>
internal sealed record InvitationEmail(
    string To, string? InvitedBy, string HouseholdName, string Link, DateTimeOffset ExpiresAt)
{
    public override string ToString() => nameof(InvitationEmail);
}

/// <summary>
/// Sends an invitation. An application-owned gateway: SMTP today, as Identity's account email is (PC-33), and a command
/// to the Notifications service when that service exists.
/// </summary>
internal interface IInvitationMailGateway
{
    /// <summary>
    /// <c>{origin}/app/households/join#token=…</c>. The token is in the fragment, which a browser never sends, so it is
    /// in no server's log and no <c>Referer</c>.
    /// </summary>
    string LinkFor(string token);

    /// <summary>True when the mail server took the message; false when it could not be sent, never a throw.</summary>
    Task<bool> SendAsync(InvitationEmail email, CancellationToken cancellationToken);
}

internal sealed class InvitationMailGateway(
    IOptions<InvitationMailOptions> options, ILogger<InvitationMailGateway> logger, SmtpEndpoint? endpoint = null)
    : IInvitationMailGateway
{
    public string LinkFor(string token) =>
        $"{options.Value.LinkBaseUrl!.GetLeftPart(UriPartial.Authority)}/{InvitationMailOptions.JoinPath}#token={Uri.EscapeDataString(token)}";

    public async Task<bool> SendAsync(InvitationEmail email, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(email);

        if (endpoint is null)
        {
            logger.LogWarning(
                "Invitation email is not configured (no '{Connection}' connection string); the owner is given the link instead.",
                SmtpEndpoint.ConnectionName);
            return false;
        }

        try
        {
            using var mime = Compose(email, options.Value);
            await endpoint.SendAsync(mime, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // The type only: a mail server's message can echo an address back.
            logger.LogWarning("Could not send an invitation email: {ExceptionType}.", exception.GetType().Name);
            return false;
        }
    }

    /// <summary>
    /// The words, in plain text. The subject carries nothing anybody typed, because it is what a stranger's inbox shows;
    /// the two names in the body cannot carry a web address (<c>HouseholdNames</c>).
    /// </summary>
    internal static MimeMessage Compose(InvitationEmail email, InvitationMailOptions options)
    {
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(options.FromName, options.FromAddress));
        mime.To.Add(new MailboxAddress(null, email.To));
        mime.Subject = "You are invited to share a household on PantryCooks";
        mime.Body = new TextPart("plain")
        {
            Text = $"""
                Hi,

                {email.InvitedBy ?? "Somebody"} has invited you to join the household "{email.HouseholdName}" on PantryCooks.
                The people in a household share its shopping lists, meal plans and pantry.

                See the invitation and decide:

                {email.Link}

                The link works once, until {email.ExpiresAt.UtcDateTime.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}. You need a PantryCooks account, with this address or any other.

                If you were not expecting this, you can ignore it. Nothing is shared unless you join.
                """,
        };
        return mime;
    }
}
