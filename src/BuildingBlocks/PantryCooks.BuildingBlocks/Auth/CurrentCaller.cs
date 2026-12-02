using System.Security.Claims;
using Microsoft.AspNetCore.Http;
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

    bool IsUser { get; }

    bool IsService { get; }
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
