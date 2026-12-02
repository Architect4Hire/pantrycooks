using System.Globalization;
using System.Security.Claims;
using PantryCooks.Identity.Contracts;

namespace PantryCooks.Gateway.Sessions;

/// <summary>
/// The browser session's bounds (section <c>Session</c>), copied from CreatorPantry's B-02/B-13 gateway session:
/// a sliding idle timeout inside an absolute lifetime, and a regular check with Identity that the account may
/// still hold it.
/// </summary>
public sealed class SessionOptions
{
    public const string SectionName = "Session";

    /// <summary>The <c>__Host-</c> prefix makes the browser insist on Secure, <c>Path=/</c> and no Domain.</summary>
    public const string CookieName = "__Host-pantrycooks-session";

    public const string AntiforgeryCookieName = "__Host-pantrycooks-xsrf";

    /// <summary>The header the signed-in app sends its antiforgery token in, on every unsafe request.</summary>
    public const string AntiforgeryHeaderName = "X-XSRF-TOKEN";

    /// <summary>Signed out after this long without a request.</summary>
    public TimeSpan IdleTimeout { get; set; } = TimeSpan.FromHours(8);

    /// <summary>Signed out after this long whatever happens.</summary>
    public TimeSpan AbsoluteLifetime { get; set; } = TimeSpan.FromDays(7);

    /// <summary>How often the session's security stamp is checked with Identity.</summary>
    public TimeSpan RevalidationInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How long a session may go unchecked while Identity cannot be reached before it is ended, so an outage cannot
    /// quietly switch off the revocation a password change or reset relies on.
    /// </summary>
    public TimeSpan MaxValidationStaleness { get; set; } = TimeSpan.FromMinutes(15);

    public const string ValidationMessage =
        "Session options must satisfy 0 <= RevalidationInterval <= MaxValidationStaleness < IdleTimeout <= AbsoluteLifetime <= 30 days.";

    public static bool IsValid(SessionOptions options) =>
        options.RevalidationInterval >= TimeSpan.Zero
        && options.RevalidationInterval <= options.MaxValidationStaleness
        && options.MaxValidationStaleness < options.IdleTimeout
        && options.IdleTimeout > TimeSpan.Zero
        && options.IdleTimeout <= options.AbsoluteLifetime
        && options.AbsoluteLifetime <= TimeSpan.FromDays(30);
}

/// <summary>What the server-side session ticket holds. None of it reaches the browser, which holds only the cookie.</summary>
internal static class SessionClaims
{
    public const string AuthenticationType = "pantrycooks-session";
    public const string SessionId = "sid";
    public const string SecurityStamp = "stamp";
    public const string AuthenticatedAt = "auth_time";
    public const string ValidatedAt = "validated_at";

    public static ClaimsPrincipal Create(SessionAccount account, string sessionId, DateTimeOffset authenticatedAt, DateTimeOffset validatedAt)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, account.AccountId.ToString()),
            new(ClaimTypes.Name, account.DisplayName),
            new(SessionId, sessionId),
            new(SecurityStamp, account.SecurityStamp),
            new(AuthenticatedAt, authenticatedAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
            new(ValidatedAt, validatedAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
        };
        claims.AddRange(account.Roles.Select(role => new Claim(ClaimTypes.Role, role)));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, AuthenticationType, ClaimTypes.Name, ClaimTypes.Role));
    }

    public static DateTimeOffset? ReadTime(ClaimsPrincipal principal, string claimType) =>
        long.TryParse(principal.FindFirst(claimType)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;
}
