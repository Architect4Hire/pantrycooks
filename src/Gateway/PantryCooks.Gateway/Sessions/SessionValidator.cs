using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.Gateway.Sessions;

/// <summary>
/// Runs on every request that carries a session: ends it at its absolute lifetime and, every
/// <see cref="SessionOptions.RevalidationInterval"/>, asks Identity whether the account still exists, may sign in and
/// has the same security stamp. A password change or reset therefore ends every session. While Identity cannot be
/// reached the session is kept, but only until <see cref="SessionOptions.MaxValidationStaleness"/>; Identity refusing
/// the check ends it at once.
/// </summary>
internal sealed class SessionValidator(
    IdentitySessionClient identity,
    IOptions<SessionOptions> options,
    IClock clock,
    ILogger<SessionValidator> logger)
{
    public async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal!;
        var now = clock.UtcNow;

        var authenticatedAt = SessionClaims.ReadTime(principal, SessionClaims.AuthenticatedAt);
        if (authenticatedAt is null || now - authenticatedAt > options.Value.AbsoluteLifetime)
        {
            await EndAsync(context, "absolute lifetime reached").ConfigureAwait(false);
            return;
        }

        var validatedAt = SessionClaims.ReadTime(principal, SessionClaims.ValidatedAt) ?? authenticatedAt.Value;
        if (now - validatedAt < options.Value.RevalidationInterval)
        {
            return;
        }

        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId))
        {
            await EndAsync(context, "no account").ConfigureAwait(false);
            return;
        }

        var stamp = principal.FindFirstValue(SessionClaims.SecurityStamp) ?? string.Empty;

        SessionCheck check;
        try
        {
            check = await identity.ValidateSessionAsync(accountId, stamp, context.HttpContext.RequestAborted).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HttpRequestException
            || (exception is TaskCanceledException && !context.HttpContext.RequestAborted.IsCancellationRequested))
        {
            // Open only briefly: a session nobody could check is ended once it passes the staleness bound.
            if (now - validatedAt > options.Value.MaxValidationStaleness)
            {
                await EndAsync(context, "could not be checked within the staleness bound").ConfigureAwait(false);
                return;
            }

            logger.LogWarning("Session check for account {AccountId} put off: Identity cannot be reached.", accountId);
            return;
        }

        if (check.Account is null)
        {
            await EndAsync(context, "no longer valid").ConfigureAwait(false);
            return;
        }

        var sessionId = principal.FindFirstValue(SessionClaims.SessionId)!;
        context.ReplacePrincipal(SessionClaims.Create(check.Account, sessionId, authenticatedAt.Value, now));
        context.ShouldRenew = true;
    }

    private async Task EndAsync(CookieValidatePrincipalContext context, string reason)
    {
        logger.LogInformation("Ending session for account {AccountId}: {Reason}.",
            context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), reason);

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme).ConfigureAwait(false); // deletes the ticket
    }
}
