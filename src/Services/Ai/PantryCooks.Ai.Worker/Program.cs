using PantryCooks.Ai.Contracts;
using PantryCooks.Ai.Domain;
using PantryCooks.Ai.Provider;
using PantryCooks.Ai.Worker.Consumers;
using PantryCooks.Ai.Worker.Hosting;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Messaging;

// The AI service's working host (RP.3.3): it reads Ai.RunAiTask from `ai-requests` and runs it, and it releases the
// hold of any run whose lease has lapsed. A model call takes seconds and sometimes tens of them, so it never runs on
// a request thread (.claude/rules/services.md).
//
// No HTTP surface — the Api owns the AI service's one route — so it has health checks and telemetry from
// ServiceDefaults and nothing else. The same database, Service Bus and credential as its Api, because it is the same
// service asking (.claude/rules/aspire.md).

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();
builder.AddAiDomain();
builder.AddAiProvider();

builder.AddServiceMessaging(messaging => messaging
    .Receive<RunAiTaskV1, RunAiTaskConsumer>());

// Its identity at the gateway's token endpoint: the same credential as its Api, since it is the same service. It
// makes no internal call of its own yet — the capabilities that read a recipe or a pantry arrive with their prompts —
// so no typed internal client is registered here.
builder.AddServiceIdentity(AiService.Name);

builder.Services.AddHostedService<AiHoldExpirySweep>();

builder.Build().Run();
