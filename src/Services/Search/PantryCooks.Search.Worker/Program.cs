using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Search.Contracts;
using PantryCooks.Search.Domain;
using PantryCooks.Search.Worker.Consumers;
using PantryCooks.Search.Worker.Hosting;

// Search's indexing host (RP.1.13): it reads Search.IndexRecipes and Search.SyncSynonyms from `search-indexing` and
// writes the Meilisearch index from Search's own copy (PC-176, PC-177). When it starts it creates the index, applies its
// settings and synonyms, and rebuilds the documents if the engine has lost them. No HTTP surface — the Api owns
// Search's routes — so it has health checks and telemetry from ServiceDefaults and nothing else.

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();
builder.AddSearchDomain();
builder.AddMeilisearchClient(SearchDomain.IndexConnectionName);
builder.AddServiceMessaging(messaging => messaging
    .Receive<IndexRecipesV1, IndexRecipesConsumer>()
    .Receive<SyncSynonymsV1, SyncSynonymsConsumer>());
builder.Services.AddHostedService<IndexBootstrap>();

builder.Build().Run();
