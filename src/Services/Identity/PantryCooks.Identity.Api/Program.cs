using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Identity.Api.Consumers;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain;
using PantryCooks.Media.Contracts;

// The Identity service (RP.0.5): local accounts, email confirmation, password reset and change, and the internal
// session checks the gateway signs browsers in with (.claude/rules/auth.md).
//
// It publishes two events: AccountRegistered (RP.5.1), and AccountDeletionRequested. It consumes each participating
// service's answer to the second, which is what completes a deletion (RP.0.8's PC-53, built with Media in RP.1.1,
// joined by Recipes in RP.1.2, by Catalog in RP.3.1, by Community in RP.3.2, by the AI service in RP.3.3, by Editorial
// in RP.4.1, by Commerce in RP.4.6 and by Household in RP.5.1). Each service's answer is its own contract on its own
// topic, so each is named in full here: all are `AccountDataErasedV1`.

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddIdentityDomain();
builder.AddServiceMessaging(messaging => messaging
    .Subscribe<AccountDataErasedV1, MediaAccountDataErasedConsumer>()
    .Subscribe<PantryCooks.Recipes.Contracts.AccountDataErasedV1, RecipesAccountDataErasedConsumer>()
    .Subscribe<PantryCooks.Catalog.Contracts.AccountDataErasedV1, CatalogAccountDataErasedConsumer>()
    .Subscribe<PantryCooks.Community.Contracts.AccountDataErasedV1, CommunityAccountDataErasedConsumer>()
    .Subscribe<PantryCooks.Ai.Contracts.AccountDataErasedV1, AiAccountDataErasedConsumer>()
    .Subscribe<PantryCooks.Editorial.Contracts.AccountDataErasedV1, EditorialAccountDataErasedConsumer>()
    .Subscribe<PantryCooks.Commerce.Contracts.AccountDataErasedV1, CommerceAccountDataErasedConsumer>()
    .Subscribe<PantryCooks.Household.Contracts.AccountDataErasedV1, HouseholdAccountDataErasedConsumer>());
builder.AddServiceApi(IdentityService.Name);

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

app.Run();
