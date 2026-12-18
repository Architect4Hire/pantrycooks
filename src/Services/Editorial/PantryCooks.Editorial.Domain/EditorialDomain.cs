using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Editorial.Domain.Business;
using PantryCooks.Editorial.Domain.Data;
using PantryCooks.Editorial.Domain.Facade;
using PantryCooks.Editorial.Domain.Gateways.Recipes;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain;

public static class EditorialDomain
{
    /// <summary>The producer name its events carry: the first segment of <c>Editorial.AccountDataErased</c>.</summary>
    public const string ServiceName = "Editorial";

    /// <summary>The context in the <c>editorial</c> schema and the desk's layers.</summary>
    public static TBuilder AddEditorialDomain<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddServiceDbContext<EditorialDbContext, TBuilder>(ServiceName);

        builder.Services.AddOptions<EditorialScheduleOptions>()
            .Bind(builder.Configuration.GetSection(EditorialScheduleOptions.SectionName))
            .Validate(options => options.Batch > 0, "Editorial:Schedule:Batch must be positive.")
            .Validate(options => options.Interval > TimeSpan.Zero, "Editorial:Schedule:Interval must be positive.")
            .ValidateOnStart();

        AddEditorial(builder.Services);
        return builder;
    }

    /// <summary>The desk's layers. Tests call it beside their own context.</summary>
    internal static IServiceCollection AddEditorial(IServiceCollection services)
    {
        // Registered here as well as bound above, so every layer has options whichever entry point built the host.
        services.AddOptions<EditorialScheduleOptions>();

        services.AddScoped<IEditorialDeskFacade, EditorialDeskFacade>();
        services.AddScoped<IEditorialScheduleFacade, EditorialScheduleFacade>();
        services.AddScoped<IEditorialErasureFacade, EditorialErasureFacade>();
        services.AddScoped<IRecipeTestFacade, RecipeTestFacade>();
        services.AddScoped<IContributorDeskFacade, ContributorDeskFacade>();
        services.AddScoped<IContributorPageFacade, ContributorPageFacade>();
        services.AddScoped<IArticleDeskFacade, ArticleDeskFacade>();
        services.AddScoped<IArticlePageFacade, ArticlePageFacade>();

        services.AddScoped<IEditorialItemBusiness, EditorialItemBusiness>();
        services.AddScoped<IRecipeTestBusiness, RecipeTestBusiness>();
        services.AddScoped<IContributorBusiness, ContributorBusiness>();
        services.AddScoped<IArticleBusiness, ArticleBusiness>();

        services.AddScoped<IEditorialItemDataLayer, EditorialItemDataLayer>();
        services.AddScoped<IEditorialItemRepository, EditorialItemRepository>();
        services.AddScoped<IRecipeTestDataLayer, RecipeTestDataLayer>();
        services.AddScoped<IRecipeTestRepository, RecipeTestRepository>();
        services.AddScoped<IContributorDataLayer, ContributorDataLayer>();
        services.AddScoped<IContributorRepository, ContributorRepository>();
        services.AddScoped<IArticleDataLayer, ArticleDataLayer>();
        services.AddScoped<IArticleRepository, ArticleRepository>();

        // Over Recipes' typed internal client, which the Api registers with its service token and discovery
        // (AddInternalServiceClient); a test host gives the gateway a stand-in instead.
        services.AddScoped<IRecipeSubjectGateway, RecipeSubjectGateway>();

        ProblemResults.RegisterCodes(typeof(EditorialErrorCodes).Assembly);
        return services;
    }
}
