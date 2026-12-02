using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.BuildingBlocks.Auth;

/// <summary>A service's settings for validating gateway-signed tokens (section <c>GatewayToken</c>).</summary>
public sealed class GatewayTokenValidationOptions
{
    /// <summary>SubjectPublicKeyInfo PEM of the gateway's ECDSA P-256 signing key. Public; not a secret.</summary>
    public string PublicKeyPem { get; set; } = string.Empty;
}

/// <summary>
/// The only authentication a service accepts: a gateway-signed ES256 token for <b>its own</b> audience, with the
/// gateway's issuer and a lifetime of at most <see cref="GatewayTokenDefaults.MaxLifetime"/>
/// (<c>.claude/rules/auth.md</c>, "Gateway-to-service trust").
/// </summary>
/// <remarks>
/// <para>
/// Which <i>kind</i> of token a route takes is decided by the route, not by the controller: anything under
/// <c>/internal/</c> takes only a service token (<c>token_use=service</c>), and every product route only a user
/// token (<c>token_use=user</c>). Both are the default policy, so a controller that forgets an attribute is still
/// protected, and a public read opts out explicitly with <c>[AllowAnonymous]</c>.
/// </para>
/// </remarks>
public static class GatewayTokenAuthentication
{
    /// <summary>The default policy: authenticated, with the token kind the route requires.</summary>
    public const string GatewayTokenPolicy = "gateway-token";

    /// <summary>The path prefix of service-to-service routes, which take only service tokens.</summary>
    public const string InternalPathPrefix = "/internal";

    /// <summary>
    /// The prefix of internal session routes, which take only the gateway's service token
    /// (<c>.claude/rules/auth.md</c>, "Gateway-to-service trust").
    /// </summary>
    public const string InternalSessionPathPrefix = "/api/v1/internal";

    public static TBuilder AddGatewayTokenAuthentication<TBuilder>(this TBuilder builder, string service)
        where TBuilder : IHostApplicationBuilder
    {
        var audience = GatewayTokenDefaults.AudienceFor(service);

        builder.Services.AddApplicationTime();
        builder.Services.AddHttpContextAccessor();

        builder.Services.AddOptions<GatewayTokenValidationOptions>()
            .Bind(builder.Configuration.GetSection(GatewayTokenDefaults.ConfigurationSection))
            .Validate(options => EcdsaKeys.TryImportPublicKey(options.PublicKeyPem, out _),
                "GatewayToken:PublicKeyPem must be the gateway's ECDSA P-256 public key.")
            .ValidateOnStart();

        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<GatewayTokenValidationOptions>, IClock>((bearer, keyOptions, clock) =>
            {
                EcdsaKeys.TryImportPublicKey(keyOptions.Value.PublicKeyPem, out var key);

                bearer.MapInboundClaims = false;
                bearer.RequireHttpsMetadata = false; // no metadata endpoint: the key is configured locally
                bearer.TokenValidationParameters = CreateValidationParameters(key, [audience], clock);
            });

        builder.Services.AddSingleton<IAuthorizationHandler, TokenUseHandler>();
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy(GatewayTokenPolicy, policy => policy
                .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser()
                .AddRequirements(new TokenUseRequirement()))
            .SetDefaultPolicy(new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser()
                .AddRequirements(new TokenUseRequirement())
                .Build());

        builder.Services.AddScoped<ICurrentCaller, CurrentCaller>();
        builder.Services.AddHostedService<InternalRouteGuard>();

        return builder;
    }

    /// <summary>
    /// Validation for gateway-signed tokens: issuer, one of <paramref name="audiences"/>, ES256 only, signed, and a
    /// lifetime the cap allows. Shared with the gateway, which validates a user token presented for a service
    /// call on a user's behalf with exactly these rules.
    /// </summary>
    public static TokenValidationParameters CreateValidationParameters(
        SecurityKey? key, IEnumerable<string> audiences, IClock clock) => new()
        {
            ValidIssuer = GatewayTokenDefaults.Issuer,
            ValidAudiences = audiences,
            IssuerSigningKey = key,
            ValidAlgorithms = [GatewayTokenDefaults.Algorithm],
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ValidateLifetime = true,
            LifetimeValidator = (notBefore, expires, _, parameters) =>
                ValidateLifetime(notBefore, expires, parameters, clock.UtcNow.UtcDateTime),
            ClockSkew = GatewayTokenDefaults.ClockSkew,
            NameClaimType = JwtRegisteredClaimNames.Sub,
            RoleClaimType = GatewayTokenDefaults.RoleClaim,
        };

    /// <summary>
    /// Maps the service's controllers behind the default policy: every action needs a gateway token of the kind
    /// its route takes, unless it says <c>[AllowAnonymous]</c>.
    /// </summary>
    public static ControllerActionEndpointConventionBuilder MapAuthenticatedControllers(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapControllers().RequireAuthorization(GatewayTokenPolicy);

    /// <summary>Standard lifetime checks plus the cap.</summary>
    private static bool ValidateLifetime(
        DateTime? notBefore, DateTime? expires, TokenValidationParameters parameters, DateTime now)
    {
        if (notBefore is null || expires is null || expires - notBefore > GatewayTokenDefaults.MaxLifetime)
        {
            return false;
        }

        return notBefore.Value - parameters.ClockSkew <= now && now <= expires.Value + parameters.ClockSkew;
    }

    internal static bool IsInternalPath(PathString path) =>
        path.StartsWithSegments(InternalPathPrefix, StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments(InternalSessionPathPrefix, StringComparison.OrdinalIgnoreCase);
}

/// <summary>The token's kind matches the route: service tokens on <c>/internal/</c>, user tokens elsewhere.</summary>
public sealed class TokenUseRequirement : IAuthorizationRequirement;

internal sealed class TokenUseHandler(IHttpContextAccessor accessor) : AuthorizationHandler<TokenUseRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, TokenUseRequirement requirement)
    {
        var httpContext = context.Resource as HttpContext ?? accessor.HttpContext;
        if (httpContext is null)
        {
            return Task.CompletedTask;
        }

        var required = GatewayTokenAuthentication.IsInternalPath(httpContext.Request.Path)
            ? GatewayTokenDefaults.ServiceTokenUse
            : GatewayTokenDefaults.UserTokenUse;

        if (context.User.HasClaim(GatewayTokenDefaults.TokenUseClaim, required))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
