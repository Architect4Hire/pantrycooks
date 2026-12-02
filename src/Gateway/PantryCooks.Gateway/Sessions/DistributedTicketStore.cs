using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;

namespace PantryCooks.Gateway.Sessions;

/// <summary>
/// Keeps session tickets on the server, in Redis, under the gateway's own key prefix (<c>gateway:session:</c>,
/// <c>.claude/rules/tenancy.md</c>, "Caching"). The browser's cookie carries only the protected session id, so
/// deleting the entry ends the session everywhere.
/// </summary>
internal sealed class DistributedTicketStore(IDistributedCache cache, IOptions<SessionOptions> options) : ITicketStore
{
    private const string KeyPrefix = "gateway:session:";

    public async Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        var sessionId = ticket.Principal.FindFirst(SessionClaims.SessionId)?.Value
            ?? throw new InvalidOperationException("A session ticket carries a session id.");

        await RenewAsync(sessionId, ticket).ConfigureAwait(false);
        return sessionId;
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket)
    {
        var authenticatedAt = SessionClaims.ReadTime(ticket.Principal, SessionClaims.AuthenticatedAt)
            ?? throw new InvalidOperationException("A session ticket carries the time it was signed in.");

        return cache.SetAsync(KeyPrefix + key, TicketSerializer.Default.Serialize(ticket), new DistributedCacheEntryOptions
        {
            SlidingExpiration = options.Value.IdleTimeout,
            AbsoluteExpiration = authenticatedAt + options.Value.AbsoluteLifetime,
        });
    }

    public async Task<AuthenticationTicket?> RetrieveAsync(string key)
    {
        var bytes = await cache.GetAsync(KeyPrefix + key).ConfigureAwait(false);
        return bytes is null ? null : TicketSerializer.Default.Deserialize(bytes);
    }

    public Task RemoveAsync(string key) => cache.RemoveAsync(KeyPrefix + key);
}
