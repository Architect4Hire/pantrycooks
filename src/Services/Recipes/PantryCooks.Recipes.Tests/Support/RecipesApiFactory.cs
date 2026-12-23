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
using PantryCooks.Catalog.Contracts;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Api.Hosting;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain;
using PantryCooks.Recipes.Domain.Facade;

namespace PantryCooks.Recipes.Tests.Support;

/// <summary>
/// The Recipes Api as it runs, in Development (so it serves its OpenAPI document), with its context on in-memory
/// SQLite and the messaging host's background services left out, because there is no broker.
/// </summary>
public sealed class RecipesApiFactory : WebApplicationFactory<Program>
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

        // Its identity at the gateway's token endpoint, which Catalog's typed client needs to be registered at all.
        // Nothing asks for a token here: the backfill that would is left out below.
        builder.UseSetting("ServiceIdentity:Secret", Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)));

        builder.ConfigureTestServices(services =>
        {
            // Only the messaging host, because there is no broker. Every other registration is left exactly as the
            // service declares it, so the container validates the lifetime graph the service really runs with
            // (rp-1-1-photo-pipeline.md, "What the journey caught that no unit test could").
            foreach (var hosted in services
                .Where(descriptor => descriptor.ServiceType == typeof(IHostedService)
                    && (descriptor.ImplementationType?.Namespace ?? string.Empty)
                        .StartsWith("PantryCooks.BuildingBlocks.Messaging", StringComparison.Ordinal))
                .ToList())
            {
                services.Remove(hosted);
            }

            // And the taxonomy backfill, because there is no Catalog to read; the projection is filled through the
            // consumer's facade instead (ProjectTermAsync). And the merge sweep (RP.4.5), which would read the one
            // connection every request here shares, from another thread; TaxonomyMergeTests drives its pass directly.
            foreach (var hosted in services
                .Where(descriptor => descriptor.ServiceType == typeof(IHostedService)
                    && (descriptor.ImplementationType == typeof(TaxonomyBackfill)
                        || descriptor.ImplementationType == typeof(TaxonomyMergeSweep)))
                .ToList())
            {
                services.Remove(hosted);
            }

            foreach (var registration in services.Where(IsRecipesContextRegistration).ToList())
            {
                services.Remove(registration);
            }

            services.AddDbContext<RecipesDbContext>(options => options.UseSqlite(connection));
        });
    }

    private static bool IsRecipesContextRegistration(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(RecipesDbContext)
        || descriptor.ServiceType == typeof(DbContextOptions<RecipesDbContext>)
        || descriptor.ServiceType == typeof(IDbContextOptionsConfiguration<RecipesDbContext>);

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<RecipesDbContext>().Database.EnsureCreated();
        return host;
    }

    /// <summary>
    /// Projects one ready recipe photograph, as the consumer of <c>Media.MediaReady.v1</c> does, so a test about
    /// attaching a picture has one to attach.
    /// </summary>
    public async Task<Guid> ReadyPictureAsync(string purpose = MediaPurposes.RecipePhoto)
    {
        var picture = TestPictures.Ready(Guid.CreateVersion7(), purpose: purpose);

        using var scope = Services.CreateScope();
        var kept = await scope.ServiceProvider.GetRequiredService<IRecipePictureFacade>()
            .ApplyReadyPictureAsync(picture, DateTimeOffset.UtcNow, CancellationToken.None);

        Assert.True(kept);
        return picture.AssetId;
    }

    /// <summary>Projects one taxonomy term, as the consumer of <c>Catalog.TaxonomyTermChanged.v1</c> does.</summary>
    public async Task ProjectTermAsync(TaxonomyTermChangedV1 term)
    {
        using var scope = Services.CreateScope();
        var (outcome, _) = await scope.ServiceProvider.GetRequiredService<IRecipeTaxonomyFacade>()
            .ApplyTermAsync(term, CancellationToken.None);
        Assert.Equal(Domain.Managers.Taxonomy.TermApplication.Applied, outcome);
    }

    /// <summary>A client with no token: a visitor who is not signed in.</summary>
    public HttpClient Anonymous() => CreateClient();

    /// <summary>A signed-in person with no platform role.</summary>
    public HttpClient AsUser(Guid? accountId = null) =>
        WithToken(Tokens.User(RecipesService.Name, (accountId ?? Guid.NewGuid()).ToString(), DateTimeOffset.UtcNow));

    /// <summary>A signed-in person holding <paramref name="roles"/>.</summary>
    public HttpClient AsUserWithRoles(params string[] roles) =>
        WithToken(Tokens.UserWithRoles(RecipesService.Name, Guid.NewGuid().ToString(), DateTimeOffset.UtcNow, roles));

    /// <summary>The signed-in <paramref name="accountId"/>, holding <paramref name="roles"/>.</summary>
    public HttpClient AsAccountWithRoles(Guid accountId, params string[] roles) =>
        WithToken(Tokens.UserWithRoles(RecipesService.Name, accountId.ToString(), DateTimeOffset.UtcNow, roles));

    /// <summary>An editor.</summary>
    public HttpClient AsEditor() => AsUserWithRoles(PlatformRoleNames.Editor);

    /// <summary>A service token from <paramref name="caller"/>.</summary>
    public HttpClient AsService(string caller) =>
        WithToken(Tokens.Service(RecipesService.Name, caller, DateTimeOffset.UtcNow));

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
