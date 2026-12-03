using System.Net.Http.Headers;
using System.Security.Claims;
using PantryCooks.Gateway.Sessions;
using Yarp.ReverseProxy.Transforms;

namespace PantryCooks.Gateway.InternalTokens;

/// <summary>
/// Puts the only credential a service accepts on a proxied API request: a user token minted here for the session,
/// for the audience of the service the route belongs to (<c>.claude/rules/auth.md</c>, "Gateway-to-service trust").
/// </summary>
/// <remarks>
/// <para>
/// A route says which service it belongs to with its <c>Metadata.Service</c>, the same name as its audience. A
/// route without one (the SSR host, the web host) gets no token and is not given the session at all.
/// </para>
/// <para>
/// Any <c>Authorization</c> the caller sent is gone before this runs (the route's own transforms remove it) and
/// is cleared again here, so the only token that can reach a service is one this gateway minted. An anonymous
/// request reaches the service with no token, and only an <c>[AllowAnonymous]</c> action answers it.
/// </para>
/// </remarks>
public static class UserTokenTransform
{
    public const string ServiceMetadataKey = "Service";

    public static IReverseProxyBuilder AddUserTokenTransform(this IReverseProxyBuilder builder) =>
        builder.AddTransforms(context =>
        {
            // Decided per route when the route is built, never by a request.
            if (context.Route.Metadata is null
                || !context.Route.Metadata.TryGetValue(ServiceMetadataKey, out var service)
                || string.IsNullOrWhiteSpace(service))
            {
                return;
            }

            context.AddRequestTransform(transform =>
            {
                transform.ProxyRequest.Headers.Authorization = null;

                if (SessionPrincipalFrom(transform.HttpContext.User) is { } principal)
                {
                    var issuer = transform.HttpContext.RequestServices.GetRequiredService<IInternalTokenIssuer>();
                    var (token, _) = issuer.IssueUser(principal, service);
                    transform.ProxyRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                }

                return ValueTask.CompletedTask;
            });
        });

    /// <summary>The session's principal for a signed-in request; null for an anonymous one.</summary>
    internal static SessionPrincipal? SessionPrincipalFrom(ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var accountId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        var sessionId = user.FindFirstValue(SessionClaims.SessionId);
        if (string.IsNullOrEmpty(accountId) || string.IsNullOrEmpty(sessionId))
        {
            return null;
        }

        return new SessionPrincipal(
            accountId,
            sessionId,
            [.. user.FindAll(ClaimTypes.Role).Select(claim => claim.Value)],
            SessionClaims.HasAnalyticsConsent(user));
    }
}
