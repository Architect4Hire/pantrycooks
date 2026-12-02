extern alias Gateway;

using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace PantryCooks.Platform.Tests;

/// <summary>
/// The gateway as a test host, with the configuration the AppHost would give it: a signing key generated for the
/// test run and two services' credentials. Without them it refuses to start, as it should.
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
    public static WebApplicationFactory<Gateway::Program> Create(int? internalPort = null) =>
        new WebApplicationFactory<Gateway::Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("InternalTokens:SigningKeyPem", SigningKey.ExportPkcs8PrivateKeyPem());
            builder.UseSetting("InternalTokens:ServiceCredentials:recipes", RecipesSecret);
            builder.UseSetting("InternalTokens:ServiceCredentials:search", SearchSecret);

            // Recipes may read Search; nothing may read Recipes.
            builder.UseSetting("InternalTokens:AllowedAudiences:recipes:0", "search");

            if (internalPort is int port)
            {
                builder.UseSetting("INTERNAL_HTTP_PORT", port.ToString(CultureInfo.InvariantCulture));
            }
        });
}
