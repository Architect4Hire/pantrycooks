using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Catalog.Api.Hosting;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain;

// The Catalog service (RP.0.9): the canonical ingredient catalogue — public lookups and reads, the editors' changes,
// and the starter catalogue it loads once — and the managed taxonomy recipes are described by (RP.1.6).
//
// It publishes one event, Catalog.TaxonomyTermChanged, which Recipes projects; its internal read of every term is
// what that projection is backfilled from. IngredientChanged and IngredientsMerged arrive with their first
// subscriber (PC-60).

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddCatalogDomain();
builder.AddServiceMessaging();
builder.AddServiceApi(CatalogService.Name);
builder.Services.AddHostedService<StarterCatalogueLoader>();

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

app.Run();
