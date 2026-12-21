using PantryCooks.Ai.Contracts;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Community.Contracts;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Identity.Contracts;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Api.Consumers;
using PantryCooks.Recipes.Api.Hosting;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain;

// The Recipes service (RP.1.2, RC-01): the recipe aggregate root — a title, a stable slug with every slug it has
// ever had, a summary, the Media pictures it shows, and the managed taxonomy terms it is described by (RP.1.6). Its
// public read is a recipe page's one required call; the editors' routes are behind the Editor platform role until
// the community submission prompt (CM-01).
//
// It publishes two events: Recipes.AccountDataErased, its answer to Identity's AccountDeletionRequested (PC-53,
// PC-101), and Recipes.RecipeVersionPublished, what a published recipe now shows the public, which Search indexes
// (RP.1.13, PC-178), and Recipes.RecipeHidden, which says a recipe has left the public so Search drops its document
// (RP.3.2). Recipes.RecipeSubmitted is declared with the queue that consumes it and has no producer until the
// submission form (CM-01, PC-255). Its internal read of every published recipe is what Search fills an empty index
// from (PC-179).
//
// RP.3.6 adds the submission assist (AI-04): a member asks for one of their own drafts to be read over, Recipes
// writes Ai.RunAiTask to its outbox for each kind worth asking about, and the answers arrive as
// Ai.RecipeTagsProposed, Ai.RecipeLineParsesProposed and Ai.RecipeNutritionEstimated. Each is stored beside the
// recipe as a proposal and nothing is on the recipe until its author accepts it. Its own internal read answers one
// member's draft to the AI service, with the candidates Recipes' own matcher found for every unread line.
//
// RP.4.2 moves the test kitchen's mark where it belongs (ED-01): a verdict is recorded on the editorial desk, by the
// TestKitchen role, and arrives here as Editorial.RecipeTested — the mark, the date and the kitchen's notes, which
// the recipe page shows. No route of this service sets the mark any more; RP.1.7's interim one is retired (PC-138).
// Its internal read answers which recipe a slug names, for the desk that is about to record a verdict about it.
//
// It consumes ten: Media.MediaReady, into the projection a recipe page draws its photographs from;
// Catalog.TaxonomyTermChanged, into the projection a recipe's terms are checked against and drawn from;
// Catalog.IngredientChanged, into the projection its ingredient line parser matches against (RP.1.8);
// Community.ModerationDecided, which publishes a submitted recipe, hides it or sends it back (RP.3.2);
// Editorial.RecipeTested, which marks a recipe tested or takes the mark off (RP.4.2); and
// Identity's deletion, which erases the pictures' projection.
//
// And it makes two synchronous reads of another service: Catalog's list of every taxonomy term (PC-130) and of every
// canonical ingredient (PC-141), once each when it starts, to backfill those projections. Never inside a request.

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddRecipesDomain();
builder.AddServiceMessaging(messaging => messaging
    .Subscribe<MediaReadyV1, MediaReadyConsumer>()
    .Subscribe<TaxonomyTermChangedV1, TaxonomyTermChangedConsumer>()
    .Subscribe<IngredientChangedV1, IngredientChangedConsumer>()
    .Subscribe<ModerationDecidedV1, ModerationDecidedConsumer>()
    .Subscribe<RecipeTestedV1, RecipeTestedConsumer>()
    .Subscribe<AccountDeletionRequestedV1, AccountDeletionRequestedConsumer>()
    .Subscribe<RecipeTagsProposedV1, RecipeTagsProposedConsumer>()
    .Subscribe<RecipeLineParsesProposedV1, RecipeLineParsesProposedConsumer>()
    .Subscribe<RecipeNutritionEstimatedV1, RecipeNutritionEstimatedConsumer>()
    .Subscribe<AiTaskFailedV1, RecipeAssistFailedConsumer>());
builder.AddServiceApi(RecipesService.Name);

// Its identity at the gateway's token endpoint, and Catalog's typed internal client: service discovery, a service
// token for Catalog's audience, and a ceiling on the whole call (.claude/rules/services.md, "Communication").
builder.AddServiceIdentity(RecipesService.Name);
builder.Services.AddInternalServiceClient<CatalogInternalClient>(CatalogService.Name, CatalogInternalClient.Resource);
builder.Services.AddHostedService<TaxonomyBackfill>();
builder.Services.AddHostedService<IngredientBackfill>();
builder.Services.AddHostedService<LineParseSweep>();
builder.Services.AddHostedService<TagRefreshSweep>();
builder.Services.AddHostedService<TaxonomyMergeSweep>();
builder.Services.AddHostedService<RecipeViewRankingSweep>();

// A developer's own machine, with an empty library, fills itself with a handful of recipes so the home feed's loop
// can be watched end to end (RP.1.17). Off unless the Development appsettings turns it on.
builder.Services.AddHostedService<SampleRecipeSeeder>();

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

app.Run();
