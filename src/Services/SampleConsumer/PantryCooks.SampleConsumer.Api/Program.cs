using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.SampleConsumer.Api.Handlers;
using PantryCooks.SampleConsumer.Contracts;
using PantryCooks.SampleConsumer.Domain;
using PantryCooks.SamplePublisher.Contracts;

// THROWAWAY (RP.0.3): the sample consumer, deleted by the first real service (RP.0.5).

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddSampleConsumerDomain();

// Its own subscription, samplepublisher-events/sampleconsumer, filtered to this one type in the AppHost.
builder.AddServiceMessaging(messaging => messaging.Subscribe<PingedV1, PingedHandler>());

// Its identity at the gateway's token endpoint, and the one service it reads synchronously.
builder.AddServiceIdentity(SampleConsumerService.Name);
builder.Services.AddInternalServiceClient<SamplePublisherInternalClient>(
    SamplePublisherService.Name, SamplePublisherService.ResourceName);

builder.AddServiceApi(SampleConsumerService.Name);

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

app.Run();
