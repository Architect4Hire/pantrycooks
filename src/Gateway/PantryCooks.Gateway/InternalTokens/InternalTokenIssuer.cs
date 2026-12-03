using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.Gateway.InternalTokens;

/// <summary>The gateway's signing key and the services it mints tokens for (section <c>InternalTokens</c>).</summary>
public sealed class InternalTokenOptions
{
    public const string SectionName = "InternalTokens";

    /// <summary>PKCS#8 PEM ECDSA P-256 private key: the AppHost's <c>internal-token-signing-key</c>. A secret.</summary>
    public string SigningKeyPem { get; set; } = string.Empty;

    public TimeSpan Lifetime { get; set; } = GatewayTokenDefaults.DefaultLifetime;

    /// <summary>
    /// Each service's credential at the token endpoint, by service name: the AppHost's
    /// <c>service-credential-&lt;service&gt;</c> parameters. The names are also the only audiences the gateway mints
    /// for. Secrets.
    /// </summary>
    [Required]
    public Dictionary<string, string> ServiceCredentials { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The services each service may call synchronously, by caller: the edges the AppHost declares with
    /// <c>AllowInternalCall</c>, which are the one-hop reads <c>.claude/rules/services.md</c> permits. A service
    /// with a credential still gets no token for a callee it is not listed for.
    /// </summary>
    public Dictionary<string, string[]> AllowedAudiences { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>The browser session a user token is minted for (RP.0.5 creates sessions).</summary>
/// <param name="AnalyticsConsent">
/// Whether the session's account has consented to <c>analytics</c>, as Identity last reported it: the one claim a
/// service reads to decide whether a funnel event may name the account (RP.0.11).
/// </param>
public sealed record SessionPrincipal(
    string AccountId, string SessionId, IReadOnlyCollection<string> Roles, bool AnalyticsConsent = false);

/// <summary>
/// Mints the short-lived gateway-signed tokens services accept (<c>.claude/rules/auth.md</c>, "Gateway-to-service
/// trust"): ES256, issuer <c>pantrycooks-gateway</c>, one service's audience, at most two minutes.
/// </summary>
public interface IInternalTokenIssuer
{
    /// <summary>A token acting for a signed-in user (<c>token_use=user</c>) on one service.</summary>
    (string Token, DateTimeOffset ExpiresAt) IssueUser(SessionPrincipal principal, string audienceService);

    /// <summary>
    /// A token for <paramref name="callerService"/> calling <paramref name="audienceService"/>
    /// (<c>token_use=service</c>), carrying <paramref name="onBehalfOfAccount"/> as the signed <c>acct</c> claim
    /// when the call is made for a user.
    /// </summary>
    (string Token, DateTimeOffset ExpiresAt) IssueService(string callerService, string audienceService, string? onBehalfOfAccount);

    /// <summary>
    /// Validates a user token this gateway minted for <paramref name="callerService"/>'s own audience — the token
    /// that service received with the user's request — and nothing else; null when it is not one. A service cannot
    /// borrow a user token minted for another service.
    /// </summary>
    Task<ClaimsIdentity?> ValidateUserTokenAsync(string token, string callerService);
}

internal sealed class InternalTokenIssuer : IInternalTokenIssuer
{
    private readonly JsonWebTokenHandler handler = new();
    private readonly SigningCredentials credentials;
    private readonly SecurityKey key;
    private readonly TimeSpan lifetime;
    private readonly IClock clock;

    public InternalTokenIssuer(IOptions<InternalTokenOptions> options, IClock clock)
    {
        if (!EcdsaKeys.TryImportPrivateKey(options.Value.SigningKeyPem, out var key))
        {
            throw new InvalidOperationException("InternalTokens:SigningKeyPem is not a valid ECDSA P-256 private key.");
        }

        credentials = new SigningCredentials(key, SecurityAlgorithms.EcdsaSha256);
        lifetime = options.Value.Lifetime;
        this.clock = clock;

        this.key = key!;
    }

    public (string Token, DateTimeOffset ExpiresAt) IssueUser(SessionPrincipal principal, string audienceService)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, principal.AccountId),
            new(GatewayTokenDefaults.SessionIdClaim, principal.SessionId),
            new(GatewayTokenDefaults.TokenUseClaim, GatewayTokenDefaults.UserTokenUse),
        };
        claims.AddRange(principal.Roles.Select(role => new Claim(GatewayTokenDefaults.RoleClaim, role)));

        // Said only when it is true: a token without the claim is a token that may not name the account.
        if (principal.AnalyticsConsent)
        {
            claims.Add(new Claim(GatewayTokenDefaults.AnalyticsConsentClaim, GatewayTokenDefaults.Granted));
        }

        return Create(claims, audienceService);
    }

    public (string Token, DateTimeOffset ExpiresAt) IssueService(string callerService, string audienceService, string? onBehalfOfAccount)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, GatewayTokenDefaults.ServiceSubject(callerService)),
            new(GatewayTokenDefaults.TokenUseClaim, GatewayTokenDefaults.ServiceTokenUse),
        };

        if (onBehalfOfAccount is not null)
        {
            claims.Add(new Claim(GatewayTokenDefaults.OnBehalfOfAccountClaim, onBehalfOfAccount));
        }

        return Create(claims, audienceService);
    }

    public async Task<ClaimsIdentity?> ValidateUserTokenAsync(string token, string callerService)
    {
        // Exactly the rules a service applies, for the caller's own audience only.
        var validation = GatewayTokenAuthentication.CreateValidationParameters(
            key, [GatewayTokenDefaults.AudienceFor(callerService)], clock);
        var result = await handler.ValidateTokenAsync(token, validation).ConfigureAwait(false);

        return result.IsValid
            && result.ClaimsIdentity.HasClaim(GatewayTokenDefaults.TokenUseClaim, GatewayTokenDefaults.UserTokenUse)
            && result.ClaimsIdentity.FindFirst(JwtRegisteredClaimNames.Sub) is not null
                ? result.ClaimsIdentity
                : null;
    }

    private (string Token, DateTimeOffset ExpiresAt) Create(List<Claim> claims, string audienceService)
    {
        var now = clock.UtcNow;
        var expires = now + lifetime;
        claims.Add(new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")));

        var token = handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = GatewayTokenDefaults.Issuer,
            Audience = GatewayTokenDefaults.AudienceFor(audienceService),
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = credentials,
        });

        return (token, expires);
    }
}

internal sealed class InternalTokenOptionsValidator : IValidateOptions<InternalTokenOptions>
{
    public ValidateOptionsResult Validate(string? name, InternalTokenOptions options)
    {
        var failures = new List<string>();

        if (options.Lifetime <= TimeSpan.Zero || options.Lifetime > GatewayTokenDefaults.MaxLifetime)
        {
            failures.Add($"InternalTokens:Lifetime must be positive and at most {GatewayTokenDefaults.MaxLifetime}.");
        }

        // Never echo key material or a credential into a failure message.
        if (!EcdsaKeys.TryImportPrivateKey(options.SigningKeyPem, out _))
        {
            failures.Add("InternalTokens:SigningKeyPem is not a valid ECDSA P-256 private key.");
        }

        foreach (var (service, secret) in options.ServiceCredentials)
        {
            if (string.IsNullOrWhiteSpace(secret) || secret.Length < 16)
            {
                failures.Add($"InternalTokens:ServiceCredentials:{service} is missing or too short.");
            }
        }

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }
}
