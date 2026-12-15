using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Hosting;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Community.Contracts;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Search.Api.Consumers;
using PantryCooks.Search.Api.Hosting;
using PantryCooks.Search.Contracts;
using PantryCooks.Search.Domain;

// The Search service (RP.1.13, SR-01): full-text search over every published recipe — title, ingredients, tags and the
// source's byline — with typo tolerance and synonyms, in Meilisearch (PC-176). Its public route answers a search; its
// Worker writes the index. An index update never runs on a request thread.
//
// It publishes no event yet (SavedSearchMatched arrives with its first subscriber, PC-18). It writes two commands to
// its own `search-indexing` queue, from its outbox in the same transaction as its copy changed: Search.IndexRecipes and
// Search.SyncSynonyms, which its Worker handles.
//
// It consumes six: Recipes.RecipeVersionPublished, into its copy of the published recipes; Recipes.RecipeHidden,
// which takes a recipe that has left the public out of that copy and out of the index (RP.3.2); Recipes.RecipeViewsRanked,
// the week's most-viewed recipes as Recipes' own funnel counted them, which is the one signal the home page's trending
// row is ranked on (RP.1.17, PC-202); Catalog.IngredientChanged, whose words are the index's synonyms
// (courgette = zucchini, PC-180); Catalog.TaxonomyTermChanged, whose names are a recipe's tags; and
// Community.RecipeRatingChanged, the stars and the count every card draws (CM-03, RP.3.7).
//
// And it makes three synchronous reads of other services, each when it starts and never inside a request: Recipes'
// published recipes, only while its copy is empty (PC-179), and Catalog's ingredients and terms, as Recipes does.

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddSearchDomain();
builder.AddMeilisearchClient(SearchDomain.IndexConnectionName);
builder.AddServiceMessaging(messaging => messaging
    .Subscribe<RecipeVersionPublishedV1, RecipeVersionPublishedConsumer>()
    .Subscribe<RecipeHiddenV1, RecipeHiddenConsumer>()
    .Subscribe<RecipeViewsRankedV1, RecipeViewsRankedConsumer>()
    .Subscribe<IngredientChangedV1, IngredientChangedConsumer>()
    .Subscribe<TaxonomyTermChangedV1, TaxonomyTermChangedConsumer>()
    .Subscribe<RecipeRatingChangedV1, RecipeRatingChangedConsumer>());
builder.AddServiceApi(SearchService.Name);

// Its identity at the gateway's token endpoint, and the typed internal clients its backfills read through: service
// discovery, a service token for the callee's audience, and a ceiling on the whole call (.claude/rules/services.md).
builder.AddServiceIdentity(SearchService.Name);
builder.Services.AddInternalServiceClient<RecipesInternalClient>(RecipesService.Name, RecipesInternalClient.Resource);
builder.Services.AddInternalServiceClient<CatalogInternalClient>(CatalogService.Name, CatalogInternalClient.Resource);
builder.Services.AddHostedService<SearchBackfill>();

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseServiceApi();

app.Run();
