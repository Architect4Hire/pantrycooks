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
