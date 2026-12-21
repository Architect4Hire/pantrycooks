using System.Net;

namespace PantryCooks.BuildingBlocks.Ads;

/// <summary>
/// Where display ads are drawn from (MN-01, RP.4.7): one page on a domain of its own, which every ad slot frames and no
/// script of which ever runs in a PantryCooks document. Read in one place because two hosts act on it: Commerce answers
/// the slots with it, and the gateway names its origin in the document policy. Read apart, a page could frame an address
/// the policy refuses.
/// </summary>
/// <param name="Url">The address, without a slot or a size.</param>
/// <param name="Origin">Its origin, as a Content-Security-Policy source: nothing in it can end the directive.</param>
public sealed record AdFrameAddress(Uri Url, string Origin)
{
    /// <summary>The configuration key both hosts read. Not a secret: every page that carries a slot shows it.</summary>
    public const string ConfigurationKey = "Ads:FrameUrl";

    /// <summary>
    /// The address, or null where there is none to use: unset, or not one a public page may frame. Null means no ads,
    /// never a host that will not start (<c>.claude/rules/aspire.md</c>, "First run on a new machine").
    /// </summary>
    /// <remarks>
    /// <c>https</c> on a real domain name, with no sign-in written into it. Plain <c>http</c> is taken from this machine
    /// alone, for a developer's stand-in.
    /// </remarks>
    public static AdFrameAddress? Read(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured)
            || !Uri.TryCreate(configured.Trim(), UriKind.Absolute, out var url)
            || url.UserInfo.Length > 0
            || url.Fragment.Length > 0
            || !(url.Scheme == Uri.UriSchemeHttps ? url.HostNameType == UriHostNameType.Dns : url.Scheme == Uri.UriSchemeHttp && IsThisMachine(url)))
        {
            return null;
        }

        var port = url.IsDefaultPort ? string.Empty : $":{url.Port}";
        return new AdFrameAddress(url, $"{url.Scheme}://{url.IdnHost}{port}");
    }

    private static bool IsThisMachine(Uri url) =>
        url.Host == "localhost" || (IPAddress.TryParse(url.Host, out var address) && IPAddress.IsLoopback(address));
}
