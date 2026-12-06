using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Api.Consumers;
using PantryCooks.Recipes.Domain;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Gateways.Catalog;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;

namespace PantryCooks.Recipes.Tests.Support;

/// <summary>
/// Recipes' domain on in-memory SQLite (<see cref="ServiceTestHost{TContext}"/>). Everything between the controller
/// and the database is the code that runs in production: the slug rules, the validation, the transactions and the
/// projections of Media's pictures and Catalog's taxonomy. Catalog itself is the one stand-in: its internal read is
/// <see cref="Catalog"/>, behind the Gateway the backfill calls.
/// </summary>
public sealed class RecipesHost : IAsyncDisposable
{
    private RecipesHost(ServiceTestHost<RecipesDbContext> host, FakeCatalogTaxonomy catalog, TestCaller caller)
    {
        Host = host;
        Catalog = catalog;
        Caller = caller;
        caller.SignedIn(EditorAccountId);
    }

    public ServiceTestHost<RecipesDbContext> Host { get; }

    /// <summary>What Catalog's internal taxonomy read answers the backfill.</summary>
    public FakeCatalogTaxonomy Catalog { get; }

    /// <summary>
    /// Who is asking: <see cref="EditorAccountId"/>, signed in, unless a test says otherwise. A recipe's author is
    /// this account (PC-134).
    /// </summary>
    public TestCaller Caller { get; }

    /// <summary>The account the host's requests come from by default.</summary>
    public Guid EditorAccountId { get; } = Guid.CreateVersion7();

    public static async Task<RecipesHost> CreateAsync()
    {
        var catalog = new FakeCatalogTaxonomy();
        var caller = new TestCaller();

        return new(
            await ServiceTestHost<RecipesDbContext>.CreateAsync(
                RecipesDomain.ServiceName,
                services =>
                {
                    RecipesDomain.AddRecipes(services);
                    services.Replace(ServiceDescriptor.Singleton<ICatalogTaxonomyGateway>(catalog));
                    services.Replace(ServiceDescriptor.Singleton<BuildingBlocks.Auth.ICurrentCaller>(caller));

                    // The Api's own consumers, so a delivery runs the code that runs in production — the inbox, the
                    // transaction and the handler — rather than a stand-in.
                    services.AddScoped<MediaReadyConsumer>();
                    services.AddScoped<TaxonomyTermChangedConsumer>();
                },
                messaging => messaging
                    .Subscribe<MediaReadyV1, MediaReadyConsumer>()
                    .Subscribe<TaxonomyTermChangedV1, TaxonomyTermChangedConsumer>()),
            catalog,
            caller);
    }

    /// <summary>Delivers one <c>Catalog.TaxonomyTermChanged.v1</c> through the consumer host, as the broker would.</summary>
    public Task<DeliveryResult> DeliverTermAsync(
        TaxonomyTermChangedV1 term, Action<BuildingBlocks.Testing.Envelope>? envelope = null) =>
        Host.DeliverAsync(term, envelope);

    /// <summary>Applies one term as the consumer's facade call does. Whether the projection changed.</summary>
    public async Task<bool> ApplyTermAsync(TaxonomyTermChangedV1 term) =>
        (await Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeTaxonomyFacade>()
            .ApplyTermAsync(term, CancellationToken.None))).Outcome == TermApplication.Applied;

    /// <summary>Runs the startup backfill once, against <see cref="Catalog"/>.</summary>
    public Task<int> BackfillAsync() =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeTaxonomyFacade>()
            .BackfillAsync(CancellationToken.None));

    /// <summary>Projects <see cref="TestTerms.Starter"/>, so a recipe has terms to be given.</summary>
    public async Task StarterTermsAsync()
    {
        foreach (var term in TestTerms.Starter)
        {
            Assert.True(await ApplyTermAsync(term));
        }
    }

    /// <summary>The projected terms as their rows hold them, by facet and key.</summary>
    public Task<List<(Guid Id, string Facet, string Key, string State, int Version, string? Name)>> TermRowsAsync() =>
        Host.QueryAsync(async context => (await context.TaxonomyTerms.AsNoTracking()
            .Include(term => term.Names)
            .OrderBy(term => term.Facet).ThenBy(term => term.Key)
            .ToListAsync().ConfigureAwait(false))
            .Select(term => (term.Id, term.Facet, term.Key, term.State, term.Version,
                term.Names.Where(name => name.Locale == TaxonomyLocales.Default).Select(name => name.Name).FirstOrDefault()))
            .ToList());

    /// <summary>One recipe's term rows, by position.</summary>
    public Task<List<(Guid TermId, int Position)>> RecipeTermRowsAsync(Guid recipeId) =>
        Host.QueryAsync(async context => (await context.RecipeTaxonomyTerms.AsNoTracking()
            .Where(link => link.RecipeId == recipeId)
            .OrderBy(link => link.Position).ThenBy(link => link.TermId)
            .ToListAsync().ConfigureAwait(false))
            .Select(link => (link.TermId, link.Position)).ToList());

    /// <summary>
    /// The recipe's terms as an editor's screen sends them back: every key it was answered with, retired ones too,
    /// so a save that means to change something else keeps them (PC-131).
    /// </summary>
    public static RecipeTaxonomyViewModel TaxonomyOf(AdminRecipeServiceModel recipe)
    {
        static IReadOnlyList<string?> Keys(IReadOnlyList<AdminRecipeTermServiceModel> terms) => [.. terms.Select(term => term.Key)];

        var taxonomy = recipe.Taxonomy;
        return new RecipeTaxonomyViewModel(
            Keys(taxonomy.Cuisines),
            Keys(taxonomy.Courses),
            Keys(taxonomy.MealTypes),
            Keys(taxonomy.Occasions),
            Keys(taxonomy.Seasons),
            Keys(taxonomy.MainIngredients),
            Keys(taxonomy.Techniques),
            Keys(taxonomy.Equipment));
    }

    /// <summary>
    /// Delivers one <c>Media.MediaReady.v1</c> as the broker would, through the consumer host: the inbox, the
    /// transaction and the Api's own handler.
    /// </summary>
    public Task<DeliveryResult> DeliverPictureAsync(
        MediaReadyV1 picture, Action<BuildingBlocks.Testing.Envelope>? envelope = null, int deliveryCount = 1) =>
        Host.DeliverAsync(picture, envelope, deliveryCount);

    public Task<T> Public<T>(Func<IRecipeFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IRecipeFacade>()));

    public Task<T> Editor<T>(Func<IRecipeAdminFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IRecipeAdminFacade>()));

    /// <summary>Applies one <c>Media.MediaReady.v1</c> as the consumer's facade call does.</summary>
    public Task<bool> ApplyPictureAsync(MediaReadyV1 picture, DateTimeOffset? occurredAt = null) =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IRecipePictureFacade>()
            .ApplyReadyPictureAsync(picture, occurredAt ?? Host.Clock.UtcNow, CancellationToken.None));

    /// <summary>A ready recipe photograph in the projection, as Media would have published it.</summary>
    public async Task<Guid> ReadyPictureAsync(
        string? altText = "A bowl of soup on a wooden table.",
        string purpose = MediaPurposes.RecipePhoto,
        Guid? assetId = null,
        Guid? ownerAccountId = null)
    {
        var picture = TestPictures.Ready(
            assetId ?? Guid.CreateVersion7(), altText, purpose, ownerAccountId: ownerAccountId);

        Assert.True(await ApplyPictureAsync(picture));
        return picture.AssetId;
    }

    /// <summary>Erases as Recipes' handler for Identity's event does, with whatever the message said.</summary>
    public Task<int> EraseAsync(Guid accountId) => EraseAsync(accountId.ToString());

    public Task<int> EraseAsync(string accountId) =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeErasureFacade>()
            .EraseAccountAsync(accountId, CancellationToken.None));

    /// <summary>How many pictures the projection holds in all.</summary>
    public Task<int> PictureCountAsync() => Host.QueryAsync(context => context.RecipePictures.CountAsync());

    /// <summary>
    /// Projects a picture straight through the repository, past the tombstone check, as a delivery that passed that
    /// check a moment before the erasure began would have written it.
    /// </summary>
    public Task ProjectBehindTheTombstoneAsync(Guid ownerAccountId) => Host.InScopeAsync(provider =>
        provider.GetRequiredService<Domain.Data.IRecipeRepository>().ProjectPictureAsync(
            new Domain.Managers.Pictures.PictureUpdate(
                TestPictures.Ready(Guid.CreateVersion7(), ownerAccountId: ownerAccountId),
                ownerAccountId,
                Host.Clock.UtcNow),
            CancellationToken.None));

    /// <summary>How many erasure tombstones Recipes holds.</summary>
    public Task<int> TombstoneCountAsync() => Host.QueryAsync(context => context.RecipeAccountErasures.CountAsync());

    /// <summary>How many gallery rows Recipes holds in all.</summary>
    public Task<int> GalleryCountAsync() => Host.QueryAsync(context => context.RecipeGalleryItems.CountAsync());

    /// <summary>
    /// One recipe's ingredient groups as the rows hold them, in position order, with the positions themselves — so
    /// a test can see that the order is the editor's and that the positions are contiguous from 1 (RC-03).
    /// </summary>
    public Task<List<(Guid Id, string? Name, int Position)>> IngredientGroupRowsAsync(Guid recipeId) =>
        GroupRowsAsync<Domain.Managers.Recipes.RecipeIngredientGroup>(recipeId);

    /// <summary>The same for its step groups.</summary>
    public Task<List<(Guid Id, string? Name, int Position)>> StepGroupRowsAsync(Guid recipeId) =>
        GroupRowsAsync<Domain.Managers.Recipes.RecipeStepGroup>(recipeId);

    /// <summary>
    /// One recipe's ingredient lines as the rows hold them, in group then line order, with their positions.
    /// </summary>
    public Task<List<(Guid Id, Guid GroupId, string Text, int Position)>> LineRowsAsync(Guid recipeId) =>
        Host.QueryAsync(async context => (await context.RecipeIngredientLines.AsNoTracking()
            .Where(line => line.RecipeId == recipeId)
            .OrderBy(line => line.Position)
            .ToListAsync().ConfigureAwait(false))
            .Select(line => (line.Id, line.IngredientGroupId, line.Text, line.Position)).ToList());

    /// <summary>One recipe's steps as the rows hold them, in position order within each group.</summary>
    public Task<List<(Guid Id, Guid GroupId, string Text, int Position, Guid? PictureAssetId, int? TimerSeconds)>>
        StepRowsAsync(Guid recipeId) =>
        Host.QueryAsync(async context => (await context.RecipeSteps.AsNoTracking()
            .Where(step => step.RecipeId == recipeId)
            .OrderBy(step => step.Position)
            .ToListAsync().ConfigureAwait(false))
            .Select(step => (step.Id, step.StepGroupId, step.Text, step.Position, step.PictureAssetId, step.TimerSeconds))
            .ToList());

    /// <summary>Every step-to-line reference Recipes holds, whatever recipe it belongs to.</summary>
    public Task<List<(Guid StepId, Guid LineId, int Position)>> ReferenceRowsAsync() =>
        Host.QueryAsync(async context => (await context.RecipeStepIngredientLines.AsNoTracking()
            .OrderBy(reference => reference.Position)
            .ToListAsync().ConfigureAwait(false))
            .Select(reference => (reference.StepId, reference.IngredientLineId, reference.Position)).ToList());

    /// <summary>How many ingredient lines Recipes holds in all.</summary>
    public Task<int> LineCountAsync() => Host.QueryAsync(context => context.RecipeIngredientLines.CountAsync());

    /// <summary>How many steps Recipes holds in all.</summary>
    public Task<int> StepCountAsync() => Host.QueryAsync(context => context.RecipeSteps.CountAsync());

    /// <summary>How many group rows of one kind Recipes holds in all, whatever recipe they belong to.</summary>
    public Task<int> GroupCountAsync<TGroup>()
        where TGroup : Domain.Managers.Recipes.RecipeGroup =>
        Host.QueryAsync(context => context.Set<TGroup>().CountAsync());

    private Task<List<(Guid Id, string? Name, int Position)>> GroupRowsAsync<TGroup>(Guid recipeId)
        where TGroup : Domain.Managers.Recipes.RecipeGroup =>
        Host.QueryAsync(async context => (await context.Set<TGroup>().AsNoTracking()
            .Where(group => group.RecipeId == recipeId)
            .OrderBy(group => group.Position)
            .ToListAsync().ConfigureAwait(false))
            .Select(group => (group.Id, group.Name, group.Position)).ToList());

    /// <summary>Recipes' answer to Identity, as the outbox dispatcher sent it.</summary>
    public async Task<Contracts.AccountDataErasedV1> PublishedErasureAnswerAsync(string accountId)
    {
        await Host.DispatchAsync();

        var answers = Host.Published
            .Where(message => message.EventType == "Recipes.AccountDataErased.v1")
            .Select(message => System.Text.Json.JsonSerializer.Deserialize<Contracts.AccountDataErasedV1>(
                message.Body, BuildingBlocks.Messages.MessageEnvelope.JsonOptions)!)
            .ToList();

        return Assert.Single(answers, answer => answer.AccountId == accountId);
    }

    /// <summary>A published recipe with the title, pictures and group names given, through the real editors' facade.</summary>
    public async Task<AdminRecipeServiceModel> PublishedAsync(
        string title,
        string? slug = null,
        Guid? heroPictureAssetId = null,
        IReadOnlyList<Guid>? gallery = null,
        IReadOnlyList<string?>? ingredientGroups = null,
        IReadOnlyList<string?>? stepGroups = null)
    {
        var created = await Editor(recipes => recipes.CreateAsync(
            new CreateRecipeViewModel(
                title,
                slug,
                "A good supper.",
                heroPictureAssetId,
                gallery,
                ingredientGroups is null
                    ? null
                    : [.. ingredientGroups.Select(name => new RecipeIngredientGroupViewModel(Name: name))],
                stepGroups is null
                    ? null
                    : [.. stepGroups.Select(name => new RecipeStepGroupViewModel(Name: name))]),
            CancellationToken.None));
        Assert.True(created.Succeeded, created.Error?.Code);

        var published = await Editor(recipes => recipes.PublishAsync(
            created.Value!.Id, created.Value.Version, CancellationToken.None));
        Assert.True(published.Succeeded, published.Error?.Code);

        return published.Value!;
    }

    /// <summary>Renames the recipe, which retires its current slug. The saved recipe.</summary>
    /// <remarks>
    /// It says nothing about grouping, which is what an editors' screen renaming a recipe sends and which now
    /// leaves the groups, lines and steps exactly as they are (PC-116). Under RP.1.3's rule it cleared them, which
    /// is what this very helper got wrong, and is why the rule changed before anything was put inside a group.
    /// </remarks>
    public async Task<OperationResult<AdminRecipeServiceModel>> RenameAsync(
        AdminRecipeServiceModel recipe, string slug) =>
        await Editor(recipes => recipes.SaveAsync(
            recipe.Id,
            new SaveRecipeViewModel(
                recipe.Version,
                recipe.Title,
                slug,
                recipe.Summary,
                recipe.HeroPicture?.AssetId,
                [.. recipe.Gallery.Select(picture => picture.AssetId)],
                Times: TimesOf(recipe),
                Yield: YieldOf(recipe),
                Difficulty: recipe.Difficulty,
                Taxonomy: TaxonomyOf(recipe)),
            CancellationToken.None));

    /// <summary>
    /// The recipe's times as an editor's screen sends them back: the parts it was answered with and never the
    /// total, which the server works out and refuses to be told (PC-123).
    /// </summary>
    public static RecipeTimesViewModel? TimesOf(AdminRecipeServiceModel recipe) => recipe.Times is { } times
        ? new RecipeTimesViewModel(times.PrepMinutes, times.CookMinutes, times.RestMinutes)
        : null;

    /// <summary>The recipe's yield as an editor's screen sends it back.</summary>
    public static RecipeYieldViewModel? YieldOf(AdminRecipeServiceModel recipe) => recipe.Yield is { } yield
        ? new RecipeYieldViewModel(yield.Text, yield.Servings)
        : null;

    /// <summary>The times, yield and difficulty exactly as the row holds them.</summary>
    public Task<(int? Prep, int? Cook, int? RestTime, string? YieldText, int? Servings, string? Difficulty)> FactsRowAsync(
        Guid recipeId) =>
        Host.QueryAsync(async context => await context.Recipes.AsNoTracking()
            .Where(row => row.Id == recipeId)
            .Select(row => ValueTuple.Create(
                row.PrepMinutes, row.CookMinutes, row.RestMinutes, row.YieldText, row.Servings, row.Difficulty))
            .SingleAsync());

    /// <summary>
    /// Saves the recipe with the groups given, keeping everything else it has. What an editor's screen sends when
    /// the only thing they changed was the grouping; a null list leaves that kind of group alone (PC-116).
    /// </summary>
    public Task<OperationResult<AdminRecipeServiceModel>> SaveGroupsAsync(
        AdminRecipeServiceModel recipe,
        IReadOnlyList<RecipeIngredientGroupViewModel?>? ingredientGroups = null,
        IReadOnlyList<RecipeStepGroupViewModel?>? stepGroups = null,
        int? version = null) =>
        Editor(recipes => recipes.SaveAsync(
            recipe.Id,
            new SaveRecipeViewModel(
                version ?? recipe.Version,
                recipe.Title,
                null,
                recipe.Summary,
                recipe.HeroPicture?.AssetId,
                [.. recipe.Gallery.Select(picture => picture.AssetId)],
                ingredientGroups,
                stepGroups,
                TimesOf(recipe),
                YieldOf(recipe),
                recipe.Difficulty,
                TaxonomyOf(recipe)),
            CancellationToken.None));

    /// <summary>
    /// Puts a recipe into a state no code reaches yet, so a test can stand where the prompt that does will put it.
    /// </summary>
    /// <remarks>
    /// <c>hidden</c> is Community's <c>ModerationDecided</c> (CM-07) and <c>retired</c> is an editor's command;
    /// neither exists. Written straight to the row, because the point of the test is that the publish gate holds
    /// when they do.
    /// </remarks>
    public Task ForceStatusAsync(Guid recipeId, string status) => Host.InScopeAsync(async provider =>
    {
        var context = provider.GetRequiredService<RecipesDbContext>();
        var recipe = await context.Recipes.SingleAsync(row => row.Id == recipeId).ConfigureAwait(false);
        recipe.Status = status;
        await context.SaveChangesAsync().ConfigureAwait(false);
    });

    /// <summary>
    /// Gives a recipe a source no route writes yet — a community submission, a URL import, an AI variant — so a test
    /// can stand where the prompt that writes one will put it.
    /// </summary>
    public Task ForceSourceAsync(Guid recipeId, string source, string? status = null) => Host.InScopeAsync(async provider =>
    {
        var context = provider.GetRequiredService<RecipesDbContext>();
        var recipe = await context.Recipes.SingleAsync(row => row.Id == recipeId).ConfigureAwait(false);
        recipe.Source = source;
        recipe.Status = status ?? recipe.Status;
        await context.SaveChangesAsync().ConfigureAwait(false);
    });

    /// <summary>The author, source and test-kitchen date exactly as the row holds them.</summary>
    public Task<(Guid? Author, string Source, DateTimeOffset? TestedAt, int Version)> ProvenanceRowAsync(Guid recipeId) =>
        Host.QueryAsync(async context => await context.Recipes.AsNoTracking()
            .Where(row => row.Id == recipeId)
            .Select(row => ValueTuple.Create(row.AuthorAccountId, row.Source, row.TestedAt, row.Version))
            .SingleAsync());

    /// <summary>How many recipes the service holds.</summary>
    public Task<int> RecipeCountAsync() => Host.QueryAsync(context => context.Recipes.CountAsync());

    /// <summary>Every slug row of one recipe, current first.</summary>
    public Task<List<(string Slug, bool IsCurrent)>> SlugsOfAsync(Guid recipeId) =>
        Host.QueryAsync(async context => (await context.RecipeSlugs.AsNoTracking()
            .Where(row => row.RecipeId == recipeId)
            .OrderByDescending(row => row.IsCurrent).ThenBy(row => row.Slug)
            .ToListAsync().ConfigureAwait(false))
            .Select(row => (row.Slug, row.IsCurrent)).ToList());

    /// <summary>How many renditions the projection holds for one picture.</summary>
    public Task<int> RenditionCountAsync(Guid assetId) =>
        Host.QueryAsync(context => context.RecipePictureRenditions.CountAsync(row => row.AssetId == assetId));

    public ValueTask DisposeAsync() => Host.DisposeAsync();
}
