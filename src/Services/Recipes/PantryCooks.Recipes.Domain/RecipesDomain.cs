using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Recipes.Domain.Business;
using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Gateways.Catalog;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain;

public static class RecipesDomain
{
    /// <summary>The producer name its events will carry: the first segment of <c>Recipes.RecipeSubmitted</c>.</summary>
    public const string ServiceName = "Recipes";

    /// <summary>The context in the <c>recipes</c> schema and the service's layers.</summary>
    public static TBuilder AddRecipesDomain<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddServiceDbContext<RecipesDbContext, TBuilder>(ServiceName);

        AddRecipes(builder.Services);
        return builder;
    }

    /// <summary>Recipes' layers. Tests call it beside their own context, so what runs is the code that ships.</summary>
    internal static IServiceCollection AddRecipes(IServiceCollection services)
    {
        services.AddScoped<IRecipeFacade, RecipeFacade>();
        services.AddScoped<IRecipeAdminFacade, RecipeAdminFacade>();
        services.AddScoped<IRecipePictureFacade, RecipePictureFacade>();
        services.AddScoped<IRecipeErasureFacade, RecipeErasureFacade>();
        services.AddScoped<IRecipeTaxonomyFacade, RecipeTaxonomyFacade>();
        services.AddScoped<IRecipeIngredientFacade, RecipeIngredientFacade>();
        services.AddScoped<IRecipeTagFacade, RecipeTagFacade>();

        services.AddScoped<IRecipeSitemapFacade, RecipeSitemapFacade>();
        services.AddScoped<IRecipePublicationFacade, RecipePublicationFacade>();
        services.AddScoped<IRecipePublicationBusiness, RecipePublicationBusiness>();
        services.AddScoped<IRecipeReadBusiness, RecipeReadBusiness>();
        services.AddScoped<IRecipeSitemapBusiness, RecipeSitemapBusiness>();
        services.AddSingleton(RecipeSitemapPaging.Default);
        services.AddScoped<IRecipeAdminBusiness, RecipeAdminBusiness>();
        services.AddScoped<IRecipePictureProjectionBusiness, RecipePictureProjectionBusiness>();
        services.AddScoped<ITaxonomyProjectionBusiness, TaxonomyProjectionBusiness>();
        services.AddScoped<IIngredientProjectionBusiness, IngredientProjectionBusiness>();
        services.AddScoped<ILineParseSweepBusiness, LineParseSweepBusiness>();
        services.AddScoped<ITagRefreshSweepBusiness, TagRefreshSweepBusiness>();
        services.AddScoped<IRecipeTagBusiness, RecipeTagBusiness>();

        services.AddScoped<IRecipeDataLayer, RecipeDataLayer>();
        services.AddScoped<IRecipeRepository, RecipeRepository>();
        services.AddScoped<ITaxonomyProjectionDataLayer, TaxonomyProjectionDataLayer>();
        services.AddScoped<ITaxonomyProjectionRepository, TaxonomyProjectionRepository>();
        services.AddScoped<IIngredientProjectionDataLayer, IngredientProjectionDataLayer>();
        services.AddScoped<IIngredientProjectionRepository, IngredientProjectionRepository>();

        // Over Catalog's typed internal client, which the Api registers with its service token and discovery
        // (AddInternalServiceClient); a test host gives the gateway a stand-in instead.
        services.AddScoped<ICatalogTaxonomyGateway, CatalogTaxonomyGateway>();
        services.AddScoped<ICatalogIngredientGateway, CatalogIngredientGateway>();

        ProblemResults.RegisterCodes(typeof(RecipeErrorCodes).Assembly);
        return services;
    }
}
