using PantryCooks.Ai.Api.Consumers;
using PantryCooks.Ai.Contracts;
using PantryCooks.Ai.Domain;
using PantryCooks.Ai.Provider;
using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Identity.Contracts;

// The AI service (RP.3.3, AI-09): the gateway every model call goes through, the versioned prompt templates and the
// envelope that fences untrusted text, the per-account allowance every call is held against, and the guardrails every
// capability uses (.claude/rules/ai.md).
//
// Its Api answers one route — an account's own allowance — and consumes Identity's AccountDeletionRequested. The work
// itself arrives as a command on `ai-requests` and is run by the Worker, so nothing can ask for AI in another
// account's name through an HTTP body.
//
// No capability yet: the kitchen assistant, adaptation, review summaries, moderation pre-scoring, receipt extraction
// and plan generation each arrive with their own prompt, registering a descriptor, a handler, a prompt template and a
// per-call estimate on the foundation this builds.

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddAiDomain();

// The model clients, from whichever deployment the AppHost supplied; the unconfigured ones in development where it
// supplied none. The only reference to the provider assembly, which is the only assembly naming a model SDK.
builder.AddAiProvider();

builder.AddServiceMessaging(messaging => messaging
    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>());
builder.AddServiceApi(AiService.Name);

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

app.Run();
