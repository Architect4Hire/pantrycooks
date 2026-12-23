using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PantryCooks.BuildingBlocks.Mail;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Household.Domain.Business;
using PantryCooks.Household.Domain.Data;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Gateways.Catalog;
using PantryCooks.Household.Domain.Gateways.Mail;
using PantryCooks.Household.Domain.Gateways.Realtime;
using PantryCooks.Household.Domain.Gateways.Recipes;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Domain.Managers.Tenancy;

namespace PantryCooks.Household.Domain;

public static class HouseholdDomain
{
    /// <summary>The producer name its events carry: the first segment of <c>Household.AccountDataErased</c>.</summary>
    public const string ServiceName = "Household";

    /// <summary>The context in the <c>household</c> schema, the service's layers, and the mail server invitations go through.</summary>
    public static TBuilder AddHouseholdDomain<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddServiceDbContext<HouseholdDbContext, TBuilder>(ServiceName);
        builder.Services.AddOptions<HouseholdOptions>()
            .Bind(builder.Configuration.GetSection(HouseholdOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddOptions<InvitationMailOptions>()
            .Bind(builder.Configuration.GetSection(InvitationMailOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Without a mail server the service still starts, and an owner is given each link to pass on.
        if (SmtpEndpoint.Parse(builder.Configuration.GetConnectionString(SmtpEndpoint.ConnectionName)) is { } endpoint)
        {
            builder.Services.AddSingleton(endpoint);
        }

        AddHouseholds(builder.Services);
        return builder;
    }

    /// <summary>The service's layers. Tests call it beside their own context.</summary>
    internal static IServiceCollection AddHouseholds(IServiceCollection services)
    {
        services.AddOptions<HouseholdOptions>();
        services.AddOptions<InvitationMailOptions>();

        // One household to a request: the context's filters and every layer read the same instance.
        services.AddScoped<HouseholdContext>();
        services.AddScoped<IHouseholdContext>(provider => provider.GetRequiredService<HouseholdContext>());

        services.AddScoped<IHouseholdAccessFacade, HouseholdAccessFacade>();
        services.AddScoped<IHouseholdFacade, HouseholdFacade>();
        services.AddScoped<IInvitationFacade, InvitationFacade>();
        services.AddScoped<IHouseholdAccountFacade, HouseholdAccountFacade>();
        services.AddScoped<IShoppingListFacade, ShoppingListFacade>();
        services.AddScoped<IShoppingListBusiness, ShoppingListBusiness>();
        services.AddScoped<IShoppingListDataLayer, ShoppingListDataLayer>();
        services.AddScoped<IMealPlanFacade, MealPlanFacade>();
        services.AddScoped<IMealPlanBusiness, MealPlanBusiness>();
        services.AddScoped<IMealPlanDataLayer, MealPlanDataLayer>();
        services.AddScoped<IStoreFacade, StoreFacade>();
        services.AddScoped<IStoreBusiness, StoreBusiness>();
        services.AddScoped<IStoreDataLayer, StoreDataLayer>();

        // The copy of Catalog's ingredients and aisles a list groups by (RP.5.4), read through Catalog's typed internal
        // client, which the Api registers; a test host gives the gateway a stand-in instead.
        services.AddScoped<ICatalogCopyFacade, CatalogCopyFacade>();
        services.AddScoped<ICatalogCopyBusiness, CatalogCopyBusiness>();
        services.AddScoped<ICatalogCopyDataLayer, CatalogCopyDataLayer>();
        services.AddScoped<ICatalogGateway, CatalogGateway>();

        // Over Recipes' typed internal client, which the Api registers with its service token and discovery; a test host
        // gives the gateway a stand-in instead.
        services.AddScoped<IRecipeShoppingGateway, RecipeShoppingGateway>();

        services.AddScoped<IHouseholdBusiness, HouseholdBusiness>();
        services.AddScoped<IInvitationBusiness, InvitationBusiness>();
        services.AddScoped<IHouseholdErasureBusiness, HouseholdErasureBusiness>();

        services.AddScoped<IHouseholdDataLayer, HouseholdDataLayer>();
        services.AddScoped<IInvitationDataLayer, InvitationDataLayer>();
        services.AddScoped<IHouseholdErasureDataLayer, HouseholdErasureDataLayer>();
        services.AddScoped<IHouseholdRepository, HouseholdRepository>();
        services.AddScoped<IInvitationRepository, InvitationRepository>();
        services.AddScoped<IHouseholdTransactions, HouseholdTransactions>();

        services.AddSingleton<IInvitationMailGateway, InvitationMailGateway>();

        // The household's open pages (SL-06, RP.5.7). The Api replaces this with the hub's own; a host with no
        // real-time transport keeps it, because nothing is connected to it.
        services.AddSingleton<IHouseholdLive, SilentHouseholdLive>();

        ProblemResults.RegisterCodes(typeof(HouseholdErrorCodes).Assembly);
        return services;
    }
}
