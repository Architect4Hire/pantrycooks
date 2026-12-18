using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Editorial.Api.Consumers;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain;
using PantryCooks.Identity.Contracts;
using PantryCooks.Recipes.Contracts;

// The Editorial service (AD-01, RP.4.1): the CMS workflow, which is the first thing it owns. Everything the editorial
// desk publishes — an article, a curated menu, a hub's landing copy, a newsletter issue — is written, reviewed,
// scheduled and published the same way, so there is one state machine and one audit vocabulary for the desk rather
// than one per kind (.claude/rules/community.md, "Editorial").
//
// Draft → InReview → Approved → Scheduled → Published → Archived, and the four desk roles are separated on purpose: a
// writer cannot approve their own piece, an editor cannot publish one, and a publisher cannot write one. Every
// transition is a person's and is written to the append-only admin audit log in the transaction that makes it
// (RP.3.1, AD-09) — except the one nobody asks for, which is the Worker publishing a piece when its scheduled instant
// arrives, recorded as the service because there was nobody asking.
//
// It holds who wrote each piece and who took each recorded action, which is everything it knows about anyone, so it
// answers Identity's AccountDeletionRequested with Editorial.AccountDataErased (PC-53). A piece keeps its place in the
// workflow and loses its byline, as a recipe does when its author leaves (PC-137).
//
// It publishes no article yet: Editorial.ArticlePublished is RP.4.4's, with the body an article has and the public
// page that reads it, and a topic is declared with its first subscriber (PC-18).
//
// Since RP.4.2 it also owns the test kitchen's verdict on a recipe (ED-01): the mark, the date and the tester's notes,
// recorded and withdrawn by the TestKitchen role alone — the work RP.4.1 left the fourth desk role without — and
// published as Editorial.RecipeTested, which Recipes consumes to mark its own recipe. That retired the interim route
// Recipes carried for the mark (PC-138).

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddEditorialDomain();
builder.AddServiceMessaging(messaging => messaging
    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>());
builder.AddServiceApi(EditorialService.Name);

// Which recipe a slug names, for the test kitchen's desk (ED-01, RP.4.2): service discovery, a service token for
// Recipes' audience and the ceiling on the whole call. The AppHost declares the edge that lets the gateway mint it.
builder.Services.AddInternalServiceClient<RecipesInternalClient>(RecipesService.Name, RecipesInternalClient.Resource);

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

app.Run();
