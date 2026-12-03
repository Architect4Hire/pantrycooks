using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Recipes.Domain.Business;
using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Facade;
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

        services.AddScoped<IRecipeReadBusiness, RecipeReadBusiness>();
        services.AddScoped<IRecipeAdminBusiness, RecipeAdminBusiness>();
        services.AddScoped<IRecipePictureProjectionBusiness, RecipePictureProjectionBusiness>();

        services.AddScoped<IRecipeDataLayer, RecipeDataLayer>();
        services.AddScoped<IRecipeRepository, RecipeRepository>();

        ProblemResults.RegisterCodes(typeof(RecipeErrorCodes).Assembly);
        return services;
    }
}
