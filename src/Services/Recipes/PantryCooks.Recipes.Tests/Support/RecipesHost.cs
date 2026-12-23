using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Community.Contracts;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Api.Consumers;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Gateways.Catalog;
using PantryCooks.Recipes.Domain.Managers.Ingredients;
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
    private RecipesHost(
        ServiceTestHost<RecipesDbContext> host, FakeCatalogTaxonomy catalog, FakeCatalogIngredients ingredients, TestCaller caller)
    {
        Host = host;
        Catalog = catalog;
        CatalogIngredients = ingredients;
        Caller = caller;
        // The editors' routes are the Editor, TestKitchen and Moderator roles' (RP.1.2, RP.1.7, RP.1.9), and the
        // admin audit log records which of them acted, so the default session holds all three.
        caller.SignedIn(EditorAccountId, PlatformRoleNames.Editor, PlatformRoleNames.TestKitchen, PlatformRoleNames.Moderator);
    }

    /// <summary>What Catalog's internal ingredient read answers the backfill (RP.1.8).</summary>
    public FakeCatalogIngredients CatalogIngredients { get; }

    public ServiceTestHost<RecipesDbContext> Host { get; }

    /// <summary>What Catalog's internal taxonomy read answers the backfill.</summary>
    public FakeCatalogTaxonomy Catalog { get; }

    /// <summary>
    /// Who is asking: <see cref="EditorAccountId"/>, signed in as staff, unless a test says otherwise. A recipe's
    /// author is this account (PC-134), and the admin audit log's actor (RP.3.1).
    /// </summary>
    public TestCaller Caller { get; }

    /// <summary>The account the host's requests come from by default.</summary>
    public Guid EditorAccountId { get; } = Guid.CreateVersion7();

    /// <param name="configure">Replaces a service after the shipped ones are registered, as a test needs.</param>
    public static async Task<RecipesHost> CreateAsync(Action<IServiceCollection>? configure = null)
    {
        var catalog = new FakeCatalogTaxonomy();
        var ingredients = new FakeCatalogIngredients();
        var caller = new TestCaller();

        return new(
            await ServiceTestHost<RecipesDbContext>.CreateAsync(
                RecipesDomain.ServiceName,
                services =>
                {
                    RecipesDomain.AddRecipes(services);
                    services.Replace(ServiceDescriptor.Singleton<ICatalogTaxonomyGateway>(catalog));
                    services.Replace(ServiceDescriptor.Singleton<ICatalogIngredientGateway>(ingredients));
                    services.Replace(ServiceDescriptor.Singleton<BuildingBlocks.Auth.ICurrentCaller>(caller));

                    // The Api's own consumers, so a delivery runs the code that runs in production — the inbox, the
                    // transaction and the handler — rather than a stand-in.
                    services.AddScoped<MediaReadyConsumer>();
                    services.AddScoped<TaxonomyTermChangedConsumer>();
                    services.AddScoped<IngredientChangedConsumer>();
                    services.AddScoped<ModerationDecidedConsumer>();
                    services.AddScoped<RecipeTestedConsumer>();
                    services.AddScoped<RecipeTagsProposedConsumer>();
                    services.AddScoped<RecipeLineParsesProposedConsumer>();
                    services.AddScoped<RecipeNutritionEstimatedConsumer>();
                    services.AddScoped<RecipeAssistFailedConsumer>();

                    configure?.Invoke(services);
                },
                messaging => messaging
                    .Subscribe<MediaReadyV1, MediaReadyConsumer>()
                    .Subscribe<TaxonomyTermChangedV1, TaxonomyTermChangedConsumer>()
                    .Subscribe<IngredientChangedV1, IngredientChangedConsumer>()
                    .Subscribe<ModerationDecidedV1, ModerationDecidedConsumer>()
                    .Subscribe<Editorial.Contracts.RecipeTestedV1, RecipeTestedConsumer>()
                    .Subscribe<Ai.Contracts.RecipeTagsProposedV1, RecipeTagsProposedConsumer>()
                    .Subscribe<Ai.Contracts.RecipeLineParsesProposedV1, RecipeLineParsesProposedConsumer>()
                    .Subscribe<Ai.Contracts.RecipeNutritionEstimatedV1, RecipeNutritionEstimatedConsumer>()
                    .Subscribe<Ai.Contracts.AiTaskFailedV1, RecipeAssistFailedConsumer>()),
            catalog,
            ingredients,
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

    /// <summary>Delivers one <c>Catalog.IngredientChanged.v1</c> through the consumer host, as the broker would.</summary>
    public Task<DeliveryResult> DeliverIngredientAsync(IngredientChangedV1 ingredient) => Host.DeliverAsync(ingredient);

    /// <summary>Applies one ingredient as the consumer's facade call does. What it did.</summary>
    public async Task<IngredientApplication> ApplyIngredientAsync(IngredientChangedV1 ingredient) =>
        (await Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeIngredientFacade>()
            .ApplyIngredientAsync(ingredient, CancellationToken.None))).Outcome;

    /// <summary>Runs the ingredient backfill once, against <see cref="CatalogIngredients"/>.</summary>
    public Task<int> BackfillIngredientsAsync() =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeIngredientFacade>()
            .BackfillAsync(CancellationToken.None));

    /// <summary>Projects <see cref="TestIngredients.Starter"/>, so a recipe's lines have ingredients to match.</summary>
    public async Task StarterIngredientsAsync()
    {
        foreach (var ingredient in TestIngredients.Starter)
        {
            Assert.Equal(IngredientApplication.Applied, await ApplyIngredientAsync(ingredient));
        }
    }

    /// <summary>Runs one pass of the line parse sweep (PC-145).</summary>
    public Task<int> SweepLinesAsync() =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeIngredientFacade>().SweepLinesAsync(CancellationToken.None));

    /// <summary>Changes one line's row directly, as a line written before RP.1.8, or by an older grammar, would be.</summary>
    public Task ForceLineAsync(Guid lineId, Action<RecipeIngredientLine> change) => Host.InScopeAsync(async provider =>
    {
        var context = provider.GetRequiredService<RecipesDbContext>();
        var line = await context.RecipeIngredientLines.SingleAsync(row => row.Id == lineId).ConfigureAwait(false);
        change(line);
        await context.SaveChangesAsync().ConfigureAwait(false);
    });

    /// <summary>One line's parse columns exactly as the row holds them.</summary>
    public Task<RecipeIngredientLine> LineRowAsync(Guid lineId) =>
        Host.QueryAsync(context => context.RecipeIngredientLines.AsNoTracking().SingleAsync(line => line.Id == lineId));

    /// <summary>The ingredient projection's rows, by key, with their word forms.</summary>
    public Task<List<(Guid Id, string Key, string State, Guid? MergedIntoId, int Version, List<string> Forms)>> IngredientRowsAsync() =>
        Host.QueryAsync(async context => (await context.Ingredients.AsNoTracking()
            .Include(ingredient => ingredient.Words)
            .OrderBy(ingredient => ingredient.Key)
            .ToListAsync().ConfigureAwait(false))
            .Select(ingredient => (ingredient.Id, ingredient.Key, ingredient.State, ingredient.MergedIntoId, ingredient.Version,
                ingredient.Words.Select(word => word.Form).Order(StringComparer.Ordinal).ToList()))
            .ToList());

    /// <summary>A draft recipe with one unnamed ingredient group holding <paramref name="lines"/>.</summary>
    public async Task<AdminRecipeServiceModel> WithLinesAsync(string slug, params string[] lines)
    {
        var created = await Editor(recipes => recipes.CreateAsync(
            new CreateRecipeViewModel(
                Title: $"Recipe {slug}",
                Slug: slug,
                IngredientGroups: [new RecipeIngredientGroupViewModel(Lines: [.. lines.Select(text => new RecipeIngredientLineViewModel(Text: text))])]),
            CancellationToken.None));
        Assert.True(created.Succeeded, created.Error?.Code);
        return created.Value!;
    }

    /// <summary>Saves the recipe with its lines replaced by <paramref name="lines"/> — an id keeps that line, a null adds one.</summary>
    public Task<OperationResult<AdminRecipeServiceModel>> SaveLinesAsync(
        AdminRecipeServiceModel recipe, params (Guid? Id, string Text)[] lines) =>
        SaveGroupsAsync(
            recipe,
            [new RecipeIngredientGroupViewModel(recipe.IngredientGroups[0].Id, recipe.IngredientGroups[0].Name,
                [.. lines.Select(line => new RecipeIngredientLineViewModel(line.Id, line.Text))])]);

    /// <summary>One pass of the taxonomy merge sweep (RP.4.5). How many recipes it rewrote.</summary>
    public Task<int> SweepMergesAsync() =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeTaxonomyFacade>().SweepMergesAsync(CancellationToken.None));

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

    /// <summary>One pass of the view-ranking sweep (RP.1.17). How many recipes the snapshot named.</summary>
    public Task<int> PublishViewRankingAsync() =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeViewRankingFacade>()
            .PublishRankingAsync(CancellationToken.None));

    public Task<T> Public<T>(Func<IRecipeFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IRecipeFacade>()));

    public Task<T> Sitemap<T>(Func<IRecipeSitemapFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IRecipeSitemapFacade>()));

    public Task<T> Editor<T>(Func<IRecipeAdminFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IRecipeAdminFacade>()));

    /// <summary>One call to the recipe box, as the account <see cref="Caller"/> currently names (RP.1.19).</summary>
    public Task<T> Box<T>(Func<IRecipeBoxFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IRecipeBoxFacade>()));

    /// <summary>Signs in as <paramref name="accountId"/> and runs one call to that account's box.</summary>
    public Task<T> BoxAs<T>(Guid accountId, Func<IRecipeBoxFacade, Task<T>> call)
    {
        Caller.SignedIn(accountId);
        return Box(call);
    }

    /// <summary>One call to the submission routes, as the account <see cref="Caller"/> currently names (RP.3.5).</summary>
    public Task<T> Submissions<T>(Func<IRecipeSubmissionFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IRecipeSubmissionFacade>()));

    /// <summary>Signs in as <paramref name="accountId"/> and runs one call to that account's submissions.</summary>
    public Task<T> SubmissionsAs<T>(Guid accountId, Func<IRecipeSubmissionFacade, Task<T>> call)
    {
        Caller.SignedIn(accountId);
        return Submissions(call);
    }

    /// <summary>
    /// Starts a draft for <paramref name="accountId"/> with one ingredient line and one step, which is the least a
    /// recipe may be sent with.
    /// </summary>
    public async Task<SubmissionServiceModel> DraftAsync(
        Guid accountId, string title = "My banana bread", string line = "2 cups flour", string step = "Mix it.")
    {
        var created = await SubmissionsAs(accountId, submissions => submissions.CreateAsync(
            new CreateSubmissionViewModel(
                Title: title,
                IngredientGroups: [new RecipeIngredientGroupViewModel(Lines: [new RecipeIngredientLineViewModel(Text: line)])],
                StepGroups: [new RecipeStepGroupViewModel(Steps: [new RecipeStepViewModel(Text: step)])]),
            CancellationToken.None));

        Assert.True(created.Succeeded, created.Error?.Code);
        return created.Value!;
    }

    /// <summary>One call to a member's AI-help routes, as the account <see cref="Caller"/> currently names.</summary>
    public Task<T> Assist<T>(Func<IRecipeAssistFacade, Task<T>> call) =>
        Host.InScopeAsync(provider => call(provider.GetRequiredService<IRecipeAssistFacade>()));

    /// <summary>Signs in as <paramref name="accountId"/> and runs one call to that account's AI help (RP.3.6).</summary>
    public Task<T> AssistAs<T>(Guid accountId, Func<IRecipeAssistFacade, Task<T>> call)
    {
        Caller.SignedIn(accountId);
        return Assist(call);
    }

    /// <summary>
    /// One draft as the AI service reads it over Recipes' internal API (RP.3.6), acting as the service rather than as
    /// a person — which is how the Worker calls it.
    /// </summary>
    public Task<Contracts.RecipeAssistDraftV1?> DraftReadAsync(Guid recipeId, Guid accountId)
    {
        Caller.Service("ai");

        return Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeDraftFacade>()
            .DescribeAsync(recipeId, accountId, CancellationToken.None));
    }

    /// <summary>Delivers one of the AI service's answers through the consumer host, as the broker would.</summary>
    public Task<DeliveryResult> DeliverAssistAsync<TMessage>(TMessage answer, int deliveryCount = 1)
        where TMessage : class, BuildingBlocks.Messages.IIntegrationEvent =>
        Host.DeliverAsync(answer, deliveryCount: deliveryCount);

    /// <summary>Every AI proposal row about one recipe, whichever account its recipe belongs to.</summary>
    public Task<List<(string Kind, string State, Guid? TaskId, string? Reason, int Tags, int Lines, int Nutrition)>>
        AssistRowsAsync(Guid recipeId) =>
        Host.QueryAsync(async context => (await context.RecipeAssistProposals.AsNoTracking()
                .Where(row => row.RecipeId == recipeId)
                .Select(row => new
                {
                    row.Kind,
                    row.State,
                    row.TaskId,
                    row.FailureReason,
                    Tags = row.Tags.Count,
                    Lines = row.Lines.Count,
                    Nutrition = row.Nutrition.Count,
                })
                .ToListAsync().ConfigureAwait(false))
            .Select(row => (row.Kind, row.State, row.TaskId, row.FailureReason, row.Tags, row.Lines, row.Nutrition))
            .OrderBy(row => row.Kind, StringComparer.Ordinal)
            .ToList());

    /// <summary>How many ask rows the schema holds in all, whichever account they belong to.</summary>
    public Task<int> AssistRequestCountAsync() =>
        Host.QueryAsync(context => context.RecipeAssistRequests.IgnoreQueryFilters().CountAsync());

    /// <summary>How many submission rows the schema holds in all, whichever account they belong to.</summary>
    public Task<int> SubmissionRowCountAsync() =>
        Host.QueryAsync(context => context.RecipeSubmissions.IgnoreQueryFilters().CountAsync());

    /// <summary>One recipe's state and version as the row holds them, whatever a facade would answer.</summary>
    public Task<(string Status, int Version, string Source, Guid? AuthorAccountId)> RecipeRowAsync(Guid recipeId) =>
        Host.QueryAsync(async context =>
        {
            var recipe = await context.Recipes.AsNoTracking().SingleAsync(row => row.Id == recipeId).ConfigureAwait(false);
            return (recipe.Status, recipe.Version, recipe.Source, recipe.AuthorAccountId);
        });

    /// <summary>Every slug row in the schema, with whether it is current: what a draft's rename leaves behind.</summary>
    public Task<List<(string Slug, Guid RecipeId, bool IsCurrent)>> SlugRowsAsync() =>
        Host.QueryAsync(async context => (await context.RecipeSlugs.AsNoTracking()
            .OrderBy(row => row.Slug).ToListAsync().ConfigureAwait(false))
            .Select(row => (row.Slug, row.RecipeId, row.IsCurrent)).ToList());

    /// <summary>How many box rows the schema holds in all, whichever account they belong to.</summary>
    public Task<(int Saves, int Folders)> BoxRowCountsAsync() => Host.QueryAsync(async context => (
        await context.RecipeBoxSaves.IgnoreQueryFilters().CountAsync().ConfigureAwait(false),
        await context.RecipeBoxFolders.IgnoreQueryFilters().CountAsync().ConfigureAwait(false)));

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

    /// <summary>The recipe's yield as an editor's screen sends it back, batch and all.</summary>
    public static RecipeYieldViewModel? YieldOf(AdminRecipeServiceModel recipe) => recipe.Yield is { } yield
        ? new RecipeYieldViewModel(
            yield.Text,
            yield.Servings,
            yield.Batch is { } batch ? new RecipeYieldBatchViewModel(QuantityOf(batch.Quantity), batch.Unit, batch.UnitText) : null)
        : null;

    /// <summary>An amount as the server answered it, as a request sends it back.</summary>
    public static RecipeQuantityViewModel QuantityOf(RecipeQuantityServiceModel quantity)
    {
        static RecipeRationalViewModel? Of(RecipeRationalServiceModel? value) =>
            value is null ? null : new RecipeRationalViewModel(value.Numerator, value.Denominator);

        return new RecipeQuantityViewModel(quantity.Kind, Of(quantity.Value), Of(quantity.Low), Of(quantity.High));
    }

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
    /// Delivers one <c>Community.ModerationDecided.v1</c> through the consumer host, as the broker would (RP.3.2).
    /// </summary>
    public Task<DeliveryResult> DeliverModerationAsync(
        Guid recipeId,
        int version,
        string decision,
        Action<BuildingBlocks.Testing.Envelope>? envelope = null,
        string? kind = null,
        string? service = null) =>
        Host.DeliverAsync(
            new ModerationDecidedV1(
                Guid.CreateVersion7(),
                kind ?? ModerationKinds.RecipeSubmission,
                service ?? RecipesService.Name,
                recipeId,
                version,
                decision,
                Host.Clock.UtcNow),
            envelope);

    /// <summary>
    /// Delivers one <c>Editorial.RecipeTested.v1</c> through the consumer host, as the broker would (ED-01, RP.4.2).
    /// </summary>
    public Task<DeliveryResult> DeliverTestedAsync(
        Guid recipeId,
        long revision = 1,
        DateTimeOffset? testedAt = null,
        string? notes = null,
        Action<BuildingBlocks.Testing.Envelope>? envelope = null,
        int deliveryCount = 1) =>
        Host.DeliverAsync(
            new Editorial.Contracts.RecipeTestedV1(recipeId, revision, testedAt ?? Host.Clock.UtcNow, notes),
            envelope,
            deliveryCount);

    /// <summary>Delivers a withdrawal: the kitchen has taken its verdict back.</summary>
    public Task<DeliveryResult> DeliverWithdrawnAsync(
        Guid recipeId, long revision, Action<BuildingBlocks.Testing.Envelope>? envelope = null) =>
        Host.DeliverAsync(
            new Editorial.Contracts.RecipeTestedV1(recipeId, revision, TestedAt: null, Notes: null), envelope);

    /// <summary>Applies one verdict as the consumer's facade call does. What it did.</summary>
    public Task<TestKitchenApplication> ApplyTestedAsync(
        Guid recipeId, long revision = 1, DateTimeOffset? testedAt = null, string? notes = null) =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeTestKitchenFacade>().ApplyAsync(
            new Editorial.Contracts.RecipeTestedV1(recipeId, revision, testedAt, notes),
            CancellationToken.None));

    /// <summary>The development library's own mark, with no verdict behind it (ED-01, RP.4.2).</summary>
    public Task<TestKitchenApplication> SeedTestedAsync(Guid recipeId, string? notes = null) =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeTestKitchenFacade>()
            .SeedTestedAsync(recipeId, notes, CancellationToken.None));

    /// <summary>Marks a recipe tested the one way anything does now, and asserts it took.</summary>
    public async Task MarkTestedAsync(Guid recipeId, long revision = 1, string? notes = null)
    {
        var applied = await ApplyTestedAsync(recipeId, revision, Host.Clock.UtcNow, notes);
        Assert.Equal(TestKitchenApplication.Marked, applied);
    }

    /// <summary>Which recipe a slug names, as the test kitchen's desk reads it (ED-01, RP.4.2).</summary>
    public Task<Contracts.RecipeTestSubjectV1?> TestSubjectAsync(string slug) =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeTestKitchenFacade>()
            .DescribeBySlugAsync(slug, CancellationToken.None));

    /// <summary>The same, by id.</summary>
    public Task<Contracts.RecipeTestSubjectV1?> TestSubjectAsync(Guid recipeId) =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeTestKitchenFacade>()
            .DescribeAsync(recipeId, CancellationToken.None));

    /// <summary>Applies one decision as the consumer's facade call does. What it did.</summary>
    public Task<ModerationApplication> ApplyModerationAsync(Guid recipeId, int version, string decision) =>
        Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeModerationFacade>().ApplyAsync(
            new ModerationDecidedV1(
                Guid.CreateVersion7(),
                ModerationKinds.RecipeSubmission,
                RecipesService.Name,
                recipeId,
                version,
                decision,
                Host.Clock.UtcNow),
            CancellationToken.None));

    /// <summary>
    /// Puts a recipe into a state no code reaches yet, so a test can stand where the prompt that does will put it.
    /// </summary>
    /// <remarks>
    /// <c>submitted</c> and <c>in-review</c> are the submission form's (CM-01, RP.3.5) and <c>retired</c> is an
    /// editor's command; neither route exists. Written straight to the row, because the point of the test is what
    /// happens from that state, not how it was reached.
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

    /// <summary>The test kitchen's own columns exactly as the row holds them (ED-01, RP.4.2).</summary>
    public Task<(DateTimeOffset? TestedAt, string? Notes, long Revision)> TestKitchenRowAsync(Guid recipeId) =>
        Host.QueryAsync(async context => await context.Recipes.AsNoTracking()
            .Where(row => row.Id == recipeId)
            .Select(row => ValueTuple.Create(row.TestedAt, row.TesterNotes, row.TestRevision))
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
