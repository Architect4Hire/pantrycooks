using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.SamplePublisher.Contracts;
using PantryCooks.SamplePublisher.Domain;

// THROWAWAY (RP.0.3): the sample publisher, deleted by the first real service (RP.0.5).

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddSamplePublisherDomain();
builder.AddServiceMessaging();
builder.AddServiceApi(SamplePublisherService.Name);

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

app.Run();
