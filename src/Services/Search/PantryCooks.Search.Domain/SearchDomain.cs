using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Search.Domain.Business;
using PantryCooks.Search.Domain.Data;
using PantryCooks.Search.Domain.Facade;
using PantryCooks.Search.Domain.Gateways;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Domain;

public static class SearchDomain
{
    /// <summary>The producer name its messages carry: the first segment of <c>Search.IndexRecipes</c>.</summary>
    public const string ServiceName = "Search";

    /// <summary>The Aspire resource the engine is (PC-176), and the connection string its client is made from.</summary>
    public const string IndexConnectionName = "search-index";

    /// <summary>The context in the <c>search</c> schema and Search's layers.</summary>
    public static TBuilder AddSearchDomain<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddServiceDbContext<SearchDbContext, TBuilder>(ServiceName);
        AddSearch(builder.Services);
        return builder;
    }

    /// <summary>Search's layers. Tests call it beside their own context, and replace the Gateways.</summary>
    internal static IServiceCollection AddSearch(IServiceCollection services)
    {
        services.AddScoped<IRecipeSearchFacade, RecipeSearchFacade>();
        services.AddScoped<ISearchProjectionFacade, SearchProjectionFacade>();
        services.AddScoped<ISearchIndexingFacade, SearchIndexingFacade>();

        services.AddScoped<IRecipeSearchBusiness, RecipeSearchBusiness>();
        services.AddScoped<ISearchProjectionBusiness, SearchProjectionBusiness>();
        services.AddScoped<ISearchIndexingBusiness, SearchIndexingBusiness>();

        services.AddScoped<ISearchDataLayer, SearchDataLayer>();

        // One per service: the facets' taxonomy values are held between searches, not read on each (RP.1.16, PC-199).
        services.AddSingleton<TaxonomyFacetValues>();
        services.AddScoped<ISearchProjectionRepository, SearchProjectionRepository>();

        services.AddScoped<ISearchIndexGateway, MeilisearchIndexGateway>();
        services.AddScoped<IRecipesPublicationGateway, RecipesPublicationGateway>();
        services.AddScoped<ICatalogReferenceGateway, CatalogReferenceGateway>();

        ProblemResults.RegisterCodes(typeof(SearchErrorCodes).Assembly);
        return services;
    }
}
