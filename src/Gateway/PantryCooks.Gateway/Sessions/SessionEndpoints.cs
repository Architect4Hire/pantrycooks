using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Gateway.Edge;

namespace PantryCooks.Gateway.Sessions;

public sealed record SignInRequest(string? Email, string? Password);

/// <summary>What the browser may know about its session: never a token, an id or a security stamp.</summary>
public sealed record SessionResponse(bool Authenticated, string? DisplayName);

public sealed record SignInResponse(bool Authenticated, string DisplayName, string RequestToken);

public sealed record AntiforgeryResponse(string RequestToken);

/// <summary>
/// The gateway's own session routes (<c>/bff/…</c>): the gateway owns the session, so signing in and out happen
/// here, not in a service (<c>.claude/rules/gateway.md</c>, "Routing"). An unsafe request has passed the
/// antiforgery check in <see cref="BrowserSession"/> before it reaches these handlers.
/// </summary>
public static class SessionEndpoints
{
    public const string Prefix = "/bff";

    public const string SignInUnavailableCode = "session.signin.unavailable";

    public static WebApplication MapSessionEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var session = app.MapGroup(Prefix);

        // A token for the page to send back with its next unsafe request. Bound to the visitor, signed in or not.
        session.MapGet("/antiforgery", (HttpContext context, IAntiforgery antiforgery) =>
        {
            NoStore(context);
            return Results.Ok(new AntiforgeryResponse(antiforgery.GetAndStoreTokens(context).RequestToken!));
        });

        session.MapGet("/session", (HttpContext context) =>
        {
            NoStore(context);
            return Results.Ok(context.User.Identity?.IsAuthenticated == true
                ? new SessionResponse(true, context.User.Identity.Name)
                : new SessionResponse(false, null));
        });

        session.MapPost("/sign-in", SignInAsync).RequireRateLimiting(EdgePolicy.SignInPolicy);

        session.MapPost("/sign-out", async (HttpContext context) =>
        {
            NoStore(context);
            await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme).ConfigureAwait(false); // deletes the ticket
            return Results.NoContent();
        });

        return app;
    }

    private static async Task<IResult> SignInAsync(
        SignInRequest request, HttpContext context, IdentitySessionClient identity, IAntiforgery antiforgery, IClock clock,
        ILogger<IdentitySessionClient> logger)
    {
        NoStore(context);

        SessionCheck check;
        try
        {
            check = await identity.VerifyCredentialsAsync(request.Email ?? string.Empty, request.Password ?? string.Empty, context.RequestAborted)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HttpRequestException
            || (exception is TaskCanceledException && !context.RequestAborted.IsCancellationRequested))
        {
            logger.LogWarning("Sign-in unavailable: Identity could not check the credentials.");
            return Problem(StatusCodes.Status503ServiceUnavailable, SignInUnavailableCode,
                "Signing in is not working right now. Try again in a moment.", ProblemRetry.Later);
        }

        if (check.Account is null)
        {
            return Problem(StatusCodes.Status400BadRequest, check.ErrorCode ?? "account.signin.failed",
                check.ErrorTitle ?? "Sign-in failed.", ProblemRetry.None);
        }

        var now = clock.UtcNow;
        var principal = SessionClaims.Create(check.Account, Guid.NewGuid().ToString("N"), now, now);
        await StartNewSessionAsync(context, principal, now).ConfigureAwait(false);

        // Antiforgery tokens are bound to the identity; the page needs one for the signed-in one.
        context.User = principal;
        var requestToken = antiforgery.GetAndStoreTokens(context).RequestToken!;

        return Results.Ok(new SignInResponse(true, check.Account.DisplayName, requestToken));
    }

    /// <summary>
    /// A new session on every sign-in, under a new key, with any session the browser already had ended.
    /// </summary>
    /// <remarks>
    /// The cookie handler that read the browser's cookie at the start of this request keeps that session's ticket-store
    /// key, and a sign-in through it writes the new ticket back under the old key (it renews rather than stores). The
    /// old cookie would then open the new session. So the old session is signed out through that handler, which deletes
    /// its ticket and expires its cookie, and the new one is signed in through a handler of a fresh scope, which has not
    /// read the cookie — the request's session cookie is taken out first — and so stores the ticket under a new key
    /// (RP.0.5 review; <c>BrowserSessionTests</c>).
    /// </remarks>
    private static async Task StartNewSessionAsync(HttpContext context, ClaimsPrincipal principal, DateTimeOffset now)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme).ConfigureAwait(false);
        }

        var cookies = context.Request.Cookies
            .Where(cookie => !string.Equals(cookie.Key, SessionOptions.CookieName, StringComparison.Ordinal))
            .Select(cookie => $"{cookie.Key}={cookie.Value}");
        context.Request.Headers.Cookie = string.Join("; ", cookies);

        await using var fresh = context.RequestServices.CreateAsyncScope();
        var handlers = fresh.ServiceProvider.GetRequiredService<IAuthenticationHandlerProvider>();
        var handler = await handlers.GetHandlerAsync(context, CookieAuthenticationDefaults.AuthenticationScheme).ConfigureAwait(false)
            as IAuthenticationSignInHandler
            ?? throw new InvalidOperationException("The session scheme cannot sign in.");

        await handler.SignInAsync(principal,
            new AuthenticationProperties { IsPersistent = true, IssuedUtc = now, AllowRefresh = true }).ConfigureAwait(false);
    }

    internal static IResult Problem(int status, string code, string title, string retry) =>
        Results.Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?>
        {
            ["code"] = code,
            [ProblemRetry.Extension] = retry,
        });

    private static void NoStore(HttpContext context) => context.Response.Headers.CacheControl = "no-store";
}
