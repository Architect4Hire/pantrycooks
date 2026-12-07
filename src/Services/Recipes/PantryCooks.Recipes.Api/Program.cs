using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Identity.Contracts;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Api.Consumers;
using PantryCooks.Recipes.Api.Hosting;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain;

// The Recipes service (RP.1.2, RC-01): the recipe aggregate root — a title, a stable slug with every slug it has
// ever had, a summary, the Media pictures it shows, and the managed taxonomy terms it is described by (RP.1.6). Its
// public read is a recipe page's one required call; the editors' routes are behind the Editor platform role until
// the community submission prompt (CM-01).
//
// It publishes one event: Recipes.AccountDataErased, its answer to Identity's AccountDeletionRequested (PC-53,
// PC-101). RecipeSubmitted, RecipeVersionPublished and RecipeHidden arrive with their first subscribers (Community's
// moderation, Search's index), because a topic is declared with a subscription (PC-18) and an event no one reads is
// dead code.
//
// It consumes four: Media.MediaReady, into the projection a recipe page draws its photographs from;
// Catalog.TaxonomyTermChanged, into the projection a recipe's terms are checked against and drawn from;
// Catalog.IngredientChanged, into the projection its ingredient line parser matches against (RP.1.8); and
// Identity's deletion, which erases the pictures' projection.
//
// And it makes two synchronous reads of another service: Catalog's list of every taxonomy term (PC-130) and of every
// canonical ingredient (PC-141), once each when it starts, to backfill those projections. Never inside a request.

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddRecipesDomain();
builder.AddServiceMessaging(messaging => messaging
    .Subscribe<MediaReadyV1, MediaReadyConsumer>()
    .Subscribe<TaxonomyTermChangedV1, TaxonomyTermChangedConsumer>()
    .Subscribe<IngredientChangedV1, IngredientChangedConsumer>()
    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>());
builder.AddServiceApi(RecipesService.Name);

// Its identity at the gateway's token endpoint, and Catalog's typed internal client: service discovery, a service
// token for Catalog's audience, and a ceiling on the whole call (.claude/rules/services.md, "Communication").
builder.AddServiceIdentity(RecipesService.Name);
builder.Services.AddInternalServiceClient<CatalogInternalClient>(CatalogService.Name, CatalogInternalClient.Resource);
builder.Services.AddHostedService<TaxonomyBackfill>();
builder.Services.AddHostedService<IngredientBackfill>();
builder.Services.AddHostedService<LineParseSweep>();

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

app.Run();
