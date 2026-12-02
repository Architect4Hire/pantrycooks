using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using PantryCooks.Gateway.InternalTokens;
using PantryCooks.Identity.Contracts;

namespace PantryCooks.Gateway.Sessions;

/// <summary>Either the session's account, or Identity's stable refusal code and the words to show for it.</summary>
public sealed record SessionCheck(SessionAccount? Account, string? ErrorCode, string? ErrorTitle);

/// <summary>
/// Calls Identity's internal session routes with a service token the gateway mints for itself
/// (<c>.claude/rules/auth.md</c>, "Gateway-to-service trust"). No retries: checking a password twice would count a
/// wrong one twice toward lockout.
/// </summary>
public sealed class IdentitySessionClient(HttpClient http, IInternalTokenIssuer tokens)
{
    /// <summary>The service name the gateway's own service token carries; Identity accepts session calls from it alone.</summary>
    public const string CallerName = IdentityService.SessionCaller;

    /// <summary>The code used when Identity refuses even to check a session (401, 403, 404).</summary>
    public const string SessionUnverifiableCode = "session.unverifiable";

    public Task<SessionCheck> VerifyCredentialsAsync(string email, string password, CancellationToken cancellationToken) =>
        PostAsync(IdentitySessionRoutes.VerifyCredentials, new VerifyCredentialsRequest(email, password), failClosed: false, cancellationToken);

    /// <summary>
    /// Fails closed: if Identity refuses the gateway (401, 403) or the route is missing (404), the session is
    /// reported invalid rather than kept, so a misconfiguration cannot quietly switch off revocation.
    /// </summary>
    public Task<SessionCheck> ValidateSessionAsync(Guid accountId, string securityStamp, CancellationToken cancellationToken) =>
        PostAsync(IdentitySessionRoutes.ValidateSession, new ValidateSessionRequest(accountId, securityStamp), failClosed: true, cancellationToken);

    /// <exception cref="HttpRequestException">Identity could not be reached, or answered unexpectedly.</exception>
    private async Task<SessionCheck> PostAsync(string path, object body, bool failClosed, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        var (token, _) = tokens.IssueService(CallerName, IdentityService.Name, onBehalfOfAccount: null);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);

        if (response.IsSuccessStatusCode)
        {
            var account = await response.Content.ReadFromJsonAsync<SessionAccount>(cancellationToken).ConfigureAwait(false)
                ?? throw new HttpRequestException("Identity returned an empty session account.");
            return new SessionCheck(account, null, null);
        }

        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken).ConfigureAwait(false);
            return new SessionCheck(
                null,
                problem.TryGetProperty("code", out var code) ? code.GetString() : null,
                problem.TryGetProperty("title", out var title) ? title.GetString() : null);
        }

        if (failClosed && response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
        {
            return new SessionCheck(null, SessionUnverifiableCode, "The session could not be checked.");
        }

        throw new HttpRequestException($"Identity's session route answered {(int)response.StatusCode}.", null, response.StatusCode);
    }
}
