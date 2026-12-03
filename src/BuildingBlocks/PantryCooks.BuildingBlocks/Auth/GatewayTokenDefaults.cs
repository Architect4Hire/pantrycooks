namespace PantryCooks.BuildingBlocks.Auth;

/// <summary>
/// The gateway-signed token contract every service validates and the gateway mints (baseline B-13, extended to
/// services; <c>.claude/rules/auth.md</c>, "Gateway-to-service trust"). Keys are configuration, never constants.
/// </summary>
public static class GatewayTokenDefaults
{
    /// <summary>The section a service reads its validation settings from.</summary>
    public const string ConfigurationSection = "GatewayToken";

    public const string Issuer = "pantrycooks-gateway";

    /// <summary>ECDSA P-256 with SHA-256; the only accepted algorithm.</summary>
    public const string Algorithm = "ES256";

    /// <summary>Distinguishes a browser session's token from a service's own.</summary>
    public const string TokenUseClaim = "token_use";
    public const string UserTokenUse = "user";
    public const string ServiceTokenUse = "service";

    public const string SessionIdClaim = "sid";
    public const string RoleClaim = "role";

    /// <summary>
    /// On a user token, that the account has consented to <c>analytics</c> (RP.0.8's purpose, PC-47): the gateway
    /// reads the answer from Identity when it signs the session in and at every session check, so a service needs
    /// neither a consent projection nor a call of its own, and the browser cannot assert it. Absent means no: an
    /// event recorded without it is an anonymous count (RP.0.11).
    /// </summary>
    public const string AnalyticsConsentClaim = "ana";

    /// <summary>The claim's only value. A token carries the claim or does not carry it.</summary>
    public const string Granted = "1";

    /// <summary>
    /// On a service token, the account the call is made for — copied by the gateway from a user token it
    /// validated itself, so it is signed, never a plain header.
    /// </summary>
    public const string OnBehalfOfAccountClaim = "acct";

    /// <summary>The subject of a service token is <c>service:&lt;name&gt;</c>.</summary>
    public const string ServiceSubjectPrefix = "service:";

    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromSeconds(60);

    /// <summary>The longest lifetime any token may claim, so a leaked key cannot mint long-lived tokens.</summary>
    public static readonly TimeSpan MaxLifetime = TimeSpan.FromMinutes(2);

    /// <summary>Allowed clock difference between the gateway and a service.</summary>
    public static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(15);

    /// <summary>The audience for one service: <c>pantrycooks-&lt;service&gt;</c>, lower case.</summary>
    public static string AudienceFor(string service)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(service);
        return "pantrycooks-" + service.ToLowerInvariant();
    }

    /// <summary>The subject of a service's own token.</summary>
    public static string ServiceSubject(string service)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(service);
        return ServiceSubjectPrefix + service.ToLowerInvariant();
    }
}
