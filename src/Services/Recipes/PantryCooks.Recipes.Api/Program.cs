using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Identity.Contracts;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Api.Consumers;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain;

// The Recipes service (RP.1.2, RC-01): the recipe aggregate root — a title, a stable slug with every slug it has
// ever had, a summary, and the Media pictures it shows. Its public read is a recipe page's one required call; the
// editors' routes are behind the Editor platform role until the community submission prompt (CM-01).
//
// It publishes one event: Recipes.AccountDataErased, its answer to Identity's AccountDeletionRequested (PC-53,
// PC-101). RecipeSubmitted, RecipeVersionPublished and RecipeHidden arrive with their first subscribers (Community's
// moderation, Search's index), because a topic is declared with a subscription (PC-18) and an event no one reads is
// dead code.
//
// It consumes two: Media.MediaReady, into the projection a recipe page draws its photographs from, and Identity's
// deletion, which erases that projection.

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddRecipesDomain();
builder.AddServiceMessaging(messaging => messaging
    .Subscribe<MediaReadyV1, MediaReadyConsumer>()
    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>());
builder.AddServiceApi(RecipesService.Name);

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

app.Run();
