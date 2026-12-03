namespace PantryCooks.Identity.Contracts;

/// <summary>The Identity service's names, as the rest of the platform refers to it.</summary>
public static class IdentityService
{
    /// <summary>Its token audience, schema, topic prefix and Aspire resource prefix.</summary>
    public const string Name = "identity";

    /// <summary>
    /// The only caller its internal session routes accept: the gateway, which owns the browser session and mints its
    /// own service token for them (<c>.claude/rules/auth.md</c>, "Gateway-to-service trust").
    /// </summary>
    public const string SessionCaller = "gateway";
}

/// <summary>
/// The internal session API (<c>/api/v1/internal/sessions</c>): the gateway asks Identity whether a password is right
/// and whether a session is still good. Never routed from a browser; it takes only the gateway's service token.
/// </summary>
public static class IdentitySessionRoutes
{
    /// <summary><c>POST</c> a <see cref="VerifyCredentialsRequest"/>; a <see cref="SessionAccount"/> or a problem.</summary>
    public const string VerifyCredentials = "api/v1/internal/sessions";

    /// <summary><c>POST</c> a <see cref="ValidateSessionRequest"/>; a <see cref="SessionAccount"/> or a problem.</summary>
    public const string ValidateSession = "api/v1/internal/sessions/validate";
}

/// <summary>An email and password to check, exactly as the person typed them.</summary>
public sealed record VerifyCredentialsRequest(string? Email, string? Password);

/// <summary>A session's account and the security stamp it was signed in under.</summary>
public sealed record ValidateSessionRequest(Guid AccountId, string? SecurityStamp);

/// <summary>
/// What the gateway keeps in a session ticket: the account, the name to greet it by, its platform roles, the
/// security stamp a password change or reset rotates, which ends every session signed in under the old one, and
/// whether the account has consented to <c>analytics</c>. None of it reaches the browser.
/// </summary>
/// <param name="AnalyticsConsent">
/// The account's current answer to the <c>analytics</c> purpose (RP.0.8, PC-47), which the gateway stamps on the
/// user tokens it mints so a service can record a funnel event under the account (RP.0.11). Unset or denied is
/// <c>false</c>, and the default is <c>false</c>: a caller that does not say is a caller that did not consent.
/// </param>
public sealed record SessionAccount(
    Guid AccountId,
    string DisplayName,
    IReadOnlyList<string> Roles,
    string SecurityStamp,
    bool AnalyticsConsent = false);
