extern alias SearchApi;

using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Search.Domain;

namespace PantryCooks.Search.Load;

/// <summary>
/// Search's real Api in this process, its index gateway talking to the real engine (RP.1.14, PC-184): every request
/// runs the production pipeline — routing, the controller, the facade, the business rules, the gateway and the engine.
/// </summary>
/// <remarks>
/// What is left out is what the budget does not own: the YARP gateway's hop and the network between them. The server is
/// ASP.NET Core's in-memory one, so no socket is opened. Search's database and Service Bus are given addresses that are
/// never called: a search reads neither, and the backfill and every building-block background service (the outbox,
/// the consumers, the analytics writer) are removed.
/// </remarks>
internal sealed class SearchApiHost : WebApplicationFactory<SearchApi::Program>
{
    private readonly TestGatewayTokens tokens = new();
    private readonly string engineConnection;

    public SearchApiHost(string engineConnection)
    {
        this.engineConnection = engineConnection;

        // The factory looks for the Api's folder beside the solution file by default, which this repository's layout
        // does not have; the Api reads nothing from its content root, so the harness's own output folder serves.
        Environment.SetEnvironmentVariable("ASPNETCORE_TEST_CONTENTROOT_PANTRYCOOKS_SEARCH_API", AppContext.BaseDirectory);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("ConnectionStrings:pantrycooks", "Server=unused.invalid;Database=unused;User Id=unused;Password=unused");
        builder.UseSetting("ConnectionStrings:messaging",
            "Endpoint=sb://unused.invalid;SharedAccessKeyName=unused;SharedAccessKey=unused;UseDevelopmentEmulator=true;");
        builder.UseSetting($"ConnectionStrings:{SearchDomain.IndexConnectionName}", engineConnection);
        builder.UseSetting("GatewayToken:PublicKeyPem", tokens.PublicKeyPem);
        builder.UseSetting("Idempotency:FingerprintKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        builder.UseSetting("ServiceIdentity:Secret", Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)));
        builder.ConfigureLogging(logging => logging.SetMinimumLevel(LogLevel.Warning));

        builder.ConfigureTestServices(services =>
        {
            foreach (var hosted in services
                .Where(descriptor => descriptor.ServiceType == typeof(IHostedService)
                    && (descriptor.ImplementationType == typeof(SearchApi::PantryCooks.Search.Api.Hosting.SearchBackfill)
                        || (descriptor.ImplementationType?.Namespace ?? string.Empty).StartsWith("PantryCooks.BuildingBlocks.", StringComparison.Ordinal)))
                .ToList())
            {
                services.Remove(hosted);
            }
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            tokens.Dispose();
        }
    }
}
