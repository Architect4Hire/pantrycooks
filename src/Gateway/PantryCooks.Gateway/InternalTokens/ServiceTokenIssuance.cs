using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.Gateway.InternalTokens;

/// <summary>
/// The internal token endpoint (<see cref="ServiceTokenEndpoint.Path"/>): a service presents its own credential and
/// receives a <c>token_use=service</c> token for one callee (<c>.claude/rules/auth.md</c>; the owner confirmed the
/// gateway as the issuer for RP.0.3).
/// </summary>
/// <remarks>
/// <para>
/// It answers only on the gateway's internal endpoint — a second port the AppHost does not expose, so no browser
/// can reach it — and is a 404 on the public port like every other <c>/internal/</c> path. The port is checked on
/// the connection itself, not on a <c>Host</c> header a caller writes.
/// </para>
/// <para>
/// The private key never leaves the gateway. A service asks for an audience by name; only the names of services
/// with a credential are audiences, so a caller cannot mint a token for something that is not a PantryCooks service,
/// and only a callee the AppHost declared for that caller (<see cref="InternalTokenOptions.AllowedAudiences"/>).
/// </para>
/// </remarks>
public static class ServiceTokenIssuance
{
    /// <summary>The environment variable the AppHost puts the internal endpoint's port in.</summary>
    public const string InternalPortVariable = "INTERNAL_HTTP_PORT";

    public const string CredentialsInvalidCode = "tokens.credentials_invalid";
    public const string AudienceUnknownCode = "tokens.audience_unknown";
    public const string AudienceNotAllowedCode = "tokens.audience_not_allowed";
    public const string OnBehalfOfInvalidCode = "tokens.on_behalf_of_invalid";

    public static WebApplicationBuilder AddServiceTokenIssuance(this WebApplicationBuilder builder)
    {
        builder.Services.AddApplicationTime();

        builder.Services.AddOptions<InternalTokenOptions>()
            .Bind(builder.Configuration.GetSection(InternalTokenOptions.SectionName))
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<InternalTokenOptions>, InternalTokenOptionsValidator>();
        builder.Services.AddSingleton<IInternalTokenIssuer, InternalTokenIssuer>();

        // The internal endpoint is a second listening address beside the public ones, whatever this host was told
        // to listen on.
        if (InternalPort(builder.Configuration) is int port and > 0)
        {
            var urls = builder.Configuration[WebHostDefaults.ServerUrlsKey];
            var internalUrl = $"http://localhost:{port}";
            if (urls is null || !urls.Contains($":{port}", StringComparison.Ordinal))
            {
                builder.WebHost.UseUrls(string.IsNullOrEmpty(urls) ? internalUrl : $"{urls};{internalUrl}");
            }
        }

        return builder;
    }

    public static WebApplication MapServiceTokenIssuance(this WebApplication app)
    {
        var port = InternalPort(app.Configuration);
        if (port is null)
        {
            // No internal endpoint, no issuance: /internal/** stays a 404 everywhere.
            return app;
        }

        app.MapPost(ServiceTokenEndpoint.Path, (HttpContext context, ServiceTokenRequest request, IInternalTokenIssuer issuer,
                IOptions<InternalTokenOptions> options) => IssueAsync(context, request, issuer, options.Value, port.Value))
            .DisableAntiforgery();

        return app;
    }

    private static async Task<IResult> IssueAsync(
        HttpContext context, ServiceTokenRequest request, IInternalTokenIssuer issuer, InternalTokenOptions options, int port)
    {
        if (context.Connection.LocalPort != port)
        {
            return Problem(StatusCodes.Status404NotFound, ProblemCodes.ForStatus(StatusCodes.Status404NotFound), "Not found.");
        }

        if (!TryReadCredential(context.Request, out var caller, out var secret)
            || !options.ServiceCredentials.TryGetValue(caller, out var expected)
            || !SecretsMatch(secret, expected))
        {
            context.Response.Headers.WWWAuthenticate = "Basic realm=\"pantrycooks-services\"";
            return Problem(StatusCodes.Status401Unauthorized, CredentialsInvalidCode, "The service credential was not accepted.");
        }

        if (string.IsNullOrWhiteSpace(request.Audience) || !options.ServiceCredentials.ContainsKey(request.Audience))
        {
            return Problem(StatusCodes.Status400BadRequest, AudienceUnknownCode, "The audience is not a PantryCooks service.");
        }

        if (!options.AllowedAudiences.TryGetValue(caller, out var allowed)
            || !allowed.Contains(request.Audience, StringComparer.OrdinalIgnoreCase))
        {
            return Problem(StatusCodes.Status403Forbidden, AudienceNotAllowedCode,
                "This service is not declared as a caller of that one.");
        }

        string? account = null;
        if (request.OnBehalfOf is not null)
        {
            var user = await issuer.ValidateUserTokenAsync(request.OnBehalfOf, caller).ConfigureAwait(false);
            if (user is null)
            {
                return Problem(StatusCodes.Status400BadRequest, OnBehalfOfInvalidCode,
                    "The user token the call is made for is not a valid, current gateway token.");
            }

            account = user.FindFirst(JwtRegisteredClaimNames.Sub)!.Value;
        }

        var (token, expiresAt) = issuer.IssueService(caller, request.Audience, account);

        context.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new ServiceTokenResponse(token, expiresAt));
    }

    internal static int? InternalPort(IConfiguration configuration) =>
        int.TryParse(configuration[InternalPortVariable], NumberStyles.None, CultureInfo.InvariantCulture, out var port) ? port : null;

    private static bool TryReadCredential(HttpRequest request, out string caller, out string secret)
    {
        caller = secret = string.Empty;

        if (!AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var header)
            || !string.Equals(header.Scheme, "Basic", StringComparison.OrdinalIgnoreCase)
            || header.Parameter is null)
        {
            return false;
        }

        string decoded;
        try
        {
            decoded = Encoding.UTF8.GetString(Convert.FromBase64String(header.Parameter));
        }
        catch (FormatException)
        {
            return false;
        }

        var separator = decoded.IndexOf(':', StringComparison.Ordinal);
        if (separator <= 0)
        {
            return false;
        }

        caller = decoded[..separator];
        secret = decoded[(separator + 1)..];
        return true;
    }

    /// <summary>Compares fixed-length digests in constant time, so neither length nor content leaks by timing.</summary>
    private static bool SecretsMatch(string presented, string expected) =>
        CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(presented)),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));

    private static IResult Problem(int status, string code, string title) => Results.Problem(
        statusCode: status,
        title: title,
        extensions: new Dictionary<string, object?>
        {
            [ProblemCodes.Extension] = code,
            [ProblemRetry.Extension] = ProblemRetry.None,
        });
}
