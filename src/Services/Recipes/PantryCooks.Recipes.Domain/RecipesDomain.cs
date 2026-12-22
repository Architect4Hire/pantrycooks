using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Recipes.Domain.Business;
using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Gateways.Catalog;
using PantryCooks.Recipes.Domain.Managers.Assist;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Samples;
using PantryCooks.Recipes.Domain.Managers.Views;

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

        // How often the view-ranking pass runs, and what it counts (RP.1.17, PC-202).
        builder.Services.AddOptions<RecipeViewRankingOptions>()
            .Bind(builder.Configuration.GetSection(RecipeViewRankingOptions.SectionName));

        // How many recipes one account may have in hand and send in a day (RP.3.5, PC-307).
        builder.Services.AddOptions<SubmissionOptions>()
            .Bind(builder.Configuration.GetSection(SubmissionOptions.Section));

        // Whether a member may ask for a draft to be read over, and how often (RP.3.6, AI-04).
        builder.Services.AddOptions<RecipeAssistOptions>()
            .Bind(builder.Configuration.GetSection(RecipeAssistOptions.Section));

        // Whether a developer's empty library fills itself with sample recipes (RP.1.17). Off unless a host says so.
        builder.Services.AddOptions<SampleRecipeOptions>()
            .Bind(builder.Configuration.GetSection(SampleRecipeOptions.SectionName));
        return builder;
    }

    /// <summary>Recipes' layers. Tests call it beside their own context, so what runs is the code that ships.</summary>
    internal static IServiceCollection AddRecipes(IServiceCollection services)
    {
        services.AddScoped<IRecipeFacade, RecipeFacade>();
        services.AddScoped<IRecipeShoppingFacade, RecipeShoppingFacade>();
        services.AddScoped<IRecipeViewRankingFacade, RecipeViewRankingFacade>();
        services.AddScoped<IRecipeAdminFacade, RecipeAdminFacade>();
        services.AddScoped<IRecipePictureFacade, RecipePictureFacade>();
        services.AddScoped<IRecipeModerationFacade, RecipeModerationFacade>();
        services.AddScoped<IRecipeTestKitchenFacade, RecipeTestKitchenFacade>();
        services.AddScoped<IRecipeErasureFacade, RecipeErasureFacade>();
        services.AddScoped<IRecipeTaxonomyFacade, RecipeTaxonomyFacade>();
        services.AddScoped<IRecipeIngredientFacade, RecipeIngredientFacade>();
        services.AddScoped<IRecipeTagFacade, RecipeTagFacade>();
        services.AddScoped<IRecipeBoxFacade, RecipeBoxFacade>();
        services.AddScoped<IRecipeSubmissionFacade, RecipeSubmissionFacade>();
        services.AddScoped<IRecipeAssistFacade, RecipeAssistFacade>();
        services.AddScoped<IRecipeDraftFacade, RecipeDraftFacade>();
        services.AddScoped<IRecipeAssistAnswerFacade, RecipeAssistAnswerFacade>();

        services.AddScoped<IRecipeSitemapFacade, RecipeSitemapFacade>();
        services.AddScoped<IRecipePublicationFacade, RecipePublicationFacade>();
        services.AddScoped<IRecipePublicationBusiness, RecipePublicationBusiness>();
        services.AddScoped<IRecipeReadBusiness, RecipeReadBusiness>();
        services.AddScoped<IRecipeSitemapBusiness, RecipeSitemapBusiness>();
        services.AddSingleton(RecipeSitemapPaging.Default);
        services.AddScoped<IRecipeContentBusiness, RecipeContentBusiness>();
        services.AddScoped<IRecipeAdminBusiness, RecipeAdminBusiness>();
        services.AddScoped<IRecipeSubmissionBusiness, RecipeSubmissionBusiness>();
        services.AddScoped<IRecipeAssistBusiness, RecipeAssistBusiness>();
        services.AddScoped<IRecipeModerationBusiness, RecipeModerationBusiness>();
        services.AddScoped<IRecipeTestKitchenBusiness, RecipeTestKitchenBusiness>();
        services.AddScoped<IRecipePictureProjectionBusiness, RecipePictureProjectionBusiness>();
        services.AddScoped<ITaxonomyProjectionBusiness, TaxonomyProjectionBusiness>();
        services.AddScoped<IIngredientProjectionBusiness, IngredientProjectionBusiness>();
        services.AddScoped<ILineParseSweepBusiness, LineParseSweepBusiness>();
        services.AddScoped<ITagRefreshSweepBusiness, TagRefreshSweepBusiness>();
        services.AddScoped<IRecipeViewRankingBusiness, RecipeViewRankingBusiness>();

        // Defaults without configuration, so a test host that calls only this still resolves them (RP.1.17).
        services.AddOptions<RecipeViewRankingOptions>()
            .Validate(options => options.FirstDelay > TimeSpan.Zero, $"{RecipeViewRankingOptions.SectionName}:FirstDelay must be positive.")
            .Validate(options => options.Interval > TimeSpan.Zero, $"{RecipeViewRankingOptions.SectionName}:Interval must be positive.")
            .Validate(options => options.Window > TimeSpan.Zero, $"{RecipeViewRankingOptions.SectionName}:Window must be positive.")
            .Validate(options => options.TopRecipes > 0, $"{RecipeViewRankingOptions.SectionName}:TopRecipes must be positive.")
            .Validate(options => options.MaxRowsRead > 0, $"{RecipeViewRankingOptions.SectionName}:MaxRowsRead must be positive.")
            .ValidateOnStart();
        services.AddScoped<IRecipeTagBusiness, RecipeTagBusiness>();
        services.AddScoped<IRecipeBoxBusiness, RecipeBoxBusiness>();

        // How many recipes one account may have in hand and send in a day (RP.3.5). Defaults without configuration,
        // so a test host that calls only this still resolves them.
        services.AddOptions<SubmissionOptions>()
            .Validate(options => options.MaxOpenDrafts > 0, $"{SubmissionOptions.Section}:MaxOpenDrafts must be positive.")
            .Validate(options => options.MaxSubmissionsADay > 0, $"{SubmissionOptions.Section}:MaxSubmissionsADay must be positive.")
            .ValidateOnStart();

        // How much AI help one account may ask for (RP.3.6). Defaults without configuration, so a test host that
        // calls only this still resolves them.
        services.AddOptions<RecipeAssistOptions>()
            .Validate(options => options.MaxAsksADay > 0, $"{RecipeAssistOptions.Section}:MaxAsksADay must be positive.")
            .ValidateOnStart();

        services.AddScoped<IRecipeDataLayer, RecipeDataLayer>();
        services.AddScoped<IRecipeRepository, RecipeRepository>();
        services.AddScoped<ITaxonomyProjectionDataLayer, TaxonomyProjectionDataLayer>();
        services.AddScoped<ITaxonomyProjectionRepository, TaxonomyProjectionRepository>();
        services.AddScoped<IIngredientProjectionDataLayer, IngredientProjectionDataLayer>();
        services.AddScoped<IIngredientProjectionRepository, IngredientProjectionRepository>();
        services.AddScoped<IRecipeBoxDataLayer, RecipeBoxDataLayer>();
        services.AddScoped<IRecipeBoxRepository, RecipeBoxRepository>();
        services.AddScoped<IRecipeAssistDataLayer, RecipeAssistDataLayer>();
        services.AddScoped<IRecipeAssistRepository, RecipeAssistRepository>();

        // Over Catalog's typed internal client, which the Api registers with its service token and discovery
        // (AddInternalServiceClient); a test host gives the gateway a stand-in instead.
        services.AddScoped<ICatalogTaxonomyGateway, CatalogTaxonomyGateway>();
        services.AddScoped<ICatalogIngredientGateway, CatalogIngredientGateway>();

        ProblemResults.RegisterCodes(typeof(RecipeErrorCodes).Assembly);
        return services;
    }
}
