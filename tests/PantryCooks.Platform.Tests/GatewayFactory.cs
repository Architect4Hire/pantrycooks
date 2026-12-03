extern alias Gateway;

using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Xml.Linq;
using Gateway::PantryCooks.Gateway.Sessions;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Identity.Contracts;
using Yarp.ReverseProxy.Forwarder;

namespace PantryCooks.Platform.Tests;

/// <summary>
/// The gateway as a test host, with the configuration the AppHost would give it: a signing key generated for the
/// test run and two services' credentials. Without them it refuses to start, as it should. Redis is replaced by
/// memory (the session tickets and the key ring), and Identity's internal session API by <see cref="StubIdentity"/>.
/// </summary>
internal static class GatewayFactory
{
    public const string RecipesSecret = "recipes-credential-for-tests-0001";
    public const string SearchSecret = "search-credential-for-tests-00002";

    private static readonly Lazy<ECDsa> Key = new(() => ECDsa.Create(ECCurve.NamedCurves.nistP256));

    public static ECDsa SigningKey => Key.Value;

    /// <param name="internalPort">
    /// The internal endpoint's port. A test server's connections report local port 0, so 0 is "this request
    /// came in on the internal endpoint" and any other value is "it came in on the public one"; null is no
    /// internal endpoint at all.
    /// </param>
    /// <param name="identity">What answers for Identity's internal session routes; one that knows nobody by default.</param>
    /// <param name="settings">Further configuration, as the AppHost or a deployment would give it.</param>
    /// <param name="clock">The gateway's clock, when a test moves time; the system's otherwise.</param>
    /// <param name="destination">
    /// What answers the services the gateway proxies to, for a test that reads what the gateway forwarded. Without
    /// one, a proxied route has nowhere to go and fails as it would in a run with the service down.
    /// </param>
    public static WebApplicationFactory<Gateway::Program> Create(
        int? internalPort = null,
        StubIdentity? identity = null,
        IReadOnlyDictionary<string, string>? settings = null,
        SettableClock? clock = null,
        StubDestination? destination = null) =>
        new WebApplicationFactory<Gateway::Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("InternalTokens:SigningKeyPem", SigningKey.ExportPkcs8PrivateKeyPem());
            builder.UseSetting("InternalTokens:ServiceCredentials:recipes", RecipesSecret);
            builder.UseSetting("InternalTokens:ServiceCredentials:search", SearchSecret);

            // Recipes may read Search; nothing may read Recipes.
            builder.UseSetting("InternalTokens:AllowedAudiences:recipes:0", "search");

            // Never connected to: the cache and the key ring are replaced below. Aspire's client wants a value.
            builder.UseSetting($"ConnectionStrings:{BrowserSession.CacheResourceName}", "localhost:1,abortConnect=false,connectTimeout=50");

            // Where service discovery finds Identity; the stub answers whatever is sent there.
            builder.UseSetting($"services:{BrowserSession.IdentityResourceName}:https:0", "https://identity.test");

            if (internalPort is int port)
            {
                builder.UseSetting("INTERNAL_HTTP_PORT", port.ToString(CultureInfo.InvariantCulture));
            }

            foreach (var (key, value) in settings ?? new Dictionary<string, string>())
            {
                builder.UseSetting(key, value);
            }

            var stub = identity ?? new StubIdentity();
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IDistributedCache>();
                services.AddDistributedMemoryCache();
                services.PostConfigure<KeyManagementOptions>(options => options.XmlRepository = new MemoryXmlRepository());

                services.AddHttpClient<IdentitySessionClient>().ConfigurePrimaryHttpMessageHandler(() => stub);

                if (clock is not null)
                {
                    services.RemoveAll<IClock>();
                    services.AddSingleton<IClock>(clock);
                }

                if (destination is not null)
                {
                    services.RemoveAll<IForwarderHttpClientFactory>();
                    services.AddSingleton<IForwarderHttpClientFactory>(new StubForwarderFactory(destination));
                }
            });
        });

    /// <summary>A key ring that lives as long as the test host: the in-memory stand-in for the one kept in Redis.</summary>
    private sealed class MemoryXmlRepository : IXmlRepository
    {
        private readonly ConcurrentQueue<XElement> elements = new();

        public IReadOnlyCollection<XElement> GetAllElements() => [.. elements.Select(element => new XElement(element))];

        public void StoreElement(XElement element, string friendlyName) => elements.Enqueue(new XElement(element));
    }
}

/// <summary>
/// Identity's internal session API as the gateway sees it: accounts by email and password, each with a security
/// stamp a test can rotate, and a record of every call and the token it carried.
/// </summary>
internal sealed class StubIdentity : HttpMessageHandler
{
    private readonly ConcurrentDictionary<string, (string Password, SessionAccount Account)> accounts = new(StringComparer.OrdinalIgnoreCase);

    public ConcurrentQueue<(string Path, string? Authorization)> Calls { get; } = new();

    /// <summary>Set to answer every call as a service that cannot be reached.</summary>
    public bool Down { get; set; }

    /// <summary>Set to refuse a session check outright, as Identity would refuse a caller it does not accept.</summary>
    public HttpStatusCode? RefuseChecksWith { get; set; }

    public SessionAccount Add(string email, string password, string displayName, params string[] roles)
    {
        var account = new SessionAccount(Guid.NewGuid(), displayName, roles, Guid.NewGuid().ToString("N"));
        accounts[email] = (password, account);
        return account;
    }

    /// <summary>What a consent decision does: Identity reports the new answer from the next call on (RP.0.11).</summary>
    public void SetAnalyticsConsent(string email, bool granted)
    {
        var (password, account) = accounts[email];
        accounts[email] = (password, account with { AnalyticsConsent = granted });
    }

    /// <summary>What a password change or reset does: every session signed in under the old stamp ends.</summary>
    public void RotateStamp(string email)
    {
        var (password, account) = accounts[email];
        accounts[email] = (password, account with { SecurityStamp = Guid.NewGuid().ToString("N") });
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath.TrimStart('/');
        Calls.Enqueue((path, request.Headers.Authorization?.ToString()));

        if (Down)
        {
            throw new HttpRequestException("Identity is down.");
        }

        if (path == IdentitySessionRoutes.VerifyCredentials)
        {
            var credentials = (await request.Content!.ReadFromJsonAsync<VerifyCredentialsRequest>(cancellationToken))!;
            return accounts.TryGetValue(credentials.Email ?? string.Empty, out var entry) && entry.Password == credentials.Password
                ? JsonContent(HttpStatusCode.OK, entry.Account)
                : Problem("account.signin.failed", "That email and password did not match.");
        }

        if (path == IdentitySessionRoutes.ValidateSession && RefuseChecksWith is { } refusal)
        {
            return new HttpResponseMessage(refusal);
        }

        if (path == IdentitySessionRoutes.ValidateSession)
        {
            var session = (await request.Content!.ReadFromJsonAsync<ValidateSessionRequest>(cancellationToken))!;
            var current = accounts.Values.Select(entry => entry.Account).FirstOrDefault(account => account.AccountId == session.AccountId);
            return current is not null && current.SecurityStamp == session.SecurityStamp
                ? JsonContent(HttpStatusCode.OK, current)
                : Problem("account.session.invalid", "The session is no longer valid.");
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static HttpResponseMessage JsonContent<T>(HttpStatusCode status, T body) =>
        new(status) { Content = System.Net.Http.Json.JsonContent.Create(body) };

    private static HttpResponseMessage Problem(string code, string title) =>
        JsonContent(HttpStatusCode.BadRequest, new Dictionary<string, object> { ["code"] = code, ["title"] = title, ["status"] = 400 });
}

/// <summary>A clock a test moves by hand.</summary>
internal sealed class SettableClock : IClock
{
    public DateTimeOffset UtcNow { get; private set; } = DateTimeOffset.UtcNow;

    public void Advance(TimeSpan by) => UtcNow += by;
}

/// <summary>
/// A service the gateway proxies to: it answers every request with an empty object and records the path and the
/// token the gateway attached, which is what a test reads it for.
/// </summary>
internal sealed class StubDestination : HttpMessageHandler
{
    public ConcurrentQueue<(string Path, string Method, string? Authorization)> Forwarded { get; } = new();

    /// <summary>The status the next request is answered with.</summary>
    public HttpStatusCode Answer { get; set; } = HttpStatusCode.OK;

    public (string Path, string Method, string? Authorization) Last => Forwarded.Last();

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Forwarded.Enqueue((request.RequestUri!.AbsolutePath, request.Method.Method, request.Headers.Authorization?.ToString()));

        return Task.FromResult(new HttpResponseMessage(Answer)
        {
            Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json"),
            RequestMessage = request,
        });
    }
}

/// <summary>Hands YARP the stub destination instead of a socket.</summary>
internal sealed class StubForwarderFactory(StubDestination destination) : IForwarderHttpClientFactory
{
    public HttpMessageInvoker CreateClient(ForwarderHttpClientContext context) => new(destination, disposeHandler: false);
}
