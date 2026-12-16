using System.Text.Json;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Community.Contracts;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;
using static PantryCooks.Recipes.Tests.Support.TestIngredients;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// <c>Recipes.RecipeVersionPublished.v1</c> (RP.1.13, PC-178): written to the outbox, in the change's own transaction,
/// by every path that changes what a published recipe shows — and by none that leaves the public's view alone. Each
/// path has its test here, so one that forgets the event fails rather than leaving the search index stale.
/// </summary>
public class PublicationTests
{
    private const string EventType = "Recipes.RecipeVersionPublished.v1";

    private static CancellationToken None => CancellationToken.None;

    private static async Task<List<RecipeVersionPublishedV1>> EventsAsync(RecipesHost recipes, Guid recipeId) =>
        [.. (await recipes.Host.OutboxAsync())
            .Where(row => row.EventType == EventType)
            .Select(row => JsonSerializer.Deserialize<RecipeVersionPublishedV1>(row.Body, MessageEnvelope.JsonOptions)!)
            .Where(message => message.RecipeId == recipeId)
            .OrderBy(message => message.Revision)];

    [Fact]
    public async Task Publishing_writes_the_event_with_what_the_public_read_shows()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();
        var hero = await recipes.ReadyPictureAsync(altText: "Fritters on a board.");

        var draft = await recipes.WithLinesAsync("onion-fritters", "2 onions, diced", "a handful of something");
        Assert.Empty(await EventsAsync(recipes, draft.Id));

        var saved = await recipes.Editor(facade => facade.SaveAsync(
            draft.Id,
            new SaveRecipeViewModel(
                draft.Version,
                Title: "Onion Fritters",
                Summary: "Crisp at the edges.",
                HeroPictureAssetId: hero,
                Times: new RecipeTimesViewModel(PrepMinutes: 15, CookMinutes: 10),
                Difficulty: "easy"),
            None));
        Assert.True(saved.Succeeded, saved.Error?.Code);

        // A draft's save is no one's to index.
        Assert.Empty(await EventsAsync(recipes, draft.Id));

        var published = await recipes.Editor(facade => facade.PublishAsync(draft.Id, saved.Value!.Version, None));
        Assert.True(published.Succeeded, published.Error?.Code);

        var message = Assert.Single(await EventsAsync(recipes, draft.Id));
        Assert.Equal(1, message.Revision);
        Assert.Equal(("onion-fritters", "Onion Fritters", "Crisp at the edges."), (message.Slug, message.Title, message.Summary));
        Assert.Equal(RecipeSources.Editorial, message.Source);
        Assert.Equal((25, "easy", false), (message.TotalMinutes, message.Difficulty, message.Tested));
        Assert.Equal(["2 onions, diced", "a handful of something"], message.IngredientLines.Select(line => line.Text));

        // The trusted parse's ingredient, and nothing for a line the parser could not name: never a guess.
        Assert.NotNull(message.IngredientLines[0].IngredientId);
        Assert.Null(message.IngredientLines[1].IngredientId);

        Assert.Equal(hero, message.HeroPicture!.AssetId);
        Assert.Equal("Fritters on a board.", message.HeroPicture.AltText);
        Assert.NotEmpty(message.HeroPicture.Renditions);
        Assert.Equal(published.Value!.PublishedAt, message.PublishedAt);
    }

    [Fact]
    public async Task Every_change_to_a_published_recipe_writes_a_newer_revision()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();
        var published = await recipes.PublishedAsync("Weeknight Traybake", "weeknight-traybake");

        var saved = await recipes.Editor(facade => facade.SaveAsync(
            published.Id, new SaveRecipeViewModel(published.Version, Title: "Weeknight Chicken Traybake"), None));
        Assert.True(saved.Succeeded, saved.Error?.Code);

        var tested = await recipes.Editor(facade => facade.MarkTestedAsync(
            published.Id, new TestKitchenViewModel(saved.Value!.Version, true), None));
        Assert.True(tested.Succeeded, tested.Error?.Code);

        var events = await EventsAsync(recipes, published.Id);
        Assert.Equal([1L, 2L, 3L], events.Select(message => message.Revision));
        Assert.Equal("Weeknight Chicken Traybake", events[1].Title);
        Assert.True(events[2].Tested);
    }

    [Fact]
    public async Task A_confirmed_line_and_a_swept_parse_each_write_one()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();

        var draft = await recipes.WithLinesAsync("lemony", "2 cloves garlic", "1 Tbsp lemon juice");
        var published = (await recipes.Editor(facade => facade.PublishAsync(draft.Id, draft.Version, None))).Value!;
        var (garlic, lemon) = (published.IngredientGroups[0].Lines[0].Id, published.IngredientGroups[0].Lines[1].Id);

        var confirmed = await recipes.Editor(facade => facade.ConfirmLineAsync(
            published.Id, lemon, new ConfirmIngredientLineViewModel(published.Version, Item: "lemon juice"), None));
        Assert.True(confirmed.Succeeded, confirmed.Error?.Code);
        Assert.Equal(2, (await EventsAsync(recipes, published.Id)).Count);

        // The sweep moves no editor's version, and still tells the index the line now names an ingredient.
        await recipes.ForceLineAsync(garlic, line => (line.ParseStatus, line.IngredientId, line.ParserVersion) = (null, null, null));
        Assert.Equal(1, await recipes.SweepLinesAsync());

        var events = await EventsAsync(recipes, published.Id);
        Assert.Equal([1L, 2L, 3L], events.Select(message => message.Revision));
        Assert.NotNull(events[2].IngredientLines[0].IngredientId);
    }

    [Fact]
    public async Task A_picture_erased_with_its_account_takes_the_card_picture_off()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var owner = Guid.CreateVersion7();
        var hero = await recipes.ReadyPictureAsync(ownerAccountId: owner);
        var published = await recipes.PublishedAsync("Pictured", "pictured", heroPictureAssetId: hero);

        await recipes.EraseAsync(owner);

        var events = await EventsAsync(recipes, published.Id);
        Assert.Equal(2, events.Count);
        Assert.NotNull(events[0].HeroPicture);
        Assert.Null(events[1].HeroPicture);
    }

    [Fact]
    public async Task The_event_names_the_account_that_wrote_the_recipe_and_stops_naming_a_deleted_one()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var draft = await recipes.DraftAsync(cook, "Chana masala");

        var sent = await recipes.SubmissionsAs(cook, submissions => submissions.SubmitAsync(
            draft.Id, new SubmitRecipeViewModel(draft.Version), None));
        Assert.True(sent.Succeeded, sent.Error?.Code);

        // A consumer acts as the service, not as the cook whose session sent the recipe.
        recipes.Caller.Service(RecipesService.Name);
        Assert.Equal(
            DeliveryKind.Completed,
            (await recipes.DeliverModerationAsync(draft.Id, sent.Value!.Version, ModerationDecisions.Approved)).Kind);

        // Who wrote it, for a consumer that answers for that account's own content: Community's public profiles
        // (RP.3.9). An opaque id and no name — Recipes sends no byline.
        var published = Assert.Single(await EventsAsync(recipes, draft.Id));
        Assert.Equal(cook, published.AuthorAccountId);

        // The recipe keeps its row and loses its author (PC-137), and that writes **no** message: nothing the public
        // reads has changed, and the event exists to keep an index in step with the page. So a consumer holding the
        // author clears it in its own answer to the deletion rather than waiting to be told again — which is what
        // Community does, in the same pass that deletes the profile the recipes were listed on (RP.3.9).
        await recipes.EraseAsync(cook);

        var after = Assert.Single(await EventsAsync(recipes, draft.Id));
        Assert.Equal(cook, after.AuthorAccountId);
        Assert.Null((await recipes.RecipeRowAsync(draft.Id)).AuthorAccountId);
    }

    [Fact]
    public async Task A_refused_publication_writes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var draft = await recipes.WithLinesAsync("stale-publish", "1 onion");

        // A stale version: the write is refused inside its transaction, and nothing it would have staged survives.
        var refused = await recipes.Editor(facade => facade.PublishAsync(draft.Id, draft.Version - 1, None));
        Assert.False(refused.Succeeded);

        Assert.Empty(await EventsAsync(recipes, draft.Id));
    }

    [Fact]
    public async Task A_picture_that_arrives_again_with_new_words_writes_one_with_them()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var hero = await recipes.ReadyPictureAsync(altText: "A bowl of soup.");
        var published = await recipes.PublishedAsync("Soup", "soup", heroPictureAssetId: hero);

        var again = Support.TestPictures.Ready(hero, "A bowl of soup with bread.", Media.Contracts.MediaPurposes.RecipePhoto);
        Assert.True(await recipes.ApplyPictureAsync(again, recipes.Host.Clock.UtcNow.AddMinutes(1)));

        var events = await EventsAsync(recipes, published.Id);
        Assert.Equal(2, events.Count);
        Assert.Equal("A bowl of soup with bread.", events[1].HeroPicture!.AltText);
    }

    [Theory]
    [InlineData(RecipeSources.Imported)]
    [InlineData(RecipeSources.AiAdapted)]
    public async Task A_private_recipe_never_writes_one_whatever_its_state(string source)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var draft = await recipes.WithLinesAsync("private-copy", "1 onion");
        await recipes.ForceSourceAsync(draft.Id, source, RecipeStatuses.Published);

        // A sweep over its lines is the one path that reaches a private recipe's rows; it still says nothing.
        await recipes.ForceLineAsync(draft.IngredientGroups[0].Lines[0].Id, line => (line.ParseStatus, line.ParserVersion) = (null, null));
        await recipes.SweepLinesAsync();

        Assert.Empty(await EventsAsync(recipes, draft.Id));
        Assert.Empty((await recipes.Host.InScopeAsync(provider =>
            Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions
                .GetRequiredService<Domain.Facade.IRecipePublicationFacade>(provider)
                .PublishedForServicesAsync(null, None))).Recipes);
    }

    [Fact]
    public async Task The_internal_read_pages_every_published_recipe_with_its_revision()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var published = new List<Guid>();
        for (var index = 0; index < RecipesInternalRoutes.MaxPublishedPage + 3; index++)
        {
            published.Add((await recipes.PublishedAsync($"Recipe {index}", $"recipe-{index}")).Id);
        }

        var draft = await recipes.WithLinesAsync("draft-only", "1 onion");

        var read = new List<RecipeVersionPublishedV1>();
        Guid? after = null;
        do
        {
            var page = await recipes.Host.InScopeAsync(provider =>
                Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions
                    .GetRequiredService<Domain.Facade.IRecipePublicationFacade>(provider)
                    .PublishedForServicesAsync(after, None));
            read.AddRange(page.Recipes);
            after = page.NextAfter;
        }
        while (after is not null);

        Assert.Equal(published.Order(), read.Select(message => message.RecipeId).Order());
        Assert.DoesNotContain(read, message => message.RecipeId == draft.Id);
        Assert.All(read, message => Assert.Equal(1, message.Revision));
    }
}
