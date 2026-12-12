extern alias SearchApi;

using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Search.Domain;
using PantryCooks.Search.Domain.Facade;

namespace PantryCooks.Search.Load;

/// <summary>
/// Search's real Api in this process, its index gateway talking to the real engine (RP.1.14, PC-184): every request
/// runs the production pipeline — routing, the controller, the facade, the business rules, the gateway and the engine.
/// </summary>
/// <remarks>
/// What is left out is what the budget does not own: the YARP gateway's hop and the network between them. The server is
/// ASP.NET Core's in-memory one, so no socket is opened. Service Bus is given an address that is never called, and the
/// backfill and every building-block background service (the outbox, the consumers, the analytics writer) are removed.
/// </remarks>
/// <remarks>
/// A search that names ingredients (RP.1.15) reads Search's copy of Catalog's words, one indexed lookup. The harness
/// gives it that copy in SQLite in memory, written from the corpus' starter words through Search's own projection
/// facade, rather than a SQL Server it would have to start: the lookup is measured, on a lighter database than
/// production's.
/// </remarks>
internal sealed class SearchApiHost : WebApplicationFactory<SearchApi::Program>
{
    private readonly TestGatewayTokens tokens = new();
    private readonly string engineConnection;
    private readonly SyntheticCorpus corpus;
    private readonly SqliteConnection database = new("DataSource=:memory:");

    public SearchApiHost(string engineConnection, SyntheticCorpus corpus)
    {
        this.engineConnection = engineConnection;
        this.corpus = corpus;
        database.Open();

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

            foreach (var registration in services.Where(descriptor =>
                descriptor.ServiceType == typeof(SearchDbContext)
                || descriptor.ServiceType == typeof(DbContextOptions<SearchDbContext>)
                || descriptor.ServiceType == typeof(IDbContextOptionsConfiguration<SearchDbContext>)).ToList())
            {
                services.Remove(registration);
            }

            services.AddDbContext<SearchDbContext>(options => options.UseSqlite(database));
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<SearchDbContext>().Database.EnsureCreated();

        var projection = scope.ServiceProvider.GetRequiredService<ISearchProjectionFacade>();
        foreach (var ingredient in corpus.Ingredients)
        {
            projection.ApplyIngredientAsync(
                new IngredientChangedV1(
                    ingredient.Id,
                    ingredient.Key,
                    IngredientStates.Active,
                    null,
                    1,
                    [new IngredientNameV1("en-US", ingredient.Name, null)],
                    [.. ingredient.Words.Select(word => new IngredientWordV1("en-US", word, IngredientWordKinds.Synonym))]),
                CancellationToken.None).GetAwaiter().GetResult();
        }

        return host;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            tokens.Dispose();
            database.Dispose();
        }
    }
}
