using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Catalog.Domain.Business;
using PantryCooks.Catalog.Domain.Data;
using PantryCooks.Catalog.Domain.Facade;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Reference;

namespace PantryCooks.Catalog.Domain;

public static class CatalogDomain
{
    /// <summary>The producer name its events carry: the first segment of <c>Catalog.TaxonomyTermChanged</c>.</summary>
    public const string ServiceName = "Catalog";

    /// <summary>The context in the <c>catalog</c> schema, the catalogue's options and its layers.</summary>
    public static TBuilder AddCatalogDomain<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddServiceDbContext<CatalogDbContext, TBuilder>(ServiceName);
        builder.Services.AddOptions<CatalogOptions>()
            .Bind(builder.Configuration.GetSection(CatalogOptions.SectionName))
            .ValidateOnStart();

        AddCatalog(builder.Services);
        return builder;
    }

    /// <summary>The catalogue's layers. Tests call it beside their own context.</summary>
    internal static IServiceCollection AddCatalog(IServiceCollection services)
    {
        services.AddOptions<CatalogOptions>();
        services.AddSingleton<IValidateOptions<CatalogOptions>, CatalogOptionsValidator>();

        services.AddScoped<ICatalogFacade, CatalogFacade>();
        services.AddScoped<IIngredientAdminFacade, IngredientAdminFacade>();
        services.AddScoped<IStarterCatalogueFacade, StarterCatalogueFacade>();
        services.AddScoped<ITaxonomyFacade, TaxonomyFacade>();
        services.AddScoped<ITaxonomyAdminFacade, TaxonomyAdminFacade>();
        services.AddScoped<ICatalogErasureFacade, CatalogErasureFacade>();

        services.AddScoped<ICatalogLookupBusiness, CatalogLookupBusiness>();
        services.AddScoped<IIngredientAdminBusiness, IngredientAdminBusiness>();
        services.AddScoped<IStarterCatalogueBusiness, StarterCatalogueBusiness>();
        services.AddScoped<ITaxonomyBusiness, TaxonomyBusiness>();
        services.AddScoped<ITaxonomyAdminBusiness, TaxonomyAdminBusiness>();

        services.AddScoped<IIngredientDataLayer, IngredientDataLayer>();
        services.AddScoped<IIngredientRepository, IngredientRepository>();
        services.AddScoped<IIngredientEvents, IngredientEvents>();
        services.AddScoped<ITaxonomyDataLayer, TaxonomyDataLayer>();
        services.AddScoped<ITaxonomyAdminDataLayer, TaxonomyAdminDataLayer>();
        services.AddScoped<ITaxonomyRepository, TaxonomyRepository>();
        services.AddScoped<ICatalogErasureDataLayer, CatalogErasureDataLayer>();

        ProblemResults.RegisterCodes(typeof(CatalogErrorCodes).Assembly);
        return services;
    }
}
