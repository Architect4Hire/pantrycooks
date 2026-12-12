using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Search.Domain.Business;
using PantryCooks.Search.Domain.Managers.Projection;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Domain.Facade;

/// <summary>
/// Searching recipes (<c>/api/v1/search/recipes</c>, RP.1.13, SR-01). Public: the index holds published recipes only,
/// so there is nothing in an answer a visitor may not read, and no account or household is asked for.
/// </summary>
public interface IRecipeSearchFacade
{
    /// <summary>
    /// One page of recipes matching the words asked for, typos and synonyms included, that have every ingredient
    /// included and none excluded (RP.1.15) and carry every facet value chosen (RP.1.16) — with the facets' counts
    /// beside it on the first page.
    /// </summary>
    Task<OperationResult<RecipeSearchServiceModel>> SearchAsync(
        RecipeSearchViewModel asked, CancellationToken cancellationToken);
}

/// <summary>Search's copies, kept by the Api's consumers and its backfills when it starts.</summary>
public interface ISearchProjectionFacade
{
    Task<(ProjectionOutcome Outcome, string? Problem)> ApplyRecipeAsync(RecipeVersionPublishedV1 message, CancellationToken cancellationToken);

    Task<(ProjectionOutcome Outcome, string? Problem)> ApplyIngredientAsync(IngredientChangedV1 message, CancellationToken cancellationToken);

    Task<(ProjectionOutcome Outcome, string? Problem)> ApplyTermAsync(TaxonomyTermChangedV1 message, CancellationToken cancellationToken);

    Task<int> BackfillRecipesAsync(CancellationToken cancellationToken);

    Task<int> BackfillCatalogAsync(CancellationToken cancellationToken);
}

/// <summary>The index's own work, done by the Worker from the commands on <c>search-indexing</c>.</summary>
public interface ISearchIndexingFacade
{
    Task<int> IndexRecipesAsync(IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken);

    Task<int> SyncSynonymsAsync(CancellationToken cancellationToken);

    Task<int> BootstrapAsync(CancellationToken cancellationToken);
}

internal sealed class RecipeSearchFacade(IRecipeSearchBusiness search) : IRecipeSearchFacade
{
    public Task<OperationResult<RecipeSearchServiceModel>> SearchAsync(
        RecipeSearchViewModel asked, CancellationToken cancellationToken) =>
        search.SearchAsync(asked, cancellationToken);
}

internal sealed class SearchProjectionFacade(ISearchProjectionBusiness projection) : ISearchProjectionFacade
{
    public Task<(ProjectionOutcome Outcome, string? Problem)> ApplyRecipeAsync(
        RecipeVersionPublishedV1 message, CancellationToken cancellationToken) =>
        projection.ApplyRecipeAsync(RecipeUpdate.From(message), cancellationToken);

    public Task<(ProjectionOutcome Outcome, string? Problem)> ApplyIngredientAsync(
        IngredientChangedV1 message, CancellationToken cancellationToken) =>
        projection.ApplyIngredientAsync(
            IngredientUpdate.From(message.IngredientId, message.Key, message.State, message.MergedIntoId, message.Version, message.Words),
            cancellationToken);

    public Task<(ProjectionOutcome Outcome, string? Problem)> ApplyTermAsync(
        TaxonomyTermChangedV1 message, CancellationToken cancellationToken) =>
        projection.ApplyTermAsync(
            TermUpdate.From(message.TermId, message.Facet, message.Key, message.State, message.Version, message.Names),
            cancellationToken);

    public Task<int> BackfillRecipesAsync(CancellationToken cancellationToken) => projection.BackfillRecipesAsync(cancellationToken);

    public Task<int> BackfillCatalogAsync(CancellationToken cancellationToken) => projection.BackfillCatalogAsync(cancellationToken);
}

internal sealed class SearchIndexingFacade(ISearchIndexingBusiness indexing) : ISearchIndexingFacade
{
    public Task<int> IndexRecipesAsync(IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken) =>
        indexing.IndexRecipesAsync(recipeIds, cancellationToken);

    public Task<int> SyncSynonymsAsync(CancellationToken cancellationToken) => indexing.SyncSynonymsAsync(cancellationToken);

    public Task<int> BootstrapAsync(CancellationToken cancellationToken) => indexing.BootstrapAsync(cancellationToken);
}
