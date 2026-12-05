using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Messaging;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Api.Consumers;
using PantryCooks.Recipes.Domain;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Tests.Support;

/// <summary>
/// Recipes' domain on in-memory SQLite (<see cref="ServiceTestHost{TContext}"/>). Everything between the controller
/// and the database is the code that runs in production: the slug rules, the validation, the transactions and the
/// projection of Media's pictures.
/// </summary>
public sealed class RecipesHost : IAsyncDisposable
{
    private RecipesHost(ServiceTestHost<RecipesDbContext> host) => Host = host;

    public ServiceTestHost<RecipesDbContext> Host { get; }

    public static async Task<RecipesHost> CreateAsync() =>
        new(await ServiceTestHost<RecipesDbContext>.CreateAsync(
            RecipesDomain.ServiceName,
            services =>
            {
                RecipesDomain.AddRecipes(services);

                // The Api's own consumer, so a delivery runs the code that runs in production — the inbox, the
                // transaction and the handler — rather than a stand-in.
                services.AddScoped<MediaReadyConsumer>();
            },
            messaging => messaging.Subscribe<MediaReadyV1, MediaReadyConsumer>()));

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
                [.. recipe.Gallery.Select(picture => picture.AssetId)]),
            CancellationToken.None));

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
                stepGroups),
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
