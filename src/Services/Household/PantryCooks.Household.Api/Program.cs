using Microsoft.Extensions.DependencyInjection.Extensions;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Household.Api.Consumers;
using PantryCooks.Household.Api.Hosting;
using PantryCooks.Household.Api.Realtime;
using PantryCooks.Household.Contracts;
using PantryCooks.Household.Domain;
using PantryCooks.Household.Domain.Gateways.Realtime;
using PantryCooks.Identity.Contracts;
using PantryCooks.Recipes.Contracts;

// The Household service (AC-02, RP.5.1): households, who belongs to them, and the invitations into them. The household
// is the tenant for everything this service will own — shopping lists, meal plans and the pantry arrive with their own
// prompts — so what is here first is the scope they are all filtered to (.claude/rules/tenancy.md).
//
// It consumes two of Identity's events: AccountRegistered, which gives an account its personal household, and
// AccountDeletionRequested, which it answers with Household.AccountDataErased (PC-53), the one event it publishes. It asks
// nothing of Identity: a household's people are known by names they choose here.
//
// It makes one synchronous read of another service in a request: Recipes', for a recipe's lines as the cook's page showed
// them, when a cook adds them to a shopping list (SL-01, RP.5.2).
//
// And it keeps a copy of Catalog's ingredients and aisles, which a shopping list groups its lines by (SL-04, RP.5.4):
// Catalog.IngredientChanged keeps it, and Catalog's internal reads fill it when the service starts, never in a request.
//
// It is also the first service with a real-time surface (SL-06, NF-05, RP.5.7): one hub, at /hubs/household/{slug}, over
// which a change to a shared list reaches every member's other devices. The hub takes nothing from a client and sends no
// content — the pages re-read (HouseholdHub).

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddHouseholdDomain();
builder.AddServiceMessaging(messaging => messaging
    .Subscribe<AccountRegisteredV1, AccountRegisteredConsumer>()
    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>()
    .Subscribe<IngredientChangedV1, IngredientChangedConsumer>());
builder.AddServiceApi(HouseholdService.Name);
builder.AddServiceIdentity(HouseholdService.Name);
builder.Services.AddInternalServiceClient<RecipesInternalClient>(RecipesService.Name, RecipesInternalClient.Resource);
builder.Services.AddInternalServiceClient<CatalogInternalClient>(CatalogService.Name, CatalogInternalClient.Resource);
// The household's live lists (RP.5.7). Redis is the backplane where one is configured, so two instances of this service
// reach one household; with none it is in-process, which is what a single local instance and the tests run on.
builder.Services.AddOptions<HouseholdRealtimeOptions>()
    .Bind(builder.Configuration.GetSection(HouseholdRealtimeOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();
var realtime = builder.Services.AddSignalR();
if (builder.Configuration.GetConnectionString("cache") is { Length: > 0 } backplane)
{
    realtime.AddStackExchangeRedis(backplane, options => options.Configuration.ChannelPrefix =
        StackExchange.Redis.RedisChannel.Literal("household-realtime"));
}

builder.Services.Replace(ServiceDescriptor.Singleton<IHouseholdLive, SignalRHouseholdLive>());

builder.Services.AddHostedService<CatalogBackfill>();
builder.Services.AddHostedService<InvitationSweep>();

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

// After UseServiceApi, which sets up authentication and authorization: the hub is behind the same gateway-token policy
// every route is, and enters its household itself (.claude/rules/tenancy.md, "Resolution").
app.MapHub<HouseholdHub>(HouseholdHub.Path);

app.Run();
