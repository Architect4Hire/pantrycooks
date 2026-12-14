using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.JsonWebTokens;

namespace PantryCooks.BuildingBlocks.Auth;

/// <summary>
/// Who the current request is from, read from the validated gateway token and nothing else. An account id is
/// never taken from a body, query string or header (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </summary>
public interface ICurrentCaller
{
    /// <summary>
    /// The account the request acts for: the subject of a user token, or the signed on-behalf-of account of a
    /// service token. Null for an anonymous request and for a service acting as itself.
    /// </summary>
    string? AccountId { get; }

    /// <summary>The calling service's name on a service token; null otherwise.</summary>
    string? ServiceName { get; }

    /// <summary>
    /// The platform roles the gateway's user token carries (<c>.claude/rules/auth.md</c>, "Identity"): none for an
    /// anonymous request and none for a service token, which never acts in a role. Read by the admin audit log, to
    /// write down which role an action was taken in (RP.3.1), and by nothing that decides access — a route's own
    /// <c>[Authorize(Roles = …)]</c> does that.
    /// </summary>
    IReadOnlyList<string> PlatformRoles { get; }

    bool IsUser { get; }

    bool IsService { get; }

    /// <summary>
    /// Whether the gateway's token says this account consented to <c>analytics</c> (RP.0.8, PC-47). False for an
    /// anonymous request, for a service token, and whenever the claim is absent — unset behaves as denied. Read by
    /// <c>IAnalyticsSubject</c> and by nothing else: it decides only whether a recorded event names the account.
    /// </summary>
    bool HasAnalyticsConsent { get; }
}

internal sealed class CurrentCaller(IHttpContextAccessor accessor) : ICurrentCaller
{
    private ClaimsPrincipal? User => accessor.HttpContext?.User is { Identity.IsAuthenticated: true } user ? user : null;

    private string? TokenUse => User?.FindFirst(GatewayTokenDefaults.TokenUseClaim)?.Value;

    public bool IsUser => TokenUse == GatewayTokenDefaults.UserTokenUse;

    public bool IsService => TokenUse == GatewayTokenDefaults.ServiceTokenUse;

    public string? AccountId =>
        IsUser ? User!.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
        : IsService ? User!.FindFirst(GatewayTokenDefaults.OnBehalfOfAccountClaim)?.Value
        : null;

    public bool HasAnalyticsConsent =>
        IsUser && User!.HasClaim(GatewayTokenDefaults.AnalyticsConsentClaim, GatewayTokenDefaults.Granted);

    public IReadOnlyList<string> PlatformRoles =>
        IsUser
            ? [.. User!.FindAll(GatewayTokenDefaults.RoleClaim).Select(claim => claim.Value).Distinct(StringComparer.Ordinal)]
            : [];

    public string? ServiceName
    {
        get
        {
            var subject = IsService ? User!.FindFirst(JwtRegisteredClaimNames.Sub)?.Value : null;
            return subject is not null && subject.StartsWith(GatewayTokenDefaults.ServiceSubjectPrefix, StringComparison.Ordinal)
                ? subject[GatewayTokenDefaults.ServiceSubjectPrefix.Length..]
                : null;
        }
    }
}

public static class CurrentCallerServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="ICurrentCaller"/> over the request's validated token, unless the host has registered
    /// one of its own. Called by <c>AddGatewayTokenAuthentication</c> for a service's Api, and by the building
    /// blocks' persistence so that code below HTTP — the analytics recorder — can read who is calling in a test
    /// host too.
    /// </summary>
    public static IServiceCollection AddCurrentCaller(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHttpContextAccessor();
        services.TryAddScoped<ICurrentCaller, CurrentCaller>();
        return services;
    }
}
