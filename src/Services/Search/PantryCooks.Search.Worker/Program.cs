using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Search.Contracts;
using PantryCooks.Search.Domain;
using PantryCooks.Search.Worker.Consumers;
using PantryCooks.Search.Worker.Hosting;

// Search's indexing host (RP.1.13): it reads Search.IndexRecipes and Search.SyncSynonyms from `search-indexing` and
// writes the Meilisearch index from Search's own copy (PC-176, PC-177). When it starts it creates the index, applies its
// settings and synonyms, and rebuilds the documents if the engine has lost them. It also works out the home page's
// trending row on a schedule (RP.1.17). No HTTP surface — the Api owns Search's routes — so it has health checks and
// telemetry from ServiceDefaults and nothing else.

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();
builder.AddSearchDomain();
builder.AddMeilisearchClient(SearchDomain.IndexConnectionName);
builder.AddServiceMessaging(messaging => messaging
    .Receive<IndexRecipesV1, IndexRecipesConsumer>()
    .Receive<SyncSynonymsV1, SyncSynonymsConsumer>());

// Its identity at the gateway's token endpoint, and the typed internal clients Search's data layer is built from.
// The Worker never calls them — the backfills that read Recipes and Catalog are the Api's (PC-179) — but the data
// layer it does use takes them, so without these nothing in Search's domain resolves here and the Worker prepares
// no index at all. The same credential as its Api, which is what `.claude/rules/aspire.md` gives a Worker.
builder.AddServiceIdentity(SearchService.Name);
builder.Services.AddInternalServiceClient<RecipesInternalClient>(RecipesService.Name, RecipesInternalClient.Resource);
builder.Services.AddInternalServiceClient<CatalogInternalClient>(CatalogService.Name, CatalogInternalClient.Resource);
builder.Services.AddHostedService<IndexBootstrap>();

// And it works out the home page's trending row from Search's copy of Recipes' view leaderboard (RP.1.17, PC-203),
// so a visitor's request reads an order rather than computing one.
builder.Services.AddHostedService<TrendingSweep>();

builder.Build().Run();
