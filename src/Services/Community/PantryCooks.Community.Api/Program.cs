using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Community.Api.Consumers;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain;
using PantryCooks.Identity.Contracts;
using PantryCooks.Recipes.Contracts;

// The Community service (RP.3.2, AD-02): the moderation queue, which is the first thing it owns. Nothing
// user-generated is public until a person has passed it here, and anything public can be taken down here
// (.claude/rules/community.md).
//
// Things enter the queue by event, never by a route of Community's own: Recipes' RecipeSubmitted today, reviews,
// photographs and reports as their prompts arrive. It publishes one event, Community.ModerationDecided, which the
// service that owns the thing acts on — only the owning service changes its own item's visibility.
//
// It holds who submitted an item and who decided about it, which is everything it knows about anyone, so it answers
// Identity's AccountDeletionRequested with Community.AccountDataErased (PC-53).
//
// Ratings, reviews, made-its, Q&A, profiles, follows and collections arrive with their own prompts.

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddCommunityDomain();
builder.AddServiceMessaging(messaging => messaging
    .Subscribe<RecipeSubmittedV1, RecipeSubmittedConsumer>()
    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>());
builder.AddServiceApi(CommunityService.Name);

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

app.Run();
