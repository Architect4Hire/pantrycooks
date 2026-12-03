using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Media.Domain.Business;
using PantryCooks.Media.Domain.Data;
using PantryCooks.Media.Domain.Facade;
using PantryCooks.Media.Domain.Gateways.Scanning;
using PantryCooks.Media.Domain.Gateways.Storage;
using PantryCooks.Media.Domain.Managers.Assets;
using PantryCooks.Media.Domain.Managers.Rendering;

namespace PantryCooks.Media.Domain;

public static class MediaDomain
{
    /// <summary>The producer name its messages carry: the first segment of <c>Media.AccountDataErased</c>.</summary>
    public const string ServiceName = "Media";

    /// <summary>The Aspire connection object storage is reached by.</summary>
    public const string BlobsConnectionName = "blobs";

    /// <summary>
    /// The context in the <c>media</c> schema, the pipeline's options, object storage, the scanner and the layers.
    /// Used by the Api and by the Worker alike: both run the same domain, and only what they consume differs.
    /// </summary>
    public static TBuilder AddMediaDomain<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddServiceDbContext<MediaDbContext, TBuilder>(ServiceName);

        // Azurite locally, blob storage behind a CDN in a deployment. Media is the only service given it.
        builder.AddAzureBlobServiceClient(BlobsConnectionName);

        builder.Services.AddOptions<MediaOptions>()
            .Bind(builder.Configuration.GetSection(MediaOptions.SectionName))
            .ValidateOnStart();
        builder.Services.AddOptions<ClamAvOptions>()
            .Bind(builder.Configuration.GetSection(ClamAvOptions.SectionName));

        AddMedia(builder.Services);
        AddMalwareScanner(builder.Services, builder.Configuration);

        builder.Services.AddSingleton<IObjectContainerInitializer, BlobObjectContainerInitializer>();
        builder.Services.AddScoped<IPrivateObjectStore, BlobPrivateObjectStore>();
        builder.Services.AddHostedService<MediaStorageInitializer>();

        return builder;
    }

    /// <summary>
    /// Media's layers. Tests call it beside their own context, their own store and their own scanner, so everything
    /// but the two providers is the code that runs in production.
    /// </summary>
    internal static IServiceCollection AddMedia(IServiceCollection services)
    {
        services.AddOptions<MediaOptions>();
        services.AddOptions<ClamAvOptions>();
        services.AddSingleton<IValidateOptions<MediaOptions>, MediaOptionsValidator>();

        services.AddScoped<IMediaFacade, MediaFacade>();
        services.AddScoped<IMediaProcessingFacade, MediaProcessingFacade>();
        services.AddScoped<IMediaErasureFacade, MediaErasureFacade>();

        services.AddScoped<IMediaUploadBusiness, MediaUploadBusiness>();
        services.AddScoped<IMediaReadBusiness, MediaReadBusiness>();
        services.AddScoped<IMediaProcessingBusiness, MediaProcessingBusiness>();

        services.AddScoped<IMediaDataLayer, MediaDataLayer>();
        services.AddScoped<IMediaRepository, MediaRepository>();
        services.AddScoped<IMediaObjectGateway, MediaObjectGateway>();

        services.AddSingleton<IImageRenderer, MagickImageRenderer>();

        ProblemResults.RegisterCodes(typeof(MediaErrorCodes).Assembly);
        return services;
    }

    /// <summary>
    /// The malware scanner: clamd when the AppHost wired one, and otherwise a gateway that says so, which refuses
    /// every upload. Never one that reports clean without looking (<c>.claude/rules/media.md</c>).
    /// </summary>
    internal static IServiceCollection AddMalwareScanner(IServiceCollection services, IConfiguration configuration)
    {
        var scanner = configuration.GetSection(MediaOptions.SectionName).GetSection("Scanner");
        var enabled = scanner.GetValue("Enabled", true);
        var endpoint = scanner.GetValue<string>("Endpoint");

        if (enabled && !string.IsNullOrWhiteSpace(endpoint))
        {
            services.AddScoped<IMalwareScanGateway, ClamAvScanGateway>();
        }
        else
        {
            services.AddScoped<IMalwareScanGateway, UnavailableMalwareScanGateway>();
        }

        return services;
    }
}
