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
using PantryCooks.Media.Contracts;
using PantryCooks.Media.Domain;
using PantryCooks.Media.Domain.Gateways.Scanning;
using PantryCooks.Media.Domain.Business;
using PantryCooks.Media.Domain.Facade;
using PantryCooks.Media.Domain.Gateways.Storage;

namespace PantryCooks.Media.Tests.Support;

/// <summary>
/// The Media Api as it runs, in Development (so it serves its OpenAPI document), with its context on in-memory
/// SQLite, object storage and the scanner in memory, and the messaging host's background services left out, because
/// there is no broker.
/// </summary>
public sealed class MediaApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection connection = new("DataSource=:memory:");

    public TestGatewayTokens Tokens { get; } = new();

    public FakeObjectStore Store { get; } = new();

    public FakeScanner Scanner { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        connection.Open();

        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:pantrycooks", "Server=unused.invalid;Database=unused;User Id=unused;Password=unused");
        builder.UseSetting("ConnectionStrings:messaging",
            "Endpoint=sb://unused.invalid;SharedAccessKeyName=unused;SharedAccessKey=unused;UseDevelopmentEmulator=true;");
        builder.UseSetting("ConnectionStrings:blobs", "UseDevelopmentStorage=true");
        builder.UseSetting("GatewayToken:PublicKeyPem", Tokens.PublicKeyPem);
        builder.UseSetting("Idempotency:FingerprintKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

        builder.ConfigureTestServices(services =>
        {
            // Only the messaging host, because there is no broker. MediaStorageInitializer stays registered, with a
            // container initializer that does nothing: removing it would take the real registration out of the
            // container's own lifetime validation, which is exactly how a singleton hosted service holding a scoped
            // gateway reached an `aspire run` without a test noticing.
            foreach (var hosted in services
                .Where(descriptor => descriptor.ServiceType == typeof(IHostedService)
                    && (descriptor.ImplementationType?.Namespace ?? string.Empty)
                        .StartsWith("PantryCooks.BuildingBlocks.Messaging", StringComparison.Ordinal))
                .ToList())
            {
                services.Remove(hosted);
            }

            foreach (var registration in services.Where(IsMediaContextRegistration).ToList())
            {
                services.Remove(registration);
            }

            services.AddDbContext<MediaDbContext>(options => options.UseSqlite(connection));

            // Each fake replaces its provider at the lifetime the real registration uses — the store and the scanner
            // scoped, the container initializer a singleton. One instance either way, so a test still reads its
            // counters; what matters is that the container validates the same lifetime graph the service runs with.
            // Substituting a scoped service with a singleton is what hid a singleton hosted service holding a
            // scoped gateway until an `aspire run` found it.
            services.RemoveAll<IPrivateObjectStore>();
            services.AddScoped<IPrivateObjectStore>(_ => Store);
            services.RemoveAll<IMalwareScanGateway>();
            services.AddScoped<IMalwareScanGateway>(_ => Scanner);
            services.RemoveAll<IObjectContainerInitializer>();
            services.AddSingleton<IObjectContainerInitializer>(new NoContainers());
        });
    }

    private static bool IsMediaContextRegistration(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(MediaDbContext)
        || descriptor.ServiceType == typeof(DbContextOptions<MediaDbContext>)
        || descriptor.ServiceType == typeof(IDbContextOptionsConfiguration<MediaDbContext>);

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<MediaDbContext>().Database.EnsureCreated();
        return host;
    }

    /// <summary>
    /// Renders one asset as the worker would and gives back a rendition's id, so a test about serving bytes has
    /// bytes to serve.
    /// </summary>
    public async Task<Guid> RenderedRenditionIdAsync(Guid assetId)
    {
        using var scope = Services.CreateScope();

        var version = await scope.ServiceProvider.GetRequiredService<MediaDbContext>()
            .MediaAssetVersions.AsNoTracking()
            .Where(row => row.AssetId == assetId)
            .Select(row => new { row.Id, Owner = row.AssetId })
            .SingleAsync();

        var owner = await scope.ServiceProvider.GetRequiredService<MediaDbContext>()
            .MediaAssets.AsNoTracking()
            .Where(row => row.Id == assetId)
            .Select(row => row.OwnerAccountId)
            .SingleAsync();

        var rendered = await scope.ServiceProvider.GetRequiredService<IMediaProcessingFacade>()
            .RenderAsync(assetId, version.Id, owner.ToString(), CancellationToken.None);
        Assert.Equal(RenderResult.Rendered, rendered);

        return await scope.ServiceProvider.GetRequiredService<MediaDbContext>()
            .MediaRenditions.AsNoTracking()
            .Where(row => row.AssetId == assetId)
            .OrderBy(row => row.Width)
            .Select(row => row.Id)
            .FirstAsync();
    }

    /// <summary>A client with no token: a visitor who is not signed in.</summary>
    public HttpClient Anonymous() => CreateClient();

    /// <summary>A signed-in person.</summary>
    public HttpClient AsUser(Guid? accountId = null) =>
        WithToken(Tokens.User(MediaService.Name, (accountId ?? Guid.NewGuid()).ToString(), DateTimeOffset.UtcNow));

    /// <summary>A service token from <paramref name="caller"/>.</summary>
    public HttpClient AsService(string caller) =>
        WithToken(Tokens.Service(MediaService.Name, caller, DateTimeOffset.UtcNow));

    /// <summary>One picture as a multipart form, the way a browser sends it.</summary>
    public static MultipartFormDataContent Upload(
        byte[] bytes,
        string purpose = "recipe-photo",
        string mediaType = "image/png",
        string? altText = "A bowl of soup on a wooden table.")
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(mediaType);

        var form = new MultipartFormDataContent
        {
            { file, "file", "picture" },
            { new StringContent(purpose), "purpose" },
        };

        if (altText is not null)
        {
            form.Add(new StringContent(altText), "altText");
        }

        return form;
    }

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
