using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using PantryCooks.BuildingBlocks.Time;
using Yarp.ReverseProxy.Transforms;
using Yarp.ReverseProxy.Transforms.Builder;

namespace PantryCooks.Gateway.Sessions;

/// <summary>
/// Reads the session from Identity again, in this request, after a route the session's own contents depend on
/// answered successfully — today only <c>PUT /api/v1/me/consent</c>, which is where a person says yes or no to
/// <c>analytics</c> (RP.0.8, PC-47; RP.0.11).
/// </summary>
/// <remarks>
/// <para>
/// Without it the ticket's answer, and so the consent claim on every user token minted from it, would be up to
/// <see cref="SessionOptions.RevalidationInterval"/> out of date — five minutes in which a withdrawal is not yet
/// honoured and a service could still record the account's name. The refresh runs as a response transform, before
/// the proxied response is written, which is the last moment a new session cookie may still be set.
/// </para>
/// <para>
/// It is session management, not business logic: the gateway asks Identity the same question it asks on every
/// session check and keeps the answer in its own ticket. It reads nothing from the response body and decides
/// nothing about consent. A route asks for it by declaring <c>Metadata.RefreshSession</c>, so no path is named
/// here (<c>.claude/rules/gateway.md</c>).
/// </para>
/// </remarks>
public static class SessionRefresh
{
    /// <summary>The route metadata that asks for the refresh: <c>"RefreshSession": "true"</c>.</summary>
    public const string MetadataKey = "RefreshSession";

    public static IReverseProxyBuilder AddSessionRefreshTransform(this IReverseProxyBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.AddTransforms(context =>
        {
            if (!AsksForRefresh(context))
            {
                return;
            }

            context.AddResponseTransform(RefreshAsync);
        });
    }

    internal static bool AsksForRefresh(TransformBuilderContext context) =>
        context.Route.Metadata is { } metadata
        && metadata.TryGetValue(MetadataKey, out var asked)
        && bool.TryParse(asked, out var refresh)
        && refresh;

    private static async ValueTask RefreshAsync(ResponseTransformContext transform)
    {
        var context = transform.HttpContext;

        // Only a change that was accepted, and only for a session there is something to refresh.
        if (HttpMethods.IsGet(context.Request.Method)
            || HttpMethods.IsHead(context.Request.Method)
            || context.Response.StatusCode is < 200 or >= 300
            || context.Response.HasStarted
            || context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var sessionId = context.User.FindFirstValue(SessionClaims.SessionId);
        var authenticatedAt = SessionClaims.ReadTime(context.User, SessionClaims.AuthenticatedAt);
        if (sessionId is null
            || authenticatedAt is null
            || !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId))
        {
            return;
        }

        var services = context.RequestServices;
        var logger = services.GetRequiredService<ILogger<IdentitySessionClient>>();

        SessionCheck check;
        try
        {
            check = await services.GetRequiredService<IdentitySessionClient>()
                .ValidateSessionAsync(accountId, context.User.FindFirstValue(SessionClaims.SecurityStamp) ?? string.Empty, context.RequestAborted)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HttpRequestException or System.Text.Json.JsonException
            || (exception is TaskCanceledException && !context.RequestAborted.IsCancellationRequested))
        {
            // The write has already committed, so nothing here may fail the request: an unreachable Identity, and an
            // answer that could not be read, both lose the refresh only. The ordinary session check picks the change
            // up within the revalidation interval.
            logger.LogWarning(exception, "The session could not be refreshed after a change; the next check will pick it up.");
            return;
        }

        // A session Identity now refuses is not ended here: the next request's check ends it, with its own reason.
        if (check.Account is null || check.Account.AnalyticsConsent == SessionClaims.HasAnalyticsConsent(context.User))
        {
            return;
        }

        var now = services.GetRequiredService<IClock>().UtcNow;
        await context.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            SessionClaims.Create(check.Account, sessionId, authenticatedAt.Value, now),
            new AuthenticationProperties { IsPersistent = true, IssuedUtc = now, AllowRefresh = true })
            .ConfigureAwait(false);
    }
}
