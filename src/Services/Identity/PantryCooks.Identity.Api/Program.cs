using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Identity.Api.Consumers;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain;
using PantryCooks.Media.Contracts;

// The Identity service (RP.0.5): local accounts, email confirmation, password reset and change, and the internal
// session checks the gateway signs browsers in with (.claude/rules/auth.md).
//
// It publishes one event, AccountDeletionRequested, and consumes each participating service's answer to it, which is
// what completes a deletion (RP.0.8's PC-53, built with Media in RP.1.1 and joined by Recipes in RP.1.2). Each
// service's answer is its own contract on its own topic, so the two are named in full here: both are
// `AccountDataErasedV1`.

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddIdentityDomain();
builder.AddServiceMessaging(messaging => messaging
    .Subscribe<AccountDataErasedV1, MediaAccountDataErasedConsumer>()
    .Subscribe<PantryCooks.Recipes.Contracts.AccountDataErasedV1, RecipesAccountDataErasedConsumer>()
    .Subscribe<PantryCooks.Catalog.Contracts.AccountDataErasedV1, CatalogAccountDataErasedConsumer>());
builder.AddServiceApi(IdentityService.Name);

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

app.Run();
