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
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Search.Api.Hosting;
using PantryCooks.Search.Contracts;
using PantryCooks.Search.Domain;
using PantryCooks.Search.Domain.Gateways;

namespace PantryCooks.Search.Tests.Support;

/// <summary>The real Search Api over HTTP, on SQLite, with the engine replaced by <see cref="FakeSearchIndex"/>.</summary>
public sealed class SearchApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection connection = new("DataSource=:memory:");

    public TestGatewayTokens Tokens { get; } = new();

    public FakeSearchIndex Index { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        connection.Open();

        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:pantrycooks", "Server=unused.invalid;Database=unused;User Id=unused;Password=unused");
        builder.UseSetting("ConnectionStrings:messaging",
            "Endpoint=sb://unused.invalid;SharedAccessKeyName=unused;SharedAccessKey=unused;UseDevelopmentEmulator=true;");
        builder.UseSetting($"ConnectionStrings:{SearchDomain.IndexConnectionName}", "Endpoint=http://unused.invalid:7700;MasterKey=unused");
        builder.UseSetting("GatewayToken:PublicKeyPem", Tokens.PublicKeyPem);
        builder.UseSetting("Idempotency:FingerprintKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        builder.UseSetting("ServiceIdentity:Secret", Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)));

        builder.ConfigureTestServices(services =>
        {
            foreach (var hosted in services
                .Where(descriptor => descriptor.ServiceType == typeof(IHostedService)
                    && (descriptor.ImplementationType == typeof(SearchBackfill)
                        || (descriptor.ImplementationType?.Namespace ?? string.Empty).StartsWith("PantryCooks.BuildingBlocks.Messaging", StringComparison.Ordinal)))
                .ToList())
            {
                services.Remove(hosted);
            }

            foreach (var registration in services.Where(IsContextRegistration).ToList())
            {
                services.Remove(registration);
            }

            services.AddDbContext<SearchDbContext>(options => options.UseSqlite(connection));
            services.Replace(ServiceDescriptor.Singleton<ISearchIndexGateway>(Index));
        });
    }

    private static bool IsContextRegistration(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(SearchDbContext)
        || descriptor.ServiceType == typeof(DbContextOptions<SearchDbContext>)
        || descriptor.ServiceType == typeof(IDbContextOptionsConfiguration<SearchDbContext>);

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<SearchDbContext>().Database.EnsureCreated();
        return host;
    }

    public HttpClient Anonymous() => CreateClient();

    public HttpClient AsUser(Guid? accountId = null) =>
        WithToken(Tokens.User(SearchService.Name, (accountId ?? Guid.NewGuid()).ToString(), DateTimeOffset.UtcNow));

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
