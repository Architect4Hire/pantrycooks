using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Search.Domain.Business;
using PantryCooks.Search.Domain.Data;
using PantryCooks.Search.Domain.Facade;
using PantryCooks.Search.Domain.Gateways;
using PantryCooks.Search.Domain.Managers.Home;
using PantryCooks.Search.Domain.Managers.Hubs;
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

        // The seasonal row's hemisphere (RP.1.17, PC-206); northern unless a deployment says otherwise, and how
        // often the Worker weighs the leaderboard into the trending row (PC-203).
        builder.Services.AddOptions<HomeFeedOptions>().Bind(builder.Configuration.GetSection(HomeFeedOptions.SectionName));
        builder.Services.AddOptions<TrendingOptions>().Bind(builder.Configuration.GetSection(TrendingOptions.SectionName));

        // How long a hub's figures are held, and what a hub calls quick (RP.1.18, PC-212).
        builder.Services.AddOptions<HubOptions>().Bind(builder.Configuration.GetSection(HubOptions.SectionName));
        return builder;
    }

    /// <summary>Search's layers. Tests call it beside their own context, and replace the Gateways.</summary>
    internal static IServiceCollection AddSearch(IServiceCollection services)
    {
        // Defaults without configuration, so a test host that calls only this still resolves them.
        services.AddOptions<HomeFeedOptions>();
        services.AddOptions<HubOptions>()
            .Validate(options => options.CountsLife > TimeSpan.Zero, $"{HubOptions.SectionName}:CountsLife must be positive.")
            .Validate(options => options.QuickMinutes > 0, $"{HubOptions.SectionName}:QuickMinutes must be positive.")
            .ValidateOnStart();
        services.AddOptions<TrendingOptions>()
            .Validate(options => options.FirstDelay > TimeSpan.Zero, $"{TrendingOptions.SectionName}:FirstDelay must be positive.")
            .Validate(options => options.Interval > TimeSpan.Zero, $"{TrendingOptions.SectionName}:Interval must be positive.")
            .Validate(options => options.Depth > 0, $"{TrendingOptions.SectionName}:Depth must be positive.")
            .ValidateOnStart();

        services.AddScoped<IRecipeSearchFacade, RecipeSearchFacade>();
        services.AddScoped<IHomeFeedFacade, HomeFeedFacade>();
        services.AddScoped<IRecipeHubFacade, RecipeHubFacade>();
        services.AddScoped<ITrendingFacade, TrendingFacade>();
        services.AddScoped<ISearchProjectionFacade, SearchProjectionFacade>();
        services.AddScoped<ISearchIndexingFacade, SearchIndexingFacade>();

        services.AddScoped<IRecipeSearchBusiness, RecipeSearchBusiness>();
        services.AddScoped<IHomeFeedBusiness, HomeFeedBusiness>();
        services.AddScoped<IRecipeHubBusiness, RecipeHubBusiness>();
        services.AddScoped<ITrendingBusiness, TrendingBusiness>();
        services.AddScoped<ISearchProjectionBusiness, SearchProjectionBusiness>();
        services.AddScoped<ISearchIndexingBusiness, SearchIndexingBusiness>();

        services.AddScoped<ISearchDataLayer, SearchDataLayer>();

        // One per service: the facets' taxonomy values are held between searches, not read on each (RP.1.16, PC-199).
        services.AddSingleton<TaxonomyFacetValues>();

        // One per service too: every hub's figures are one grouped read, held between requests (RP.1.18, PC-212).
        services.AddSingleton<HubCounts>();
        services.AddScoped<ISearchProjectionRepository, SearchProjectionRepository>();

        services.AddScoped<ISearchIndexGateway, MeilisearchIndexGateway>();
        services.AddScoped<IRecipesPublicationGateway, RecipesPublicationGateway>();
        services.AddScoped<ICatalogReferenceGateway, CatalogReferenceGateway>();

        ProblemResults.RegisterCodes(typeof(SearchErrorCodes).Assembly);
        return services;
    }
}
