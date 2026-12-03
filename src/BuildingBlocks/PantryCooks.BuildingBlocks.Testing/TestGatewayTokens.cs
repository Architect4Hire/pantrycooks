using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PantryCooks.BuildingBlocks.Auth;

namespace PantryCooks.BuildingBlocks.Testing;

/// <summary>
/// Gateway tokens for a service's API tests, signed with a throwaway key: the service is given
/// <see cref="PublicKeyPem"/> as <c>GatewayToken:PublicKeyPem</c> and accepts what this mints exactly as it would
/// accept the gateway's.
/// </summary>
public sealed class TestGatewayTokens : IDisposable
{
    private readonly ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly JsonWebTokenHandler handler = new();

    public string PublicKeyPem => key.ExportSubjectPublicKeyInfoPem();

    public string PrivateKeyPem => key.ExportPkcs8PrivateKeyPem();

    /// <summary>A user token for one service's audience.</summary>
    public string User(string audienceService, string accountId, DateTimeOffset now, TimeSpan? lifetime = null, string? issuer = null) =>
        Create(audienceService, now, lifetime, issuer,
            new Claim(JwtRegisteredClaimNames.Sub, accountId),
            new Claim(GatewayTokenDefaults.SessionIdClaim, "test-session"),
            new Claim(GatewayTokenDefaults.TokenUseClaim, GatewayTokenDefaults.UserTokenUse));

    /// <summary>A user token carrying platform roles, as the gateway mints one for a session that holds them.</summary>
    public string UserWithRoles(string audienceService, string accountId, DateTimeOffset now, params string[] roles) =>
        Create(audienceService, now, null, null,
            [
                new Claim(JwtRegisteredClaimNames.Sub, accountId),
                new Claim(GatewayTokenDefaults.SessionIdClaim, "test-session"),
                new Claim(GatewayTokenDefaults.TokenUseClaim, GatewayTokenDefaults.UserTokenUse),
                .. roles.Select(role => new Claim(GatewayTokenDefaults.RoleClaim, role)),
            ]);

    /// <summary>A service token from <paramref name="callerService"/> for one service's audience.</summary>
    public string Service(string audienceService, string callerService, DateTimeOffset now, string? onBehalfOfAccount = null)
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

        return Create(audienceService, now, null, null, [.. claims]);
    }

    private string Create(string audienceService, DateTimeOffset now, TimeSpan? lifetime, string? issuer, params Claim[] claims) =>
        handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer ?? GatewayTokenDefaults.Issuer,
            Audience = GatewayTokenDefaults.AudienceFor(audienceService),
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = (now + (lifetime ?? GatewayTokenDefaults.DefaultLifetime)).UtcDateTime,
            SigningCredentials = new SigningCredentials(new ECDsaSecurityKey(key), SecurityAlgorithms.EcdsaSha256),
        });

    public void Dispose() => key.Dispose();
}
