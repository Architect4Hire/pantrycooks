using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.SamplePublisher.Domain.Managers.Pings;

namespace PantryCooks.SamplePublisher.Domain;

public static class SamplePublisherDomain
{
    /// <summary>The producer name its events carry: the first segment of <c>SamplePublisher.Pinged</c>.</summary>
    public const string ServiceName = "SamplePublisher";

    /// <summary>The context in the <c>samplepublisher</c> schema, and the ping seam.</summary>
    public static TBuilder AddSamplePublisherDomain<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.AddServiceDbContext<SamplePublisherDbContext, TBuilder>(ServiceName);
        AddLayers(builder.Services);
        ProblemResults.RegisterCodes(typeof(PingErrorCodes).Assembly);
        return builder;
    }

    internal static IServiceCollection AddLayers(IServiceCollection services)
    {
        services.AddScoped<IPingFacade, PingFacade>();
        services.AddScoped<IPingBusiness, PingBusiness>();
        services.AddScoped<IPingDataLayer, PingDataLayer>();
        services.AddScoped<IPingRepository, PingRepository>();
        return services;
    }
}
