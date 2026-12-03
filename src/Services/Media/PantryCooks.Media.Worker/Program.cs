using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Media.Contracts;
using PantryCooks.Media.Domain;
using PantryCooks.Media.Worker.Consumers;

// Media's rendering host (RP.1.1): it reads Media.ProcessAsset.v1 from `media-requests`, strips the original's
// metadata and writes the responsive renditions. No HTTP surface — the Api owns Media's routes — so it has health
// checks and telemetry from ServiceDefaults and nothing else.

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();
builder.AddMediaDomain();
builder.AddServiceMessaging(messaging => messaging.Receive<ProcessAssetV1, ProcessAssetConsumer>());

builder.Build().Run();
