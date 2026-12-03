using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Catalog.Api.Hosting;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain;

// The Catalog service (RP.0.9): the canonical ingredient catalogue — public lookups and reads, the editors' changes,
// and the starter catalogue it loads once. It publishes no event yet (PC-60).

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
