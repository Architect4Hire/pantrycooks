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
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Household.Contracts;
using PantryCooks.Household.Domain;
using PantryCooks.Household.Domain.Gateways.Catalog;
using PantryCooks.Household.Domain.Gateways.Recipes;

namespace PantryCooks.Household.Tests.Support;

/// <summary>
/// The Household Api as it runs, in Development (so it serves its OpenAPI document), with its context on in-memory
/// SQLite, no mail server, and the messaging host's background services left out, because there is no broker.
/// </summary>
public sealed class HouseholdApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection connection = new("DataSource=:memory:");

    public TestGatewayTokens Tokens { get; } = new();

    /// <summary>Recipes, as Household's gateway sees it.</summary>
    internal FakeRecipes Recipes { get; } = new();

    /// <summary>Catalog, as Household's gateway reads it; the startup fill reads it as soon as the host is up (RP.5.4).</summary>
    internal FakeCatalog Catalog { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        connection.Open();

        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:pantrycooks", "Server=unused.invalid;Database=unused;User Id=unused;Password=unused");
        builder.UseSetting("ConnectionStrings:messaging",
            "Endpoint=sb://unused.invalid;SharedAccessKeyName=unused;SharedAccessKey=unused;UseDevelopmentEmulator=true;");
        builder.UseSetting("GatewayToken:PublicKeyPem", Tokens.PublicKeyPem);
        builder.UseSetting("Idempotency:FingerprintKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

        builder.UseSetting("InvitationMail:LinkBaseUrl", "https://pantrycooks.test");

        // The credential Household asks the gateway for a token for Recipes with. Nothing here calls Recipes, but the
        // identity is validated when the host starts.
        builder.UseSetting("ServiceIdentity:Secret", Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)));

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

            services.AddDbContext<HouseholdDbContext>(options => options.UseSqlite(connection));
            services.AddScoped<IRecipeShoppingGateway>(_ => Recipes);
            services.AddScoped<ICatalogGateway>(_ => Catalog);
        });
    }

    private static bool IsContextRegistration(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(HouseholdDbContext)
        || descriptor.ServiceType == typeof(DbContextOptions<HouseholdDbContext>)
        || descriptor.ServiceType == typeof(IDbContextOptionsConfiguration<HouseholdDbContext>);

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<HouseholdDbContext>().Database.EnsureCreated();
        return host;
    }

    /// <summary>A client with no token: a visitor who is not signed in.</summary>
    public HttpClient Anonymous() => CreateClient();

    /// <summary>A signed-in person.</summary>
    public HttpClient AsUser(Guid? accountId = null) =>
        WithToken(Tokens.User(HouseholdService.Name, (accountId ?? Guid.NewGuid()).ToString(), DateTimeOffset.UtcNow));

    /// <summary>A service token from <paramref name="caller"/>.</summary>
    public HttpClient AsService(string caller) =>
        WithToken(Tokens.Service(HouseholdService.Name, caller, DateTimeOffset.UtcNow));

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
