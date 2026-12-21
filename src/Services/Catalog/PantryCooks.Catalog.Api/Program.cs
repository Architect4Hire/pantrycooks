using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Catalog.Api.Consumers;
using PantryCooks.Catalog.Api.Hosting;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain;
using PantryCooks.Identity.Contracts;

// The Catalog service (RP.0.9): the canonical ingredient catalogue — public lookups and reads, the editors' changes,
// and the starter catalogue it loads once — and the managed taxonomy recipes are described by (RP.1.6), which its
// editors change, with the landing copy of the hubs those terms have (RP.4.5).
//
// It publishes one event, Catalog.TaxonomyTermChanged, which Recipes projects; its internal read of every term is
// what that projection is backfilled from. IngredientsMerged arrives with its first subscriber (PC-60).
//
// Since RP.3.1 it also records who changed an ingredient (AD-09, the gap PC-62 left), which is the first thing it
// has ever held about anyone — so it answers Identity's AccountDeletionRequested with Catalog.AccountDataErased
// (PC-53).

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddCatalogDomain();
builder.AddServiceMessaging(messaging => messaging
    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>());
builder.AddServiceApi(CatalogService.Name);
builder.Services.AddHostedService<StarterCatalogueLoader>();

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

app.Run();
