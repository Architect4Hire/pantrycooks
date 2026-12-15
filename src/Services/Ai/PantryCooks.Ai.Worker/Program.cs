using PantryCooks.Ai.Contracts;
using PantryCooks.Ai.Domain;
using PantryCooks.Ai.Provider;
using PantryCooks.Ai.Worker.Consumers;
using PantryCooks.Ai.Worker.Hosting;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Community.Contracts;

// The AI service's working host (RP.3.3): it reads Ai.RunAiTask from `ai-requests` and runs it, and it releases the
// hold of any run whose lease has lapsed. A model call takes seconds and sometimes tens of them, so it never runs on
// a request thread (.claude/rules/services.md).
//
// No HTTP surface — the Api owns the AI service's one route — so it has health checks and telemetry from
// ServiceDefaults and nothing else. The same database, Service Bus and credential as its Api, because it is the same
// service asking (.claude/rules/aspire.md).

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();
builder.AddAiDomain(AiDomain.Capabilities);
builder.AddAiProvider();
builder.AddModerationScoring();

builder.AddServiceMessaging(messaging => messaging
    .Receive<RunAiTaskV1, RunAiTaskConsumer>());

// Its identity at the gateway's token endpoint: the same credential as its Api, since it is the same service. It is
// what the internal client below carries, and the AppHost declares the edge the gateway will mint it for.
builder.AddServiceIdentity(AiService.Name);

// Moderation pre-scoring's one hop: the queued item it was asked to read (AI-07, RP.3.4). The capabilities that read
// a recipe or a pantry arrive with their own prompts and their own clients.
builder.Services.AddInternalServiceClient<CommunityInternalClient>(
    CommunityService.Name, CommunityInternalClient.Resource);

builder.Services.AddHostedService<AiHoldExpirySweep>();

builder.Build().Run();
