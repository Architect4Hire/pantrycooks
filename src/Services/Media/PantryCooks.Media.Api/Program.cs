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
// It publishes two events: Media.AccountDataErased, its answer to Identity's AccountDeletionRequested (PC-53), and
// Media.MediaReady, which the worker writes with a version's renditions and Recipes reads into its own projection
// (RP.1.2). MediaRejected still has no subscriber, so it is still not published: an event no one reads is dead
// code, and the uploader's own page learns of a refusal by reading the asset.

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
