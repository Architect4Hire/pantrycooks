using System.Net.Http.Headers;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain;
using PantryCooks.Editorial.Domain.Gateways.Recipes;

namespace PantryCooks.Editorial.Tests.Support;

/// <summary>
/// The Editorial Api as it runs, in Development (so it serves its OpenAPI document), with its context on in-memory
/// SQLite and the messaging host's background services left out, because there is no broker.
/// </summary>
public sealed class EditorialApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection connection = new("DataSource=:memory:");

    public TestGatewayTokens Tokens { get; } = new();

    /// <summary>The recipe library the desk reads, which a test fills.</summary>
    internal TestRecipes Recipes { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        connection.Open();

        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:pantrycooks", "Server=unused.invalid;Database=unused;User Id=unused;Password=unused");
        builder.UseSetting("ConnectionStrings:messaging",
            "Endpoint=sb://unused.invalid;SharedAccessKeyName=unused;SharedAccessKey=unused;UseDevelopmentEmulator=true;");
        builder.UseSetting("GatewayToken:PublicKeyPem", Tokens.PublicKeyPem);
        builder.UseSetting("Idempotency:FingerprintKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

        // The credential the Api would ask the gateway for a token for Recipes with (ED-01, RP.4.2). Nothing here
        // calls Recipes — the gateway is replaced below — but the identity has to resolve for the client to be
        // registered at all.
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

            services.AddDbContext<EditorialDbContext>(options => options.UseSqlite(connection));

            // Recipes, as the test kitchen's desk reads it: a stand-in, because these tests are about the routes and
            // not about another service being up (ED-01, RP.4.2).
            services.Replace(ServiceDescriptor.Singleton<IRecipeSubjectGateway>(Recipes));
        });
    }

    private static bool IsContextRegistration(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(EditorialDbContext)
        || descriptor.ServiceType == typeof(DbContextOptions<EditorialDbContext>)
        || descriptor.ServiceType == typeof(IDbContextOptionsConfiguration<EditorialDbContext>);

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<EditorialDbContext>().Database.EnsureCreated();
        return host;
    }

    /// <summary>A client with no token: a visitor who is not signed in.</summary>
    public HttpClient Anonymous() => CreateClient();

    /// <summary>A signed-in person with no platform role.</summary>
    public HttpClient AsUser(Guid? accountId = null) =>
        WithToken(Tokens.User(EditorialService.Name, (accountId ?? Guid.NewGuid()).ToString(), DateTimeOffset.UtcNow));

    /// <summary>A signed-in person holding <paramref name="roles"/>.</summary>
    public HttpClient AsUserWithRoles(params string[] roles) =>
        WithToken(Tokens.UserWithRoles(EditorialService.Name, Guid.NewGuid().ToString(), DateTimeOffset.UtcNow, roles));

    /// <summary>A writer.</summary>
    public HttpClient AsWriter() => AsUserWithRoles(PlatformRoleNames.Writer);

    /// <summary>A publisher.</summary>
    public HttpClient AsPublisher() => AsUserWithRoles(PlatformRoleNames.Publisher);

    /// <summary>A service token from <paramref name="caller"/>.</summary>
    public HttpClient AsService(string caller) =>
        WithToken(Tokens.Service(EditorialService.Name, caller, DateTimeOffset.UtcNow));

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
