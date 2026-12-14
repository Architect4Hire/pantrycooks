using System.Net.Http.Headers;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Ai.Contracts;
using PantryCooks.Ai.Domain;

namespace PantryCooks.Ai.Tests.Support;

/// <summary>
/// The AI Api as it runs, in Development (so it serves its OpenAPI document), with its context on in-memory SQLite and
/// the messaging host's background services left out, because there is no broker.
/// </summary>
/// <remarks>
/// Development also means the provider registration falls back to the clients that report "not configured" rather than
/// refusing to start, which is what lets the Api's one route — an account's own allowance — be exercised over HTTP
/// with no model account at all.
/// </remarks>
public sealed class AiApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection connection = new("DataSource=:memory:");

    public TestGatewayTokens Tokens { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        connection.Open();

        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:pantrycooks", "Server=unused.invalid;Database=unused;User Id=unused;Password=unused");
        builder.UseSetting("ConnectionStrings:messaging",
            "Endpoint=sb://unused.invalid;SharedAccessKeyName=unused;SharedAccessKey=unused;UseDevelopmentEmulator=true;");
        builder.UseSetting("GatewayToken:PublicKeyPem", Tokens.PublicKeyPem);
        builder.UseSetting("Idempotency:FingerprintKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

        builder.ConfigureTestServices(services =>
        {
            foreach (var hosted in services
                .Where(descriptor => descriptor.ServiceType == typeof(IHostedService)
                    && (descriptor.ImplementationType?.Namespace ?? string.Empty)
                        .StartsWith("PantryCooks.BuildingBlocks.Messaging", StringComparison.Ordinal))
                .ToList())
            {
                services.Remove(hosted);
            }

            foreach (var registration in services.Where(IsContextRegistration).ToList())
            {
                services.Remove(registration);
            }

            services.AddDbContext<AiDbContext>(options => options.UseSqlite(connection));
        });
    }

    private static bool IsContextRegistration(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(AiDbContext)
        || descriptor.ServiceType == typeof(DbContextOptions<AiDbContext>)
        || descriptor.ServiceType == typeof(IDbContextOptionsConfiguration<AiDbContext>);

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<AiDbContext>().Database.EnsureCreated();
        return host;
    }

    /// <summary>A client with no token: a visitor who is not signed in.</summary>
    public HttpClient Anonymous() => CreateClient();

    /// <summary>A signed-in person with no platform role.</summary>
    public HttpClient AsUser(Guid? accountId = null) =>
        WithToken(Tokens.User(AiService.Name, (accountId ?? Guid.NewGuid()).ToString(), DateTimeOffset.UtcNow));

    /// <summary>A signed-in person holding <paramref name="roles"/>.</summary>
    public HttpClient AsUserWithRoles(params string[] roles) =>
        WithToken(Tokens.UserWithRoles(AiService.Name, Guid.NewGuid().ToString(), DateTimeOffset.UtcNow, roles));

    /// <summary>A service token from <paramref name="caller"/>.</summary>
    public HttpClient AsService(string caller) =>
        WithToken(Tokens.Service(AiService.Name, caller, DateTimeOffset.UtcNow));

    private HttpClient WithToken(string token)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            connection.Dispose();
            Tokens.Dispose();
        }
    }
}
