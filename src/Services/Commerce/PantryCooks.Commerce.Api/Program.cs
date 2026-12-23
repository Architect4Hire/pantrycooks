using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Commerce.Api.Consumers;
using PantryCooks.Commerce.Api.Hosting;
using PantryCooks.Commerce.Contracts;
using PantryCooks.Commerce.Domain;
using PantryCooks.Identity.Contracts;

// The Commerce service (GR-09, RP.4.6): affiliate links for equipment and specialty ingredients, which is the first
// thing it owns. An editor keeps the links; a recipe page is told which ones are for what the recipe uses, and an
// article names the ones its writer placed. Since RP.4.7 it also says which display-ad slots a recipe and an article
// carry (MN-01), which is none until the deployment names a page to frame. Grocery partners, sponsored placements and
// premium arrive with their own prompts (.claude/rules/commerce.md).
//
// Its public reads take no account and answer every visitor alike, and an address is shown exactly as an editor wrote
// it: a link carries no account data because there is nowhere for any to come from.
//
// It consumes three: Catalog.TaxonomyTermChanged and Catalog.IngredientChanged, into the copy of Catalog's equipment
// and ingredients a link is for; and Identity.AccountDeletionRequested, because its admin audit log names who changed a
// link, which it answers with Commerce.AccountDataErased (PC-53) — the one event it publishes.

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddCommerceDomain();
builder.AddServiceMessaging(messaging => messaging
    .Subscribe<TaxonomyTermChangedV1, TaxonomyTermChangedConsumer>()
    .Subscribe<IngredientChangedV1, IngredientChangedConsumer>()
    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>());
builder.AddServiceApi(CommerceService.Name);

// Its identity at the gateway's token endpoint, and the typed internal client its backfill reads Catalog through:
// service discovery, a service token for Catalog's audience, and a ceiling on the whole call.
builder.AddServiceIdentity(CommerceService.Name);
builder.Services.AddInternalServiceClient<CatalogInternalClient>(CatalogService.Name, CatalogInternalClient.Resource);
builder.Services.AddHostedService<CatalogSubjectBackfill>();

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

app.Run();
