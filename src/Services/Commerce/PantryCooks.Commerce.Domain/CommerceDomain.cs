using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Commerce.Domain.Business;
using PantryCooks.Commerce.Domain.Data;
using PantryCooks.Commerce.Domain.Facade;
using PantryCooks.Commerce.Domain.Gateways.Catalog;
using PantryCooks.Commerce.Domain.Managers.Affiliates;

namespace PantryCooks.Commerce.Domain;

public static class CommerceDomain
{
    /// <summary>The producer name its events carry: the first segment of <c>Commerce.AccountDataErased</c>.</summary>
    public const string ServiceName = "Commerce";

    /// <summary>The context in the <c>commerce</c> schema and the service's layers.</summary>
    public static TBuilder AddCommerceDomain<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddServiceDbContext<CommerceDbContext, TBuilder>(ServiceName);
        AddCommerce(builder.Services);
        return builder;
    }

    /// <summary>The service's layers. Tests call it beside their own context.</summary>
    internal static IServiceCollection AddCommerce(IServiceCollection services)
    {
        services.AddScoped<IAffiliatePlacementFacade, AffiliatePlacementFacade>();
        services.AddScoped<IAffiliateDeskFacade, AffiliateDeskFacade>();
        services.AddScoped<ICatalogSubjectFacade, CatalogSubjectFacade>();
        services.AddScoped<ICommerceErasureFacade, CommerceErasureFacade>();

        services.AddScoped<IAffiliatePlacementBusiness, AffiliatePlacementBusiness>();
        services.AddScoped<IAffiliateLinkBusiness, AffiliateLinkBusiness>();
        services.AddScoped<ICatalogSubjectBusiness, CatalogSubjectBusiness>();
        services.AddScoped<ICommerceErasureBusiness, CommerceErasureBusiness>();

        services.AddScoped<IAffiliateLinkDataLayer, AffiliateLinkDataLayer>();
        services.AddScoped<IAffiliateLinkRepository, AffiliateLinkRepository>();
        services.AddScoped<ICatalogSubjectDataLayer, CatalogSubjectDataLayer>();
        services.AddScoped<ICatalogSubjectRepository, CatalogSubjectRepository>();
        services.AddScoped<ICommerceErasureDataLayer, CommerceErasureDataLayer>();

        // Over Catalog's typed internal client, which the Api registers with its service token and discovery
        // (AddInternalServiceClient); a test host gives the gateway a stand-in instead.
        services.AddScoped<ICatalogSubjectGateway, CatalogSubjectGateway>();

        ProblemResults.RegisterCodes(typeof(AffiliateErrorCodes).Assembly);
        return services;
    }
}
