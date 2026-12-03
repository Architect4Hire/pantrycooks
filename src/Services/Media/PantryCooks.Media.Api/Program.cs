using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Identity.Contracts;
using PantryCooks.Media.Api.Consumers;
using PantryCooks.Media.Contracts;
using PantryCooks.Media.Domain;

// The Media service (RP.1.1, NF-10): the photo pipeline. This host takes uploads, inspects and scans them, stores
// the originals and serves the renditions; the slow half — stripping and rendering — is PantryCooks.Media.Worker's,
// reached by a command on `media-requests`.
//
// It publishes one event, Media.AccountDataErased, its answer to Identity's AccountDeletionRequested (PC-53).
// MediaReady and MediaRejected arrive with their first subscriber, Recipes (RP.1.2): a topic is declared with a
// subscription (PC-18), and an event no one reads is dead code.

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddMediaDomain();
builder.AddServiceMessaging(messaging => messaging
    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>());
builder.AddServiceApi(MediaService.Name);

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

app.Run();
