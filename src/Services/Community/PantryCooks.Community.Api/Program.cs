using PantryCooks.Ai.Contracts;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Community.Api.Consumers;
using PantryCooks.Community.Api.Hosting;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain;
using PantryCooks.Identity.Contracts;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Contracts;

// The Community service (RP.3.2, AD-02): the moderation queue, which is the first thing it owns. Nothing
// user-generated is public until a person has passed it here, and anything public can be taken down here
// (.claude/rules/community.md).
//
// Another service's things enter the queue by event, never by a route of Community's own: Recipes' RecipeSubmitted
// today, photographs and reports as their prompts arrive. Community's own reviews enter in the transaction that
// writes the review (RP.3.7), because the owner of a thing writes its own item and has nobody to tell. It publishes
// one event, Community.ModerationDecided, which the service that owns the thing acts on — only the owning service
// changes its own item's visibility, and for its own reviews that is this service itself.
//
// What it queues, it asks the AI service to read (AI-07, RP.3.4): Ai.RunAiTask on `ai-requests`, written to its own
// outbox in the item's transaction, and the score comes back as Ai.ModerationScored. The score orders and flags the
// queue and decides nothing — a person takes every moderation decision.
//
// It holds who submitted an item and who decided about it, which is everything it knows about anyone, so it answers
// Identity's AccountDeletionRequested with Community.AccountDataErased (PC-53).
//
// And it owns the ratings and reviews (CM-03, RP.3.7): one rating per account per recipe, editable, whose stars are
// in the recipe's average at once and whose words a moderator passes first. Its own reviews go into its own queue, in
// the same transaction as the review, because a service that owns a thing writes its own item; it publishes
// Community.RecipeRatingChanged, which Search draws every card's stars from. It keeps a copy of the published
// recipes, from Recipes' own events and filled once from Recipes' internal read, so a rating is only ever written for
// a recipe that is public. A pass reconciles every recipe's figures with its rows (RatingReconcileSweep).
//
// And it owns the "I made it" check-ins (CM-04, RP.3.8): one per account per recipe per day, whose count is in the
// recipe's figures at once and whose note and photographs a moderator passes before the gallery shows them. Those go
// into its own queue in the check-in's transaction too, and nothing is published: the count has no consumer, and the
// recipe page reads Community's own answer when it renders. It keeps a projection of Media's ready review
// photographs, so a gallery is drawn without calling Media and a cook shows their own pictures and nobody else's.
//
// Q&A, profiles, follows and collections arrive with their own prompts.

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddCommunityDomain();
builder.AddServiceMessaging(messaging => messaging
    .Subscribe<RecipeSubmittedV1, RecipeSubmittedConsumer>()
    .Subscribe<RecipeVersionPublishedV1, RecipePublishedConsumer>()
    .Subscribe<RecipeHiddenV1, RecipeHiddenFromReviewsConsumer>()
    .Subscribe<ModerationScoredV1, ModerationScoredConsumer>()
    .Subscribe<AiTaskFailedV1, AiTaskFailedConsumer>()
    .Subscribe<MediaReadyV1, MediaReadyConsumer>()
    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>());
builder.AddServiceApi(CommunityService.Name);

// Its identity at the gateway's token endpoint, and the typed internal client its fill reads Recipes through:
// service discovery, a service token for Recipes' audience, and a ceiling on the whole call
// (.claude/rules/services.md). One hop, when the service starts and never inside anybody's request.
builder.AddServiceIdentity(CommunityService.Name);
builder.Services.AddInternalServiceClient<RecipesInternalClient>(RecipesService.Name, RecipesInternalClient.Resource);
builder.Services.AddHostedService<CommunityBackfill>();
builder.Services.AddHostedService<RatingReconcileSweep>();

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

app.Run();
