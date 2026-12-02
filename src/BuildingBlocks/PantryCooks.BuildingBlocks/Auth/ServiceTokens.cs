using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.BuildingBlocks.Auth;

/// <summary>
/// The gateway's internal token endpoint: a service presents its own credential and asks for a
/// <c>token_use=service</c> token for one callee's audience (<c>.claude/rules/auth.md</c>; the owner confirmed the
/// gateway as issuer for RP.0.3). It is served on the gateway's internal endpoint only, which no browser reaches.
/// </summary>
public static class ServiceTokenEndpoint
{
    public const string Path = "/internal/v1/tokens";

    /// <summary>The gateway's named Aspire endpoint that serves <see cref="Path"/>, and nothing a browser can reach.</summary>
    public const string EndpointName = "internal";

    /// <summary>Service discovery's address for that endpoint.</summary>
    public const string DefaultAddress = "http://_internal.gateway";
}

/// <param name="Audience">The callee's service name, e.g. <c>recipes</c>.</param>
/// <param name="OnBehalfOf">
/// The user token the caller received from the gateway, when the call is made for that user. The gateway validates
/// it and copies its subject into the signed <c>acct</c> claim; nothing else of it travels.
/// </param>
public sealed record ServiceTokenRequest(string Audience, string? OnBehalfOf);

public sealed record ServiceTokenResponse(string AccessToken, DateTimeOffset ExpiresAt);

/// <summary>This service's identity at the gateway's token endpoint (section <c>ServiceIdentity</c>).</summary>
public sealed class ServiceIdentityOptions
{
    public const string SectionName = "ServiceIdentity";

    /// <summary>This service's name, as its audience and its token subject use it.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The per-service credential (<c>service-credential-&lt;service&gt;</c>). A secret.</summary>
    public string Secret { get; set; } = string.Empty;

    /// <summary>Where the gateway's internal token endpoint is; service discovery resolves it.</summary>
    public string TokenEndpoint { get; set; } = ServiceTokenEndpoint.DefaultAddress;
}

/// <summary>Obtains and caches the service tokens this service presents to others.</summary>
public interface IServiceTokenSource
{
    /// <summary>A token for <paramref name="audience"/>, for this service alone or on a user's behalf.</summary>
    ValueTask<string> GetAsync(string audience, string? onBehalfOfUserToken, CancellationToken cancellationToken);
}

internal sealed class ServiceTokenSource(
    IHttpClientFactory clients, IOptions<ServiceIdentityOptions> options, IClock clock) : IServiceTokenSource
{
    internal const string ClientName = "pantrycooks-service-tokens";

    /// <summary>A token is replaced this long before it expires, so one is never presented as it lapses.</summary>
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromSeconds(20);

    private readonly ConcurrentDictionary<string, ServiceTokenResponse> cache = new(StringComparer.Ordinal);

    public async ValueTask<string> GetAsync(string audience, string? onBehalfOfUserToken, CancellationToken cancellationToken)
    {
        // Keyed by a hash of the user token, never the token: the cache must not become a store of them.
        var key = onBehalfOfUserToken is null
            ? audience
            : audience + "|" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(onBehalfOfUserToken)));

        if (cache.TryGetValue(key, out var cached) && cached.ExpiresAt - RefreshMargin > clock.UtcNow)
        {
            return cached.AccessToken;
        }

        var identity = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(identity.TokenEndpoint), ServiceTokenEndpoint.Path))
        {
            Content = JsonContent.Create(new ServiceTokenRequest(audience, onBehalfOfUserToken)),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{identity.Name}:{identity.Secret}")));

        using var response = await clients.CreateClient(ClientName).SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var token = await response.Content.ReadFromJsonAsync<ServiceTokenResponse>(cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The gateway's token endpoint answered with no token.");

        PruneExpired();
        cache[key] = token;
        return token.AccessToken;
    }

    private void PruneExpired()
    {
        var now = clock.UtcNow;
        foreach (var (key, token) in cache)
        {
            if (token.ExpiresAt <= now)
            {
                cache.TryRemove(key, out _);
            }
        }
    }
}

/// <summary>
/// Attaches a service token for one callee to every request a typed internal client sends. Inside a user's
/// request the token carries that user's account as a signed claim; anywhere else (an event consumer, a job) the
/// service acts as itself.
/// </summary>
internal sealed class ServiceTokenHandler(string audience, IServiceTokenSource tokens, IHttpContextAccessor accessor)
    : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var token = await tokens.GetAsync(audience, InboundUserToken(), cancellationToken).ConfigureAwait(false);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The bearer token of the current request, when it is a validated user token.</summary>
    private string? InboundUserToken()
    {
        var context = accessor.HttpContext;
        if (context?.User.HasClaim(GatewayTokenDefaults.TokenUseClaim, GatewayTokenDefaults.UserTokenUse) is not true)
        {
            return null;
        }

        var header = context.Request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header["Bearer ".Length..].Trim() : null;
    }
}

public static class ServiceTokenServiceCollectionExtensions
{
    /// <summary>The longest one synchronous internal read may take, retries included.</summary>
    public static readonly TimeSpan InternalCallTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Registers this service's identity at the gateway and the token source its internal clients use. The
    /// credential comes from the AppHost's <c>service-credential-&lt;service&gt;</c> parameter.
    /// </summary>
    public static TBuilder AddServiceIdentity<TBuilder>(this TBuilder builder, string service)
        where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddApplicationTime();
        builder.Services.AddHttpContextAccessor();

        builder.Services.AddOptions<ServiceIdentityOptions>()
            .Bind(builder.Configuration.GetSection(ServiceIdentityOptions.SectionName))
            .PostConfigure(options => options.Name = string.IsNullOrWhiteSpace(options.Name) ? service.ToLowerInvariant() : options.Name)
            .Validate(options => options.Secret.Length >= 16, "ServiceIdentity:Secret must be the service's credential.")
            .Validate(options => Uri.TryCreate(options.TokenEndpoint, UriKind.Absolute, out _),
                "ServiceIdentity:TokenEndpoint must be an absolute address.")
            .ValidateOnStart();

        builder.Services.AddHttpClient(ServiceTokenSource.ClientName, client => client.Timeout = TimeSpan.FromSeconds(5));
        builder.Services.AddSingleton<IServiceTokenSource, ServiceTokenSource>();

        return builder;
    }

    /// <summary>
    /// Registers a typed client for another service's <c>/internal/v1/</c> API: its address by service discovery,
    /// a service token for its audience on every request, ServiceDefaults' standard resilience policy, and a ceiling
    /// of <see cref="InternalCallTimeout"/> on the whole call, retries included — the request that makes it is
    /// waiting (<c>.claude/rules/services.md</c>, "Communication"). Called from the caller's Api project; the client
    /// is used only by a Gateway class.
    /// </summary>
    /// <param name="services">The caller's services.</param>
    /// <param name="calleeService">The callee's service name, e.g. <c>recipes</c>.</param>
    /// <param name="calleeResource">The callee's Aspire resource name, e.g. <c>recipes-api</c>.</param>
    public static IHttpClientBuilder AddInternalServiceClient<TClient>(
        this IServiceCollection services, string calleeService, string calleeResource)
        where TClient : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(calleeService);
        ArgumentException.ThrowIfNullOrWhiteSpace(calleeResource);

        return services
            .AddHttpClient<TClient>(client =>
            {
                client.BaseAddress = new Uri($"https+http://{calleeResource}");

                // HttpClient.Timeout wraps the resilience pipeline, so this bounds every retry together.
                client.Timeout = InternalCallTimeout;
            })
            .AddHttpMessageHandler(provider => new ServiceTokenHandler(
                calleeService.ToLowerInvariant(),
                provider.GetRequiredService<IServiceTokenSource>(),
                provider.GetRequiredService<IHttpContextAccessor>()));
    }
}
