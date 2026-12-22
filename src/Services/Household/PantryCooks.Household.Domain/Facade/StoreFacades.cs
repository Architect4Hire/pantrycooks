using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Household.Domain.Business;
using PantryCooks.Household.Domain.Managers.Catalog;
using PantryCooks.Household.Domain.Managers.Stores;

namespace PantryCooks.Household.Domain.Facade;

/// <summary>The household's stores and the order each walks its aisles in (SL-04, RP.5.4), inside the household entered.</summary>
public interface IStoreFacade
{
    /// <summary>Every store, by name, with its order; and Catalog's own order, which a new store starts from.</summary>
    Task<OperationResult<StoresServiceModel>> ListAsync(CancellationToken cancellationToken);

    Task<OperationResult<StoreServiceModel>> CreateAsync(CreateStoreViewModel input, CancellationToken cancellationToken);

    /// <summary>A store's name and aisle order, replaced whole, against the version the page read.</summary>
    Task<OperationResult<StoreServiceModel>> UpdateAsync(Guid storeId, UpdateStoreViewModel input, CancellationToken cancellationToken);

    /// <summary>The store goes; a list being shopped at it goes back to Catalog's order.</summary>
    Task<OperationResult> DeleteAsync(Guid storeId, CancellationToken cancellationToken);
}

internal sealed class StoreFacade(IStoreBusiness stores) : IStoreFacade
{
    public Task<OperationResult<StoresServiceModel>> ListAsync(CancellationToken cancellationToken) => stores.ListAsync(cancellationToken);

    public Task<OperationResult<StoreServiceModel>> CreateAsync(CreateStoreViewModel input, CancellationToken cancellationToken) =>
        stores.CreateAsync(input, cancellationToken);

    public Task<OperationResult<StoreServiceModel>> UpdateAsync(
        Guid storeId, UpdateStoreViewModel input, CancellationToken cancellationToken) =>
        stores.UpdateAsync(storeId, input, cancellationToken);

    public Task<OperationResult> DeleteAsync(Guid storeId, CancellationToken cancellationToken) =>
        stores.DeleteAsync(storeId, cancellationToken);
}

/// <summary>
/// Household's copy of Catalog's ingredients and aisles (RP.5.4): what its consumer and its startup read go through. The
/// facts arrive in Household's own shape, mapped where Catalog's types are read.
/// </summary>
internal interface ICatalogCopyFacade
{
    Task<(CatalogApplication Outcome, string? Problem)> ApplyAsync(CatalogIngredientUpdate update, CancellationToken cancellationToken);

    /// <summary>Reads every aisle and ingredient from Catalog; how many changed. Throws when Catalog cannot be reached.</summary>
    Task<int> BackfillAsync(CancellationToken cancellationToken);

    /// <summary>Reads Catalog's aisles again, which no event announces; how many changed.</summary>
    Task<int> RefreshAislesAsync(CancellationToken cancellationToken);
}

internal sealed class CatalogCopyFacade(ICatalogCopyBusiness copy) : ICatalogCopyFacade
{
    public Task<(CatalogApplication Outcome, string? Problem)> ApplyAsync(
        CatalogIngredientUpdate update, CancellationToken cancellationToken) => copy.ApplyAsync(update, cancellationToken);

    public Task<int> BackfillAsync(CancellationToken cancellationToken) => copy.BackfillAsync(cancellationToken);

    public Task<int> RefreshAislesAsync(CancellationToken cancellationToken) => copy.RefreshAislesAsync(cancellationToken);
}
