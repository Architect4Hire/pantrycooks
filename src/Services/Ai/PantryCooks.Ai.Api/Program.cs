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
// Moderation pre-scoring is its first capability (AI-07, RP.3.4): Community asks for it on `ai-requests`, the Worker
// reads the queued item, a model scores its title for spam and toxicity, and Ai.ModerationScored goes back. It orders
// and flags a moderator's queue and decides nothing.
//
// Submission assist is the next three (AI-04, RP.3.6): a member asks, from the guided form, for their draft to be
// read over, and Recipes gets back proposed tags, proposed readings of the ingredient lines its own parser was unsure
// of, and a per-line nutrition estimate. Each is a proposal the author accepts or does not, and each is metered
// against that author's own allowance. The kitchen assistant, adaptation, review summaries, receipt extraction and
// plan generation each arrive with their own prompt, on the same foundation.

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddAiDomain(AiDomain.Capabilities);

// The model clients, from whichever deployment the AppHost supplied; the unconfigured ones in development where it
// supplied none. The only reference to the provider assembly, which is the only assembly naming a model SDK.
builder.AddAiProvider();

// The same capabilities as the Worker, handler and all. The Api runs no task — work arrives on `ai-requests` — but
// AiCapabilityCheck refuses a host whose catalogue names a kind nothing is registered to do (PC-289), and a host
// that declared the kinds without the handlers would be exactly that: two hosts disagreeing about what this
// deployment offers, with only one of them right.
builder.AddModerationScoring();
builder.AddRecipeAssist();

builder.AddServiceMessaging(messaging => messaging
    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>());
builder.AddServiceApi(AiService.Name);

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

app.Run();
