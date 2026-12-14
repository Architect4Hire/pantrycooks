using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Community.Domain.Business;
using PantryCooks.Community.Domain.Data;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Community.Domain.Managers.Moderation;

namespace PantryCooks.Community.Domain;

public static class CommunityDomain
{
    /// <summary>The producer name its events carry: the first segment of <c>Community.ModerationDecided</c>.</summary>
    public const string ServiceName = "Community";

    /// <summary>The context in the <c>community</c> schema and the queue's layers.</summary>
    public static TBuilder AddCommunityDomain<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddServiceDbContext<CommunityDbContext, TBuilder>(ServiceName);
        AddCommunity(builder.Services);
        return builder;
    }

    /// <summary>The queue's layers. Tests call it beside their own context.</summary>
    internal static IServiceCollection AddCommunity(IServiceCollection services)
    {
        services.AddScoped<IModerationFacade, ModerationFacade>();
        services.AddScoped<IModerationIntakeFacade, ModerationIntakeFacade>();
        services.AddScoped<ICommunityErasureFacade, CommunityErasureFacade>();

        services.AddScoped<IModerationBusiness, ModerationBusiness>();

        services.AddScoped<IModerationDataLayer, ModerationDataLayer>();
        services.AddScoped<IModerationRepository, ModerationRepository>();

        ProblemResults.RegisterCodes(typeof(CommunityErrorCodes).Assembly);
        return services;
    }
}
